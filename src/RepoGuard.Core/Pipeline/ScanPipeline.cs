using RepoGuard.Core.Git;
using RepoGuard.Core.GitHub;
using RepoGuard.Core.Install;
using RepoGuard.Core.Language;
using RepoGuard.Core.Logging;
using RepoGuard.Core.Models;
using RepoGuard.Core.Scanners;
using RepoGuard.Core.Scanning;
using RepoGuard.Core.Settings;
using RepoGuard.Core.Tools;

namespace RepoGuard.Core.Pipeline;

public sealed record CloneScanOutcome(ScanResult Result, CollectStats Stats, IReadOnlyList<string> Notes);

public sealed class ScanPipeline : IDisposable
{
    private const string Cat = "Pipeline";

    private readonly ISettingsService _settings;
    private readonly ExternalScanService _external;

    public ScanPipeline(ISettingsService settings, IInstallConsent consent)
    {
        _settings = settings;
        var tools = new ToolManager(consent);
        _external = new ExternalScanService(tools);
        Translator = new TranslationService(tools, consent);
    }

    public TranslationService Translator { get; }
    public RepoSnapshot? Snapshot { get; private set; }
    public ClonedRepo? Clone { get; private set; }
    public int CommitCount { get; private set; }
    public ScanResult? LastResult { get; private set; }
    public bool ReducedScope { get; private set; }
    public bool PartialScan { get; private set; }

    public string? Token =>
        TokenProtector.Unprotect(_settings.Current.ProtectedGitHubToken) is { Length: > 0 } t ? t : null;

    public async Task<ScanResult> Stage1Async(GitHubRepoRef repo, IProgress<string> progress, CancellationToken ct)
    {
        Reset();
        var logged = new LoggingProgress(progress);
        Log.Info(Cat, $"Stage 1: online scan of {repo.FullName}");

        var snapshot = await new OnlineScanner(Token).CollectAsync(repo, logged, ct);
        Snapshot = snapshot;
        logged.Report($"Analyzing {snapshot.Files.Count} files...");
        var result = await Task.Run(() => CreateEngine().Scan(snapshot.Files, ct), ct);
        LastResult = result;
        LogResult("Stage 1", result);
        return result;
    }

    public async Task<int> CloneAsync(IProgress<string> progress, CancellationToken ct)
    {
        var snapshot = Snapshot ?? throw new InvalidOperationException("Run Stage 1 first.");
        var logged = new LoggingProgress(progress);
        DisposeClone();

        Log.Info(Cat, $"Stage 2: cloning {snapshot.Repo.FullName} into a temp folder (bare, no checkout)");
        Clone = await RepoCloner.CloneAsync(snapshot.Repo, Token, logged, ct);
        logged.Report("Counting commits...");
        var path = Clone.Path;
        CommitCount = await Task.Run(() => HistoryCollector.CountCommits(path, ct), ct);
        Log.Info(Cat, $"Clone ready: {CommitCount} commit(s).");
        return CommitCount;
    }

    public async Task<CloneScanOutcome> ScanCloneAsync(
        ScanScope scope, bool useGitleaks, bool useSemgrep, IProgress<string> progress, CancellationToken ct)
    {
        var clone = Clone ?? throw new InvalidOperationException("No clone available.");
        var logged = new LoggingProgress(progress);
        Log.Info(Cat, $"Scanning clone: files={scope.Files}, history={(scope.CommitDepth?.ToString() ?? "all")}");
        logged.Report("Scanning clone...");

        var collector = new HistoryCollector(clone.Path);
        var result = await Task.Run(() => CreateEngine().Scan(collector.Enumerate(scope, ct), ct), ct);
        var notes = new List<string>();

        if (!result.IsBlocked && (useGitleaks || useSemgrep))
        {
            var options = new ExternalScanOptions(useGitleaks, useSemgrep, _settings.Current.SemgrepConfig);
            var external = await _external.RunAsync(clone.Path, scope, options, logged, ct);
            result = result.With(external.Findings);
            notes.AddRange(external.Notes);
            foreach (var note in external.Notes)
            {
                Log.Info(Cat, note);
            }
        }

        LastResult = result;
        ReducedScope = scope.Files != FileSelection.All || scope.CommitDepth is not null;
        PartialScan = collector.Stats.Truncated;
        LogResult("Stage 2", result);

        if (result.IsBlocked)
        {
            Log.Warning(Cat, "Blocking findings: deleting the clone, nothing is moved or opened.");
            DisposeClone();
        }

        return new CloneScanOutcome(result, collector.Stats, notes);
    }

    public IReadOnlyList<string> InstallCaveats()
    {
        var caveats = new List<string>();
        if (LastResult is { Findings.Count: > 0 } r)
        {
            caveats.Add($"{r.Findings.Count} non-blocking finding(s) were reported.");
        }

        if (ReducedScope)
        {
            caveats.Add("The scan scope was reduced (not all files / full history).");
        }

        if (PartialScan)
        {
            caveats.Add("The scan was partial (size limit reached).");
        }

        return caveats;
    }

    public string? InstallBlocker(RepoMode mode)
    {
        if (Clone is null || Snapshot is null)
        {
            return "Run the clone scan (Stage 2) first.";
        }

        if (LastResult?.IsBlocked == true)
        {
            return "Blocking findings exist.";
        }

        if (!Directory.Exists(_settings.Current.SourcesFolder))
        {
            return "Set an existing sources folder in Settings first.";
        }

        return mode == RepoMode.ForkAndClone && Token is null
            ? "Fork mode needs a GitHub token. Set it in Settings."
            : null;
    }

    public async Task<InstallResult> InstallAsync(RepoMode mode, IProgress<string> progress, CancellationToken ct)
    {
        if (InstallBlocker(mode) is { } reason)
        {
            throw new InvalidOperationException(reason);
        }

        var request = new InstallRequest(Snapshot!.Repo, mode, Clone!.Path, _settings.Current.SourcesFolder, Token);
        Log.Info(Cat, $"Installing {Snapshot.Repo.FullName} ({mode}) into {request.SourcesFolder}");
        var result = await RepoInstaller.InstallAsync(request, new LoggingProgress(progress), ct);
        Log.Info(Cat, result.Summary);
        DisposeClone();
        return result;
    }

    public string LaunchVisualStudio(InstallResult result)
    {
        var message = VisualStudioLauncher.Launch(_settings.Current.VisualStudioPath, result.TargetPath, result.SolutionPath);
        Log.Info(Cat, message);
        return message;
    }

    public void DisposeClone()
    {
        Clone?.Dispose();
        Clone = null;
    }

    public void Dispose() => DisposeClone();

    private void Reset()
    {
        DisposeClone();
        Snapshot = null;
        LastResult = null;
        CommitCount = 0;
        ReducedScope = false;
        PartialScan = false;
    }

    private static ScanEngine CreateEngine() =>
        new(language: new ProseLanguageAnalyzer(new LinguaLanguageDetector()));

    private static void LogResult(string stage, ScanResult result)
    {
        Log.Info(Cat, $"{stage}: {result.FilesScanned} files scanned, {result.Findings.Count} finding(s), blocked={result.IsBlocked}");
        foreach (var f in result.Findings)
        {
            Log.Verbose(Cat, $"{f.Severity} {f.RuleId} {f.FilePath}:{f.Line}" + (f.Commit is null ? "" : $" @{f.Commit}"));
        }
    }

    private sealed class LoggingProgress(IProgress<string> inner) : IProgress<string>
    {
        public void Report(string value)
        {
            Log.Verbose("Progress", value);
            inner.Report(value);
        }
    }
}
