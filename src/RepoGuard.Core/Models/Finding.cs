namespace RepoGuard.Core.Models;

public sealed record Finding(
    DetectionGroup Group,
    Severity Severity,
    string RuleId,
    string Message,
    string FilePath,
    int? Line = null,
    string? Snippet = null,
    string? Commit = null)
{
    public bool IsBlocking => Severity == Severity.Blocking;
}
