using RepoGuard.Core.Logging;

namespace RepoGuard.Core.Tools;

public sealed class ToolManager(IInstallConsent consent)
{
    private readonly Dictionary<string, ToolStatus> _final = new();

    public async Task<ToolStatus> EnsureAsync(ToolDef tool, IProgress<string>? progress, CancellationToken ct)
    {
        if (_final.TryGetValue(tool.Id, out var cached))
        {
            return cached;
        }

        var own = await ProbeAsync(tool, ct);
        var missing = new List<ToolDef>();
        foreach (var pre in tool.Prerequisites)
        {
            if (!(await ProbeAsync(pre, ct)).Available)
            {
                missing.Add(pre);
            }
        }

        if (!own.Available)
        {
            missing.Add(tool);
        }

        if (missing.Count == 0)
        {
            return Remember(own);
        }

        var plan = new InstallPlan(missing
            .Select(t => new PlannedInstall(t.DisplayName, t.Purpose, ToolInstaller.Preview(t)))
            .ToList());

        Log.Info("Tools", $"Missing: {string.Join(", ", missing.Select(m => m.DisplayName))}. Asking for consent.");
        if (!await consent.RequestAsync(plan, ct))
        {
            Log.Info("Tools", "Installation declined.");
            return Remember(new ToolStatus(tool, false, null, $"{tool.DisplayName} skipped: installation declined."));
        }

        foreach (var t in missing)
        {
            progress?.Report($"Installing {t.DisplayName}...");
            Log.Info("Tools", $"Installing {t.DisplayName}: {ToolInstaller.Preview(t)}");
            var (_, message) = await ToolInstaller.InstallAsync(t, progress, ct);
            var status = await ProbeAsync(t, ct);
            Log.Info("Tools", $"{t.DisplayName} available after install: {status.Available}. {message}");
            if (!status.Available)
            {
                var reason = $"{t.DisplayName} could not be installed: {message}".Trim();
                return Remember(new ToolStatus(tool, false, null, reason));
            }
        }

        return Remember(await ProbeAsync(tool, ct));
    }

    private ToolStatus Remember(ToolStatus status)
    {
        _final[status.Tool.Id] = status;
        return status;
    }

    public static async Task<ToolStatus> ProbeAsync(ToolDef tool, CancellationToken ct)
    {
        var path = ToolEnvironment.FindExecutable(tool.ExeNames, tool.ExtraDirs(), tool.RejectWindowsAppsStub);
        if (path is null)
        {
            return new ToolStatus(tool, false, null, $"{tool.DisplayName} is not installed.");
        }

        try
        {
            var result = await ProcessRunner.RunAsync(path, tool.VersionArgs, TimeSpan.FromSeconds(30), ct);
            return result.ExitCode == 0
                ? new ToolStatus(tool, true, path, result.StdOut.Trim())
                : new ToolStatus(tool, false, null,
                    $"{tool.DisplayName} found but not working: {FirstLine(result.StdErr, result.StdOut)}");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            return new ToolStatus(tool, false, null, $"{tool.DisplayName} found but not startable: {ex.Message}");
        }
    }

    private static string FirstLine(string a, string b) =>
        (a.Length > 0 ? a : b).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault() ?? "";
}
