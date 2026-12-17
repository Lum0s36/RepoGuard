using LibGit2Sharp;
using RepoGuard.Core.GitHub;
using RepoGuard.Core.Scanning;

namespace RepoGuard.Core.Git;

public sealed class CollectStats
{
    public int FilesScanned { get; internal set; }
    public int CommitsScanned { get; internal set; }
    public int SkippedBinary { get; internal set; }
    public int SkippedTooLarge { get; internal set; }
    public int SkippedFilteredOut { get; internal set; }
    public bool Truncated { get; internal set; }
}

public sealed class HistoryCollector(string repoPath)
{
    public const int MaxCountedCommits = 100_000;
    private const long MaxFileBytesAll = 2 * 1024 * 1024;
    private const long MaxHistoryFileBytes = 256 * 1024;
    private const long MaxTotalBytes = 1024L * 1024 * 1024;

    public CollectStats Stats { get; } = new();

    public static int CountCommits(string repoPath, CancellationToken ct = default)
    {
        using var repo = new Repository(repoPath);
        var count = 0;
        foreach (var _ in repo.Commits.QueryBy(new CommitFilter { IncludeReachableFrom = repo.Head }))
        {
            ct.ThrowIfCancellationRequested();
            if (++count >= MaxCountedCommits)
            {
                break;
            }
        }

        return count;
    }

    public IEnumerable<SnapshotFile> Enumerate(ScanScope scope, CancellationToken ct = default)
    {
        using var repo = new Repository(repoPath);
        var seen = new HashSet<ObjectId>();
        long totalBytes = 0;

        var head = repo.Head.Tip;
        if (head is null)
        {
            yield break;
        }

        foreach (var (path, blob) in WalkTree(head.Tree, ""))
        {
            ct.ThrowIfCancellationRequested();
            if (!seen.Add(blob.Id))
            {
                continue;
            }

            if (!TryRead(blob, path, scope, ref totalBytes, out var content))
            {
                if (Stats.Truncated)
                {
                    yield break;
                }

                continue;
            }

            Stats.FilesScanned++;
            yield return new SnapshotFile(path, content);
        }

        if (scope.CommitDepth is null or > 0)
        {
            var filter = new CommitFilter { IncludeReachableFrom = repo.Head };
            var commits = repo.Commits.QueryBy(filter);
            var limit = scope.CommitDepth ?? int.MaxValue;

            foreach (var commit in commits.Take(limit))
            {
                ct.ThrowIfCancellationRequested();
                Stats.CommitsScanned++;

                var parent = commit.Parents.FirstOrDefault();
                var changes = repo.Diff.Compare<TreeChanges>(parent?.Tree, commit.Tree);
                var shortSha = commit.Sha[..8];

                foreach (var change in changes.Where(c => c.Status is ChangeKind.Added or ChangeKind.Modified or ChangeKind.Renamed or ChangeKind.Copied))
                {
                    if (commit.Tree[change.Path]?.Target is not Blob blob || !seen.Add(blob.Id))
                    {
                        continue;
                    }

                    if (!TryRead(blob, change.Path, scope, ref totalBytes, out var content, history: true))
                    {
                        if (Stats.Truncated)
                        {
                            yield break;
                        }

                        continue;
                    }

                    Stats.FilesScanned++;
                    yield return new SnapshotFile(change.Path, content, shortSha);
                }
            }
        }
    }

    private bool TryRead(Blob blob, string path, ScanScope scope, ref long totalBytes, out string content, bool history = false)
    {
        content = "";

        if (scope.Files == FileSelection.RelevantOnly)
        {
            if (!RelevantFileFilter.IsRelevant(path, blob.Size))
            {
                Stats.SkippedFilteredOut++;
                return false;
            }
        }
        else if (blob.Size > (history ? MaxHistoryFileBytes : MaxFileBytesAll))
        {
            Stats.SkippedTooLarge++;
            return false;
        }

        if (totalBytes + blob.Size > MaxTotalBytes)
        {
            Stats.Truncated = true;
            return false;
        }

        using var stream = blob.GetContentStream();
        var buffer = new byte[blob.Size];
        var read = 0;
        while (read < buffer.Length)
        {
            var n = stream.Read(buffer, read, buffer.Length - read);
            if (n == 0)
            {
                break;
            }

            read += n;
        }

        if (Array.IndexOf(buffer, (byte)0, 0, Math.Min(read, 8000)) >= 0)
        {
            Stats.SkippedBinary++;
            return false;
        }

        totalBytes += read;
        content = System.Text.Encoding.UTF8.GetString(buffer, 0, read);
        return true;
    }

    internal static IEnumerable<(string Path, Blob Blob)> WalkTree(Tree tree, string prefix)
    {
        foreach (var entry in tree)
        {
            var path = prefix.Length == 0 ? entry.Name : prefix + "/" + entry.Name;
            switch (entry.Target)
            {
                case Blob blob:
                    yield return (path, blob);
                    break;
                case Tree sub:
                    foreach (var item in WalkTree(sub, path))
                    {
                        yield return item;
                    }

                    break;
            }
        }
    }
}
