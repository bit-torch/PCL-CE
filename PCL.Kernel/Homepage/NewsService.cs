using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PCL.Kernel.Homepage;

/// <summary>首页新闻条目。</summary>
public sealed record NewsItem(
    string Title,
    string Version,
    string Summary,
    string? ImageUrl,
    string? Date,
    string? Url);

/// <summary>
/// 拉取 Minecraft 官方启动器内容接口的 Java 版更新日志，作为首页新闻。
/// </summary>
public sealed partial class NewsService : IDisposable
{
    private const string Endpoint = "https://launchercontent.mojang.com/v2/javaPatchNotes.json";
    private const string ImageBase = "https://launchercontent.mojang.com";

    private readonly HttpClient _client;

    public NewsService()
    {
        _client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("PCL-CE/2.0");
    }

    public async Task<IReadOnlyList<NewsItem>> GetLatestAsync(
        int count = 5,
        CancellationToken cancellationToken = default)
    {
        using var stream = await _client.GetStreamAsync(Endpoint, cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        if (!document.RootElement.TryGetProperty("entries", out var entries) ||
            entries.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var items = new List<NewsItem>();
        foreach (var entry in entries.EnumerateArray())
        {
            if (items.Count >= count)
                break;

            var title = ReadString(entry, "title");
            if (string.IsNullOrWhiteSpace(title))
                continue;

            var image = entry.TryGetProperty("image", out var imageElement) &&
                        imageElement.ValueKind == JsonValueKind.Object
                ? ReadString(imageElement, "url")
                : null;

            if (!string.IsNullOrWhiteSpace(image) && image.StartsWith('/'))
                image = ImageBase + image;

            var body = ReadString(entry, "body");
            items.Add(new NewsItem(
                title,
                ReadString(entry, "version"),
                ToPlainText(body),
                image,
                ReadString(entry, "date"),
                ReadString(entry, "url")));
        }

        return items;
    }

    private static string ReadString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static string ToPlainText(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return string.Empty;

        var text = TagRegex().Replace(html, " ");
        text = WebUtility.HtmlDecode(text);
        text = WhitespaceRegex().Replace(text, " ").Trim();

        return text.Length > 160 ? text[..160] + "…" : text;
    }

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex("\\s+")]
    private static partial Regex WhitespaceRegex();

    public void Dispose() => _client.Dispose();
}
