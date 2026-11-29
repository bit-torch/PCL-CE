using System.Buffers.Binary;
using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace PCL.Kernel.Net;

/// <summary>服务器状态中的在线玩家样例。</summary>
public sealed record ServerPlayerSample(string Name, string Id);

/// <summary>Java 版服务器列表 ping 的结果。</summary>
public sealed record ServerStatus(
    string Host,
    int Port,
    string VersionName,
    int Protocol,
    string Description,
    int OnlinePlayers,
    int MaxPlayers,
    IReadOnlyList<ServerPlayerSample> Sample,
    string? Favicon,
    long LatencyMs);

/// <summary>
/// 使用 Java 版服务器列表协议（SLP）获取在线人数、版本、MOTD 与延迟。
/// </summary>
public static class ServerPing
{
    private const int DefaultPort = 25565;

    public static (string Host, int Port) ParseAddress(string address)
    {
        var value = address.Trim();
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("服务器地址不能为空。", nameof(address));

        var colon = value.LastIndexOf(':');
        if (colon > 0 && colon < value.Length - 1 &&
            int.TryParse(value[(colon + 1)..], out var parsedPort))
        {
            return (value[..colon], parsedPort is > 0 and <= 65535 ? parsedPort : DefaultPort);
        }

        return (value, DefaultPort);
    }

    public static async Task<ServerStatus> PingAsync(
        string address,
        int timeoutMs = 5000,
        CancellationToken cancellationToken = default)
    {
        var (host, port) = ParseAddress(address);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Math.Max(500, timeoutMs));

        using var client = new TcpClient();
        var stopwatch = Stopwatch.StartNew();

        try
        {
            await client.ConnectAsync(host, port, timeout.Token);
            await using var stream = client.GetStream();

            var handshake = BuildHandshake(host, port);
            await stream.WriteAsync(handshake, timeout.Token);
            await stream.WriteAsync(new byte[] { 0x01, 0x00 }, timeout.Token);

            var json = await ReadStatusPayloadAsync(stream, timeout.Token);
            stopwatch.Stop();

            return ParseStatus(host, port, json, stopwatch.ElapsedMilliseconds);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"连接 {host}:{port} 超时。");
        }
        catch (SocketException ex)
        {
            throw new IOException($"无法连接 {host}:{port}：{ex.Message}", ex);
        }
    }

    private static byte[] BuildHandshake(string host, int port)
    {
        using var payload = new MemoryStream();
        WriteVarInt(payload, 0x00);
        WriteVarInt(payload, -1);
        WriteString(payload, host);
        Span<byte> portBytes = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(portBytes, (ushort)port);
        payload.Write(portBytes);
        WriteVarInt(payload, 1);

        using var packet = new MemoryStream();
        WriteVarInt(packet, (int)payload.Length);
        payload.Position = 0;
        payload.CopyTo(packet);
        return packet.ToArray();
    }

    private static async Task<string> ReadStatusPayloadAsync(
        NetworkStream stream,
        CancellationToken cancellationToken)
    {
        var length = await ReadVarIntAsync(stream, cancellationToken);
        if (length is <= 0 or > 4 * 1024 * 1024)
            throw new InvalidDataException("服务器返回的数据长度异常。");

        var buffer = new byte[length];
        var read = 0;
        while (read < length)
        {
            var count = await stream.ReadAsync(buffer.AsMemory(read, length - read), cancellationToken);
            if (count == 0)
                throw new EndOfStreamException("服务器提前关闭了连接。");
            read += count;
        }

        using var packet = new MemoryStream(buffer);
        _ = ReadVarInt(packet);
        var jsonLength = ReadVarInt(packet);
        if (jsonLength < 0 || jsonLength > packet.Length - packet.Position)
            throw new InvalidDataException("服务器返回的状态数据不完整。");

        var jsonBytes = new byte[jsonLength];
        _ = packet.Read(jsonBytes);
        return Encoding.UTF8.GetString(jsonBytes);
    }

    private static ServerStatus ParseStatus(string host, int port, string json, long latency)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        var versionName = "—";
        var protocol = 0;
        if (root.TryGetProperty("version", out var version))
        {
            versionName = version.TryGetProperty("name", out var name)
                ? name.GetString() ?? versionName
                : versionName;
            protocol = version.TryGetProperty("protocol", out var protocolValue) &&
                       protocolValue.TryGetInt32(out var parsed)
                ? parsed
                : 0;
        }

        var description = root.TryGetProperty("description", out var motd)
            ? ReadDescription(motd)
            : string.Empty;

        var online = 0;
        var max = 0;
        var sample = new List<ServerPlayerSample>();
        if (root.TryGetProperty("players", out var players))
        {
            online = players.TryGetProperty("online", out var onlineValue) &&
                     onlineValue.TryGetInt32(out var parsedOnline)
                ? parsedOnline
                : 0;
            max = players.TryGetProperty("max", out var maxValue) &&
                  maxValue.TryGetInt32(out var parsedMax)
                ? parsedMax
                : 0;

            if (players.TryGetProperty("sample", out var sampleArray) &&
                sampleArray.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in sampleArray.EnumerateArray())
                {
                    sample.Add(new ServerPlayerSample(
                        entry.TryGetProperty("name", out var playerName)
                            ? playerName.GetString() ?? string.Empty
                            : string.Empty,
                        entry.TryGetProperty("id", out var playerId)
                            ? playerId.GetString() ?? string.Empty
                            : string.Empty));
                }
            }
        }

        var favicon = root.TryGetProperty("favicon", out var faviconValue)
            ? faviconValue.GetString()
            : null;

        return new ServerStatus(
            host, port, versionName, protocol, description,
            online, max, sample, favicon, latency);
    }

    private static string ReadDescription(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString() ?? string.Empty,
        JsonValueKind.Object when element.TryGetProperty("text", out var text) =>
            text.GetString() ?? string.Empty,
        JsonValueKind.Object when element.TryGetProperty("extra", out var extra) &&
                                 extra.ValueKind == JsonValueKind.Array =>
            string.Concat(extra.EnumerateArray().Select(ReadDescription)),
        _ => string.Empty
    };

    private static void WriteVarInt(Stream stream, int value)
    {
        var current = unchecked((uint)value);
        do
        {
            var temp = (byte)(current & 0x7F);
            current >>= 7;
            if (current != 0)
                temp |= 0x80;
            stream.WriteByte(temp);
        } while (current != 0);
    }

    private static void WriteString(Stream stream, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        WriteVarInt(stream, bytes.Length);
        stream.Write(bytes);
    }

    private static int ReadVarInt(Stream stream)
    {
        var result = 0;
        var shift = 0;
        while (shift < 35)
        {
            var read = stream.ReadByte();
            if (read < 0)
                throw new EndOfStreamException();

            result |= (read & 0x7F) << shift;
            if ((read & 0x80) == 0)
                return result;
            shift += 7;
        }

        throw new InvalidDataException("VarInt 数据过长。");
    }

    private static async Task<int> ReadVarIntAsync(Stream stream, CancellationToken cancellationToken)
    {
        var result = 0;
        var shift = 0;
        var buffer = new byte[1];

        while (shift < 35)
        {
            var count = await stream.ReadAsync(buffer, cancellationToken);
            if (count == 0)
                throw new EndOfStreamException("服务器提前关闭了连接。");

            result |= (buffer[0] & 0x7F) << shift;
            if ((buffer[0] & 0x80) == 0)
                return result;
            shift += 7;
        }

        throw new InvalidDataException("VarInt 数据过长。");
    }
}
