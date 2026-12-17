using RepoGuard.Core.Models;

namespace RepoGuard.Core.Scanning;

public sealed class ScanResult(IReadOnlyList<Finding> findings, int filesScanned)
{
    public IReadOnlyList<Finding> Findings { get; } = findings;
    public int FilesScanned { get; } = filesScanned;
    public bool IsBlocked => Findings.Any(f => f.IsBlocking);
    public Severity? MaxSeverity => Findings.Count == 0 ? null : Findings.Max(f => f.Severity);

    public ScanResult With(IEnumerable<Finding> extra)
    {
        var all = Findings.Concat(extra)
            .OrderByDescending(f => f.Severity)
            .ThenBy(f => f.FilePath, StringComparer.OrdinalIgnoreCase)
            .ThenBy(f => f.Line)
            .ToList();
        return new ScanResult(all, FilesScanned);
    }
}
