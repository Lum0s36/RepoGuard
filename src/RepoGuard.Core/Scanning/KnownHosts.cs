using RepoGuard.Core.Models;

namespace RepoGuard.Core.Scanning;

public static class KnownHosts
{
    private static readonly string[] Registries =
    [
        "nuget.org", "npmjs.org", "npmjs.com", "pypi.org", "pythonhosted.org", "crates.io",
        "rubygems.org", "microsoft.com", "aka.ms", "nodejs.org", "visualstudio.com"
    ];

    private static readonly string[] GitHubHosts =
    [
        "github.com", "githubusercontent.com"
    ];

    public static Severity Classify(string host)
    {
        host = host.Trim().ToLowerInvariant();
        if (Matches(host, Registries))
        {
            return Severity.Low;
        }

        return Matches(host, GitHubHosts) ? Severity.Warning : Severity.High;
    }

    private static bool Matches(string host, string[] domains) =>
        domains.Any(d => host == d || host.EndsWith("." + d, StringComparison.Ordinal));
}
