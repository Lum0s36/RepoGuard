namespace RepoGuard.Core.Tools;

public static class ToolInstaller
{
    private static readonly Dictionary<string, string> WingetIds = new()
    {
        ["git"] = "Git.Git",
        ["gitleaks"] = "Gitleaks.Gitleaks",
        ["python"] = "Python.Python.3.12"
    };

    private static readonly string[] WingetCommon =
        ["-e", "--silent", "--accept-package-agreements", "--accept-source-agreements"];

    private static readonly Dictionary<string, string> PipPackages = new()
    {
        ["semgrep"] = "semgrep",
        ["argos"] = "argostranslate"
    };

    public static string Preview(ToolDef tool) => tool.Id switch
    {
        _ when PipPackages.TryGetValue(tool.Id, out var pkg) => $"py -3 -m pip install --user --upgrade {pkg}",
        _ when WingetIds.TryGetValue(tool.Id, out var id) =>
            $"winget install --id {id} {string.Join(' ', WingetCommon)}",
        _ => "(no installer available)"
    };

    public static async Task<(bool Ok, string Message)> InstallAsync(
        ToolDef tool, IProgress<string>? progress, CancellationToken ct)
    {
        if (PipPackages.TryGetValue(tool.Id, out var package))
        {
            return await PipInstallAsync(package, progress, ct);
        }

        if (!WingetIds.TryGetValue(tool.Id, out var id))
        {
            return (false, $"No installer defined for {tool.DisplayName}.");
        }

        var winget = ToolEnvironment.FindExecutable(
            ["winget.exe"],
            [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps")]);
        if (winget is null)
        {
            return (false, "winget was not found. Install 'App Installer' from the Microsoft Store or install the tool manually.");
        }

        var args = new List<string> { "install", "--id", id };
        args.AddRange(WingetCommon);
        var result = await ProcessRunner.RunAsync(winget, args, TimeSpan.FromMinutes(15), ct,
            onLine: line => Report(progress, tool.DisplayName, line));
        return (!result.TimedOut, Tail(result));
    }

    private static async Task<(bool Ok, string Message)> PipInstallAsync(
        string package, IProgress<string>? progress, CancellationToken ct)
    {
        var py = ToolEnvironment.FindExecutable(["py.exe"], []);
        List<string> args;
        if (py is not null)
        {
            args = ["-3", "-m", "pip", "install", "--user", "--upgrade", package];
        }
        else
        {
            py = ToolEnvironment.FindExecutable(["python.exe"], KnownTools.Python.ExtraDirs(), rejectWindowsApps: true);
            if (py is null)
            {
                return (false, "Python was not found after installation.");
            }

            args = ["-m", "pip", "install", "--user", "--upgrade", package];
        }

        var result = await ProcessRunner.RunAsync(py, args, TimeSpan.FromMinutes(15), ct,
            onLine: line => Report(progress, package, line));
        return (result.ExitCode == 0, Tail(result));
    }

    private static void Report(IProgress<string>? progress, string name, string line)
    {
        var text = line.Trim();
        if (text.Length > 1 && text.Any(char.IsLetterOrDigit))
        {
            progress?.Report($"Installing {name}: {text}");
        }
    }

    private static string Tail(ProcessResult r)
    {
        var text = (r.StdErr.Length > 0 ? r.StdErr : r.StdOut).Trim();
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return r.TimedOut ? "Installation timed out." : string.Join(" | ", lines.TakeLast(3));
    }
}
