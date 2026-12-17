using System.Text.RegularExpressions;
using RepoGuard.Core.Models;

namespace RepoGuard.Core.Scanning;

public enum FileScope
{
    Any,
    Code
}

public sealed record Rule(
    string Id,
    DetectionGroup Group,
    Severity Severity,
    string Message,
    Regex Pattern,
    FileScope Scope = FileScope.Code,
    Func<string, bool>? PathFilter = null,
    Func<Match, Severity>? Refine = null,
    Func<Match, string>? MessageFor = null);
