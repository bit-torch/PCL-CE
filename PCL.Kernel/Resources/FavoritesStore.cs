using System.Text.Json;
using PCL.Kernel.Mojang;

namespace PCL.Kernel.Resources;

/// <summary>收藏的资源项目，保留展示所需的最小字段。</summary>
public sealed record FavoriteResource(
    string Id,
    string Title,
    string Description,
    string Author,
    string? IconUrl,
    long Downloads,
    string ProjectType,
    string PageUrl)
{
    public string AuthorLabel => $"by {Author}";

    public string MetaLabel => $"{AuthorLabel} · {DownloadsLabel}";

    public string DownloadsLabel => Downloads >= 1_000_000
        ? $"{Downloads / 1_000_000d:0.#}M"
        : Downloads >= 1_000
            ? $"{Downloads / 1_000d:0.#}K"
            : Downloads.ToString();
}

/// <summary>资源收藏的本地持久化。</summary>
public sealed class FavoritesStore
{
    private readonly string _filePath;
    private readonly List<FavoriteResource> _items;
    private readonly object _gate = new();

    public FavoritesStore(LauncherPaths paths)
    {
        var root = Path.GetDirectoryName(paths.SettingsPath) ?? paths.GameDirectory;
        _filePath = Path.Combine(root, "favorites.json");
        _items = Load(_filePath);
    }

    public IReadOnlyList<FavoriteResource> Items
    {
        get
        {
            lock (_gate)
                return _items.ToArray();
        }
    }

    public bool Contains(string id)
    {
        lock (_gate)
            return _items.Any(item => item.Id == id);
    }

    /// <summary>切换收藏状态，返回切换后是否已收藏。</summary>
    public bool Toggle(FavoriteResource resource)
    {
        bool added;
        lock (_gate)
        {
            var index = _items.FindIndex(item => item.Id == resource.Id);
            if (index >= 0)
            {
                _items.RemoveAt(index);
                added = false;
            }
            else
            {
                _items.Insert(0, resource);
                added = true;
            }

            Save();
        }

        return added;
    }

    public void Remove(string id)
    {
        lock (_gate)
        {
            if (_items.RemoveAll(item => item.Id == id) > 0)
                Save();
        }
    }

    private void Save()
    {
        try
        {
            var directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);

            File.WriteAllText(
                _filePath,
                JsonSerializer.Serialize(_items, JsonDefaults.Options));
        }
        catch (Exception)
        {
            // 收藏写入失败不应影响资源浏览。
        }
    }

    private static List<FavoriteResource> Load(string path)
    {
        try
        {
            if (!File.Exists(path))
                return [];

            return JsonSerializer.Deserialize<List<FavoriteResource>>(
                       File.ReadAllText(path), JsonDefaults.Options) ?? [];
        }
        catch (Exception)
        {
            return [];
        }
    }
}
