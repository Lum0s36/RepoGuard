using System.Text;
using RepoGuard.Core.GitHub;
using RepoGuard.Core.Logging;
using RepoGuard.Core.Models;
using RepoGuard.Core.Pipeline;
using RepoGuard.Core.Scanning;
using RepoGuard.Core.Settings;
using RepoGuard.Core.Tools;

namespace RepoGuard.Core.Cli;

public sealed class ConsoleHost(ISettingsService settings, CliOptions options, TextReader input, TextWriter output)
{
    public const int Ok = 0, Failed = 1, Blocked = 2, Cancelled = 3;

    private const int MaxRows = 40;

    public async Task<int> RunAsync(CancellationToken ct)
    {
        if (options.Help)
        {
            output.WriteLine(CliOptions.Usage);
            return Ok;
        }

        foreach (var u in options.Unknown)
        {
            output.WriteLine($"Ignoring unknown argument: {u}");
        }

        using var pipeline = new ScanPipeline(settings, new ConsoleInstallConsent(this));
        var progress = new ConsoleProgress(output);

        try
        {
            output.WriteLine("RepoGuard console mode");
            EnsureSourcesFolder();

            var repo = AskRepo();
            if (repo is null)
            {
                return Failed;
            }

            var mode = options.Mode ?? AskMode();

            output.WriteLine($"\nStage 1: scanning {repo.FullName} online...");
            var stage1 = await pipeline.Stage1Async(repo, progress, ct);
            progress.Finish();
            PrintResult("Stage 1", stage1);
            if (stage1.IsBlocked)
            {
                return Blocked;
            }

            if (!Confirm("Run Stage 2 (clone into a temp folder and scan everything)?", true))
            {
                output.WriteLine("Stopped after Stage 1. Nothing was downloaded.");
                return Ok;
            }

            var count = await pipeline.CloneAsync(progress, ct);
            progress.Finish();
            output.WriteLine($"Cloned. {count} commit(s) in history.");

            var scope = AskScope(count);
            var gitleaks = Confirm("Use Gitleaks (secrets in history)?", true);
            var semgrep = Confirm("Use Semgrep (static analysis)?", true);

            var outcome = await pipeline.ScanCloneAsync(scope, gitleaks, semgrep, progress, ct);
            progress.Finish();
            foreach (var note in outcome.Notes)
            {
                output.WriteLine(note);
            }

            PrintResult("Stage 2", outcome.Result);
            var st = outcome.Stats;
            output.WriteLine($"Scanned {st.FilesScanned} files, {st.CommitsScanned} commits. Skipped: {st.SkippedBinary} binary, " +
                             $"{st.SkippedTooLarge} too large, {st.SkippedFilteredOut} out of scope.");
            if (outcome.Stats.Truncated)
            {
                output.WriteLine("PARTIAL SCAN: size limit reached.");
            }

            if (outcome.Result.IsBlocked)
            {
                output.WriteLine("BLOCKED. The temporary clone was deleted. Nothing was moved or opened.");
                return Blocked;
            }

            return await InstallAsync(pipeline, mode, progress, ct);
        }
        catch (OperationCanceledException)
        {
            progress.Finish();
            output.WriteLine("Cancelled.");
            return Cancelled;
        }
        catch (Exception ex)
        {
            progress.Finish();
            Log.Error("Console", "Run failed", ex);
            output.WriteLine($"Failed ({ex.GetType().Name}): {ex.Message}");
            return Failed;
        }
    }

    internal bool Confirm(string question, bool defaultYes)
    {
        if (options.Yes)
        {
            output.WriteLine($"{question} -> {(defaultYes ? "yes" : "no")} (--yes)");
            return defaultYes;
        }

        output.Write($"{question} [{(defaultYes ? "Y/n" : "y/N")}] ");
        var answer = input.ReadLine()?.Trim().ToLowerInvariant();
        return string.IsNullOrEmpty(answer) ? defaultYes : answer is "y" or "yes" or "j" or "ja";
    }

    internal bool ConfirmToolInstall(InstallPlan plan)
    {
        output.WriteLine("\nRepoGuard needs the following tools and can install them:");
        foreach (var item in plan.Items)
        {
            output.WriteLine($"  {item.Name} - {item.Purpose}");
            output.WriteLine($"    {item.Command}");
        }

        if (options.Yes)
        {
            output.WriteLine(options.InstallTools ? "Installing (--install-tools)." : "Skipping installation (pass --install-tools to allow it).");
            return options.InstallTools;
        }

        output.Write("Install now? Windows may ask for administrator rights. [y/N] ");
        return input.ReadLine()?.Trim().ToLowerInvariant() is "y" or "yes" or "j" or "ja";
    }

