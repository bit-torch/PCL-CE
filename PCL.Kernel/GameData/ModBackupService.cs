using System.IO.Compression;

namespace PCL.Kernel.GameData;

/// <summary>一次模组目录备份。</summary>
public sealed record ModBackup(string FilePath, DateTimeOffset CreatedAt, long Size)
{
    public string Name => Path.GetFileNameWithoutExtension(FilePath);

    public string SizeLabel => Size >= 1024 * 1024
        ? $"{Size / (1024d * 1024d):0.#} MB"
        : $"{Size / 1024d:0.#} KB";
}

/// <summary>Jar-in-Jar 中内嵌的模组文件。</summary>
public sealed record NestedMod(string JarFile, string EntryPath, long Size)
{
    public string SizeLabel => Size >= 1024 * 1024
        ? $"{Size / (1024d * 1024d):0.#} MB"
        : $"{Size / 1024d:0.#} KB";
}

/// <summary>
/// 模组目录的备份与恢复，以及 Jar-in-Jar 内嵌模组的只读扫描。
/// </summary>
public static class ModBackupService
{
    private const int MaxNestedJarSize = 64 * 1024 * 1024;

    public static string GetBackupDirectory(LauncherPaths paths) =>
        Path.Combine(paths.GameDirectory, "PCL", "mod-backups");

    public static string CreateBackup(LauncherPaths paths, string gameDirectory)
    {
        var modsDirectory = Path.Combine(gameDirectory, "mods");
        if (!Directory.Exists(modsDirectory))
            throw new DirectoryNotFoundException("mods 目录不存在，无法备份。");

        var backupDirectory = GetBackupDirectory(paths);
        Directory.CreateDirectory(backupDirectory);

        var target = Path.Combine(
            backupDirectory,
            $"mods-{DateTime.Now:yyyyMMdd-HHmmss}.zip");

        if (File.Exists(target))
            target = Path.Combine(
                backupDirectory,
                $"mods-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}"[..40] + ".zip");

        ZipFile.CreateFromDirectory(
            modsDirectory, target, CompressionLevel.Optimal, includeBaseDirectory: false);
        return target;
    }

    public static IReadOnlyList<ModBackup> ListBackups(LauncherPaths paths)
    {
        var directory = GetBackupDirectory(paths);
        if (!Directory.Exists(directory))
            return [];

        return Directory.EnumerateFiles(directory, "*.zip")
            .Select(path =>
            {
                var info = new FileInfo(path);
                return new ModBackup(
                    info.FullName,
                    new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero),
                    info.Length);
            })
            .OrderByDescending(backup => backup.CreatedAt)
            .ToArray();
    }

    /// <summary>用备份覆盖 mods 目录，返回恢复的文件数量。</summary>
    public static int Restore(string backupPath, string gameDirectory)
    {
        if (!File.Exists(backupPath))
            throw new FileNotFoundException("备份文件不存在。", backupPath);

        var modsDirectory = Path.Combine(gameDirectory, "mods");
        if (Directory.Exists(modsDirectory))
            Directory.Delete(modsDirectory, true);
        Directory.CreateDirectory(modsDirectory);

        var count = 0;
        using var archive = ZipFile.OpenRead(backupPath);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name))
                continue;

            var destination = Path.GetFullPath(Path.Combine(modsDirectory, entry.FullName));
            var root = Path.GetFullPath(modsDirectory) + Path.DirectorySeparatorChar;
            if (!destination.StartsWith(root, StringComparison.Ordinal))
                throw new InvalidDataException($"备份中包含非法路径：{entry.FullName}");

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, overwrite: true);
            count++;
        }

        return count;
    }

    public static void DeleteBackup(string backupPath) => File.Delete(backupPath);

    /// <summary>扫描单个 jar 中 META-INF/jarjar 或 jars/ 下的内嵌 jar。</summary>
    public static IReadOnlyList<NestedMod> ScanNested(string jarPath)
    {
        if (!File.Exists(jarPath))
            return [];

        try
        {
            using var archive = ZipFile.OpenRead(jarPath);
            return archive.Entries
                .Where(entry => entry.FullName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) &&
                                (entry.FullName.StartsWith("META-INF/jarjar/", StringComparison.OrdinalIgnoreCase) ||
                                 entry.FullName.StartsWith("META-INF/jars/", StringComparison.OrdinalIgnoreCase) ||
                                 entry.FullName.StartsWith("jars/", StringComparison.OrdinalIgnoreCase)))
                .Where(entry => entry.Length is > 0 and <= MaxNestedJarSize)
                .Select(entry => new NestedMod(
                    Path.GetFileName(jarPath), entry.FullName, entry.Length))
                .ToArray();
        }
        catch (Exception)
        {
            return [];
        }
    }

    public static IReadOnlyList<NestedMod> ScanAllNested(string gameDirectory)
    {
        var modsDirectory = Path.Combine(gameDirectory, "mods");
        if (!Directory.Exists(modsDirectory))
            return [];

        return Directory.EnumerateFiles(modsDirectory)
            .Where(path => path.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
            .SelectMany(ScanNested)
            .OrderBy(mod => mod.JarFile, StringComparer.OrdinalIgnoreCase)
            .ThenBy(mod => mod.EntryPath, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
