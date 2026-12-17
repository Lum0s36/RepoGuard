namespace RepoGuard.Core.GitHub;

public sealed record SnapshotFile(string Path, string Content, string? Commit = null);

public sealed record WorkflowRunInfo(long Id, string Name, string Status, string? Conclusion, string Url);

public sealed class RepoSnapshot
{
    public required GitHubRepoRef Repo { get; init; }
    public required string DefaultBranch { get; init; }
    public required IReadOnlyList<string> AllPaths { get; init; }
    public required IReadOnlyList<SnapshotFile> Files { get; init; }
    public required IReadOnlyList<WorkflowRunInfo> RecentRuns { get; init; }
    public bool TreeTruncated { get; init; }
    public int SkippedFiles { get; init; }
}
