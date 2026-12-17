using RepoGuard.Core.Models;

namespace RepoGuard.Core.Cli;

public sealed record CliOptions(
    bool Console,
    string? Url,
    RepoMode? Mode,
    bool Yes,
    bool InstallTools,
    bool Help,
    IReadOnlyList<string> Unknown)
{
    public const string Usage = """
        repoguard [--console] [--url <github-url>] [--mode clone|fork] [--yes] [--install-tools]

          --console         Run without the UI (prompts in this terminal).
          --url <url>       Repository to scan (skips the URL prompt).
          --mode <m>        clone (default) or fork.
          --yes, -y         Accept defaults and confirmations (full scan, Gitleaks and Semgrep on).
          --install-tools   With --yes: also allow installing missing tools (Git, Gitleaks, Python, Semgrep, Argos).
          --help, -h        Show this text.

        Exit codes: 0 ok, 1 error, 2 blocked by findings, 3 cancelled.
        """;

    public static CliOptions Parse(IEnumerable<string> args)
    {
        var list = args.ToList();
        var console = false;
        var yes = false;
        var installTools = false;
        var help = false;
        string? url = null;
        RepoMode? mode = null;
        var unknown = new List<string>();

        for (var i = 0; i < list.Count; i++)
        {
            var a = list[i];
            switch (a.ToLowerInvariant())
            {
                case "--console" or "-c" or "/console":
                    console = true;
                    break;
                case "--yes" or "-y":
                    yes = true;
                    break;
                case "--install-tools":
                    installTools = true;
                    break;
                case "--help" or "-h" or "/?":
                    help = true;
                    break;
                case "--url" when i + 1 < list.Count:
                    url = list[++i];
                    break;
                case "--mode" when i + 1 < list.Count:
                    var m = list[++i].ToLowerInvariant();
                    if (m is "clone")
                    {
                        mode = RepoMode.Clone;
                    }
                    else if (m is "fork")
                    {
                        mode = RepoMode.ForkAndClone;
                    }
                    else
                    {
                        unknown.Add($"--mode {m}");
                    }

                    break;
                default:
                    if (!a.StartsWith('-') && url is null && console)
                    {
                        url = a;
                    }
                    else
                    {
                        unknown.Add(a);
                    }

                    break;
            }
        }

        return new CliOptions(console || help, url, mode, yes, installTools, help, unknown);
    }
}
