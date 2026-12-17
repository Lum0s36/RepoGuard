using System.Net.Http;
using Octokit;

namespace RepoGuard.Core.GitHub;

public interface IOnlineScanner
{
    Task<RepoSnapshot> CollectAsync(GitHubRepoRef repo, IProgress<string>? progress = null, CancellationToken ct = default);
}

public sealed class OnlineScanner : IOnlineScanner
{
    private const int MaxFiles = 400;
    private const int MaxRuns = 10;

    private readonly GitHubClient _client;

    public OnlineScanner(string? token)
    {
        _client = new GitHubClient(new ProductHeaderValue("RepoGuard"));
        if (!string.IsNullOrWhiteSpace(token))
        {
            _client.Credentials = new Credentials(token);
        }
    }

    public async Task<RepoSnapshot> CollectAsync(GitHubRepoRef repo, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        progress?.Report($"Reading {repo.FullName}...");
        var info = await _client.Repository.Get(repo.Owner, repo.Name).WaitAsync(ct);
        var branch = info.DefaultBranch;

        var commit = await _client.Repository.Commit.Get(repo.Owner, repo.Name, branch).WaitAsync(ct);
        var tree = await _client.Git.Tree.GetRecursive(repo.Owner, repo.Name, commit.Sha).WaitAsync(ct);

        var blobs = tree.Tree.Where(t => t.Type == TreeType.Blob).ToList();
        var relevant = blobs.Where(t => RelevantFileFilter.IsRelevant(t.Path, t.Size)).ToList();
        var selected = relevant
            .OrderByDescending(t => t.Path.StartsWith(".github/", StringComparison.OrdinalIgnoreCase))
            .Take(MaxFiles)
            .ToList();

        var results = new SnapshotFile?[selected.Count];
        var done = 0;
        using var gate = new SemaphoreSlim(8);
        var tasks = selected.Select(async (item, i) =>
        {
            await gate.WaitAsync(ct);
            try
            {
                var blob = await _client.Git.Blob.Get(repo.Owner, repo.Name, item.Sha).WaitAsync(ct);
                var text = blob.Encoding == EncodingType.Base64
                    ? System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(blob.Content))
                    : blob.Content;
                results[i] = new SnapshotFile(item.Path, text);
            }
            catch (Exception ex) when (ex is ApiException or FormatException or HttpRequestException)
            {
                results[i] = null;
            }
            finally
            {
                gate.Release();
                progress?.Report($"Fetching files {Interlocked.Increment(ref done)}/{selected.Count}");
            }
        }).ToList();
        await Task.WhenAll(tasks);

        var files = results.OfType<SnapshotFile>().ToList();
        var failed = selected.Count - files.Count;
        progress?.Report("Reading workflow runs...");

        var runs = await ReadRunsAsync(repo, ct);

        return new RepoSnapshot
        {
            Repo = repo,
            DefaultBranch = branch,
            AllPaths = blobs.Select(b => b.Path).ToList(),
            Files = files,
            RecentRuns = runs,
            TreeTruncated = tree.Truncated,
            SkippedFiles = relevant.Count - selected.Count + failed
        };
    }

    private async Task<IReadOnlyList<WorkflowRunInfo>> ReadRunsAsync(GitHubRepoRef repo, CancellationToken ct)
    {
        try
        {
            var response = await _client.Actions.Workflows.Runs
                .List(repo.Owner, repo.Name, new WorkflowRunsRequest(), new ApiOptions { PageSize = MaxRuns, PageCount = 1 })
                .WaitAsync(ct);
            return response.WorkflowRuns
                .Select(r => new WorkflowRunInfo(r.Id, r.Name, r.Status.StringValue, r.Conclusion?.StringValue, r.HtmlUrl))
                .ToList();
        }
        catch (ApiException)
        {
            return [];
        }
    }
}
