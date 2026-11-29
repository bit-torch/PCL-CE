using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace PCL.Kernel.Net;

/// <summary>GitHub Issue 摘要。</summary>
public sealed record GitHubIssue(
    int Number,
    string Title,
    string State,
    string Author,
    string Url,
    DateTimeOffset CreatedAt,
    IReadOnlyList<string> Labels)
{
    public string NumberLabel => $"#{Number}";

    public string CreatedLabel => CreatedAt.ToLocalTime().ToString("yyyy-MM-dd");

    public string MetaLabel => $"{Author} · {CreatedLabel}";

    public string LabelsLabel => Labels.Count == 0 ? string.Empty : string.Join(" · ", Labels);
}

/// <summary>读取仓库 Issue 列表，用于“帮助与反馈”页面。</summary>
public sealed class GitHubIssueClient : IDisposable
{
    private const string DefaultRepository = "bit-torch/PCL-CE";

    private readonly HttpClient _client;

    public GitHubIssueClient()
    {
        _client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("PCL-CE/2.0");
        _client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public async Task<IReadOnlyList<GitHubIssue>> GetOpenIssuesAsync(
        string repository = DefaultRepository,
        int count = 20,
        CancellationToken cancellationToken = default)
    {
        var url = $"https://api.github.com/repos/{repository}/issues" +
                  $"?state=open&per_page={Math.Clamp(count, 1, 50)}&sort=created&direction=desc";

        var items = await _client.GetFromJsonAsync<List<GitHubIssueDto>>(url, cancellationToken)
                    ?? [];

        return items
            .Where(item => item.PullRequest is null)
            .Select(item => new GitHubIssue(
                item.Number,
                item.Title,
                item.State,
                item.User?.Login ?? "unknown",
                item.HtmlUrl,
                item.CreatedAt,
                item.Labels.Select(label => label.Name).ToArray()))
            .ToArray();
    }

    public void Dispose() => _client.Dispose();

    private sealed record GitHubIssueDto(
        [property: JsonPropertyName("number")] int Number,
        [property: JsonPropertyName("title")] string Title,
        [property: JsonPropertyName("state")] string State,
        [property: JsonPropertyName("html_url")] string HtmlUrl,
        [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt,
        [property: JsonPropertyName("user")] GitHubUserDto? User,
        [property: JsonPropertyName("labels")] List<GitHubLabelDto> Labels,
        [property: JsonPropertyName("pull_request")] object? PullRequest);

    private sealed record GitHubUserDto(
        [property: JsonPropertyName("login")] string Login);

    private sealed record GitHubLabelDto(
        [property: JsonPropertyName("name")] string Name);
}