    private async Task<int> InstallAsync(ScanPipeline pipeline, RepoMode mode, ConsoleProgress progress, CancellationToken ct)
    {
        if (pipeline.InstallBlocker(mode) is { } reason)
        {
            output.WriteLine($"Cannot install: {reason}");
            return Failed;
        }

        var caveats = pipeline.InstallCaveats();
        foreach (var c in caveats)
        {
            output.WriteLine($"Note: {c}");
        }

        var prompt = $"Install {pipeline.Snapshot!.Repo.FullName} into {settings.Current.SourcesFolder} ({(mode == RepoMode.Clone ? "clone" : "fork + clone")})?";
        if (!Confirm(prompt, caveats.Count == 0))
        {
            output.WriteLine("Installation cancelled. Nothing was moved.");
            return Ok;
        }

        var result = await pipeline.InstallAsync(mode, progress, ct);
        progress.Finish();
        output.WriteLine(result.Summary);

        if (Confirm("Open in Visual Studio?", true))
        {
            output.WriteLine(pipeline.LaunchVisualStudio(result));
        }

        return Ok;
    }

    private void EnsureSourcesFolder()
    {
        if (Directory.Exists(settings.Current.SourcesFolder))
        {
            return;
        }

        output.Write("Sources folder is not set. Path: ");
        var path = input.ReadLine()?.Trim().Trim('"');
        if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
        {
            output.WriteLine("Folder does not exist; installation will not be possible in this run.");
            return;
        }

        settings.Current.SourcesFolder = path;
        settings.Save();
    }

    private GitHubRepoRef? AskRepo()
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var text = attempt == 0 ? options.Url : null;
            if (text is null)
            {
                output.Write("GitHub repository URL: ");
                text = input.ReadLine();
            }

            if (GitHubRepoRef.TryParse(text, out var repo) && repo is not null)
            {
                return repo;
            }

            output.WriteLine("Not a valid GitHub repository URL.");
            if (text is null)
            {
                break;
            }
        }

        return null;
    }

    private RepoMode AskMode()
    {
        if (options.Yes)
        {
            return RepoMode.Clone;
        }

        output.Write("Mode: [1] Clone  [2] Fork + Clone (default 1): ");
        return input.ReadLine()?.Trim() == "2" ? RepoMode.ForkAndClone : RepoMode.Clone;
    }

    private ScanScope AskScope(int commitCount)
    {
        if (options.Yes)
        {
            return ScanScope.Everything;
        }

        output.Write("Files: [1] all  [2] scripts/project files/workflows/configs only (default 1): ");
        var files = input.ReadLine()?.Trim() == "2" ? FileSelection.RelevantOnly : FileSelection.All;

        var steps = ScopeOptions.CommitSteps(commitCount);
        output.WriteLine("History:");
        for (var i = 0; i < steps.Count; i++)
        {
            output.WriteLine($"  [{i + 1}] {steps[i].Label}");
        }

        output.Write("Choice (default 1): ");
        var choice = int.TryParse(input.ReadLine()?.Trim(), out var n) && n >= 1 && n <= steps.Count ? n : 1;
        return new ScanScope(files, steps[choice - 1].Depth);
    }

    private void PrintResult(string stage, ScanResult result)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"\n{stage}: {result.FilesScanned} files scanned, {result.Findings.Count} finding(s). {ReportWriter.Summary(result.Findings)}");
        foreach (var g in result.Findings.GroupBy(f => (f.Severity, f.RuleId)).OrderByDescending(g => g.Key.Severity).ThenByDescending(g => g.Count()).Take(12))
        {
            sb.AppendLine($"  {g.Key.Severity,-8} {g.Key.RuleId,-10} x{g.Count()}  in {g.Select(f => f.FilePath).Distinct().Count()} file(s)");
        }

        sb.AppendLine();
        foreach (var f in result.Findings.Take(MaxRows))
        {
            var where = f.FilePath + (f.Line is { } l ? $":{l}" : "") + (f.Commit is null ? "" : $" @{f.Commit}");
            sb.AppendLine($"  {f.Severity,-8} {f.RuleId,-10} {where}");
            sb.AppendLine($"           {f.Message}");
        }

        if (result.Findings.Count > MaxRows)
        {
            sb.AppendLine($"  ... and {result.Findings.Count - MaxRows} more (see the session log).");
        }

        sb.Append(result.IsBlocked
            ? $"BLOCKED: {result.Findings.Count(f => f.IsBlocking)} blocking finding(s)."
            : result.Findings.Count == 0 ? "No findings." : "No blocking findings.");
        output.WriteLine(sb.ToString());
    }

    private sealed class ConsoleInstallConsent(ConsoleHost host) : IInstallConsent
    {
        public Task<bool> RequestAsync(InstallPlan plan, CancellationToken ct) =>
            Task.FromResult(host.ConfirmToolInstall(plan));
    }

    private sealed class ConsoleProgress(TextWriter output) : IProgress<string>
    {
        private readonly object _gate = new();
        private DateTime _last = DateTime.MinValue;
        private int _width;

        public void Report(string value)
        {
            lock (_gate)
            {
                if (DateTime.UtcNow - _last < TimeSpan.FromMilliseconds(150))
                {
                    return;
                }

                _last = DateTime.UtcNow;
                var text = value.Length > 110 ? value[..110] : value;
                output.Write("\r" + text.PadRight(_width));
                _width = text.Length;
            }
        }

        public void Finish()
        {
            lock (_gate)
            {
                if (_width > 0)
                {
                    output.Write("\r" + new string(' ', _width) + "\r");
                    _width = 0;
                }
            }
        }
    }
}
