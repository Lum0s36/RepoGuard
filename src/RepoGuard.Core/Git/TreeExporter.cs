using LibGit2Sharp;
using RepoGuard.Core.GitHub;
using RepoGuard.Core.Scanning;

namespace RepoGuard.Core.Git;

public sealed record ExportStats(int Exported, int Skipped);

public static class TreeExporter
{
    private const long MaxFileBytes = 2 * 1024 * 1024;
    private const long MaxTotalBytes = 300L * 1024 * 1024;

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    public static bool TryMakeSafe(string gitPath, out string relative)
    {
        relative = "";
        var parts = gitPath.Split('/');
        var invalid = Path.GetInvalidFileNameChars();

        foreach (var part in parts)
        {
            if (part.Length == 0 || part is "." or ".." ||
                part.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
                part.EndsWith('.') || part.EndsWith(' ') ||
                part.IndexOfAny(invalid) >= 0 ||
                Reserved.Contains(part.Split('.')[0]))
            {
                return false;
            }
        }

        relative = string.Join(Path.DirectorySeparatorChar, parts);
        return true;
    }

    public static ExportStats Export(string repoPath, string destDir, FileSelection selection, CancellationToken ct)
    {
        using var repo = new Repository(repoPath);
        var root = Path.GetFullPath(destDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(root);

        var exported = 0;
        var skipped = 0;
        long total = 0;

        if (repo.Head.Tip is null)
        {
            return new ExportStats(0, 0);
        }

        foreach (var (path, blob) in HistoryCollector.WalkTree(repo.Head.Tip.Tree, ""))
        {
            ct.ThrowIfCancellationRequested();

            var allowed = selection == FileSelection.All
                ? blob.Size <= MaxFileBytes
                : RelevantFileFilter.IsRelevant(path, blob.Size);

            if (!allowed || total + blob.Size > MaxTotalBytes || !TryMakeSafe(path, out var relative))
            {
                skipped++;
                continue;
            }

            var target = Path.GetFullPath(Path.Combine(root, relative));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                skipped++;
                continue;
            }

            using var stream = blob.GetContentStream();
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            var bytes = ms.ToArray();

            if (Array.IndexOf(bytes, (byte)0, 0, Math.Min(bytes.Length, 8000)) >= 0)
            {
                skipped++;
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, bytes);
            total += bytes.Length;
            exported++;
        }

        return new ExportStats(exported, skipped);
    }
}
