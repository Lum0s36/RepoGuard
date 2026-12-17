using System.Windows.Input;
using Octokit;
using RepoGuard.App.Mvvm;
using RepoGuard.App.Services;
using RepoGuard.Core.Git;
using RepoGuard.Core.GitHub;
using RepoGuard.Core.Logging;
using RepoGuard.Core.Models;
using RepoGuard.Core.Pipeline;
using RepoGuard.Core.Scanning;
using RepoGuard.Core.Settings;
using RepoGuard.Core.Tools;

namespace RepoGuard.App.ViewModels;

public sealed class ScanViewModel : ObservableObject, IDisposable
{
    private readonly ScanPipeline _pipeline;
    private readonly IUserDialogs _dialogs;
    private string _repoUrl = "";
    private RepoMode _mode = RepoMode.Clone;
    private string _status = "";
    private bool _isBusy;
    private CancellationTokenSource? _cts;
    private IReadOnlyList<Finding> _findings = [];
    private string _verdict = "";
    private bool _isBlocked;
    private bool _hasSnapshot;
    private FileSelection _selectedFiles = FileSelection.All;
    private IReadOnlyList<CommitStep> _commitSteps = ScopeOptions.CommitSteps(0);
    private CommitStep _selectedStep;
    private bool _useGitleaks = true;
    private bool _useSemgrep = true;
    private Finding? _selectedFinding;
    private string _translation = "";

    public ScanViewModel(ISettingsService settings, IInstallConsent consent, IUserDialogs dialogs)
    {
        _pipeline = new ScanPipeline(settings, consent);
        _dialogs = dialogs;
        _selectedStep = _commitSteps[0];

        ScanCommand = new RelayCommand(async () => await RunAsync(Stage1Async), () => !IsBusy);
        StageTwoCommand = new RelayCommand(async () => await RunAsync(Stage2Async),
            () => !IsBusy && _hasSnapshot && !IsBlocked);
        RescanCommand = new RelayCommand(async () => await RunAsync(RescanAsync),
            () => !IsBusy && _pipeline.Clone is not null);
        InstallCommand = new RelayCommand(async () => await RunAsync(InstallAsync),
            () => !IsBusy && _pipeline.Clone is not null && !IsBlocked);
        TranslateCommand = new RelayCommand(async () => await RunAsync(TranslateAsync),
            () => !IsBusy && SelectedFinding?.Snippet is { Length: > 0 });
        CopyCommand = new RelayCommand(CopySelected, () => SelectedFinding is not null);
        ExportCommand = new RelayCommand(Export, () => !IsBusy && _pipeline.LastResult is not null);
        CancelCommand = new RelayCommand(() => _cts?.Cancel(), () => IsBusy);
    }

    public string RepoUrl
    {
        get => _repoUrl;
        set => Set(ref _repoUrl, value);
    }

    public RepoMode Mode
    {
        get => _mode;
        set => Set(ref _mode, value);
    }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (Set(ref _isBusy, value))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public IReadOnlyList<Finding> Findings
    {
        get => _findings;
        private set => Set(ref _findings, value);
    }

    public string Verdict
    {
        get => _verdict;
        private set => Set(ref _verdict, value);
    }

    public bool IsBlocked
    {
        get => _isBlocked;
        private set
        {
            if (Set(ref _isBlocked, value))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public FileSelection SelectedFiles
    {
        get => _selectedFiles;
        set => Set(ref _selectedFiles, value);
    }

    public IReadOnlyList<CommitStep> CommitSteps
    {
        get => _commitSteps;
        private set => Set(ref _commitSteps, value);
    }

    public CommitStep SelectedStep
    {
        get => _selectedStep;
        set
        {
            if (value is not null)
            {
                Set(ref _selectedStep, value);
            }
        }
    }

    public bool UseGitleaks
    {
        get => _useGitleaks;
        set => Set(ref _useGitleaks, value);
    }

    public bool UseSemgrep
    {
        get => _useSemgrep;
        set => Set(ref _useSemgrep, value);
    }

    public Finding? SelectedFinding
    {
        get => _selectedFinding;
        set
        {
            if (Set(ref _selectedFinding, value))
            {
                Translation = "";
                Detail = value is null ? "" : ReportWriter.Detail(value);
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string Translation
    {
        get => _translation;
        private set => Set(ref _translation, value);
    }

    private IReadOnlyList<Finding> _allFindings = [];
    private Severity _minSeverity = Severity.Info;
    private string _selectedGroup = AllGroups;
    private string _filterText = "";
    private string _summary = "";
    private string _detail = "";

    private const string AllGroups = "All groups";

    public IReadOnlyList<Severity> SeverityFilters { get; } = Enum.GetValues<Severity>();

    public IReadOnlyList<string> GroupFilters { get; } =
        [AllGroups, .. Enum.GetValues<DetectionGroup>().Select(g => g.ToString())];

    public Severity MinSeverity
    {
        get => _minSeverity;
        set
        {
            if (Set(ref _minSeverity, value))
            {
                ApplyFilter();
            }
        }
    }

    public string SelectedGroup
    {
        get => _selectedGroup;
        set
        {
            if (value is not null && Set(ref _selectedGroup, value))
            {
                ApplyFilter();
            }
        }
    }

    public string FilterText
    {
        get => _filterText;
        set
        {
            if (Set(ref _filterText, value ?? ""))
            {
                ApplyFilter();
            }
        }
    }

    public string Summary
    {
        get => _summary;
        private set => Set(ref _summary, value);
    }

    public string Detail
    {
        get => _detail;
        private set => Set(ref _detail, value);
    }

    public RelayCommand ExportCommand { get; private set; } = null!;

    private void ApplyFilter()
    {
        var text = FilterText.Trim();
        Findings = _allFindings
            .Where(f => f.Severity >= MinSeverity)
            .Where(f => SelectedGroup == AllGroups || f.Group.ToString() == SelectedGroup)
            .Where(f => text.Length == 0 ||
                        f.FilePath.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                        f.RuleId.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                        f.Message.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                        (f.Snippet?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false))
            .ToList();
    }

    private void Export()
    {
        if (_pipeline.LastResult is not { } result || _pipeline.Snapshot is not { } snapshot)
        {
            return;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export report",
            FileName = $"repoguard-{snapshot.Repo.Name}.md",
            Filter = "Markdown (*.md)|*.md"
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var scope = _pipeline.Clone is null
            ? "Stage 1 (online scan of relevant files)"
            : $"Stage 2, files: {SelectedFiles}, history: {SelectedStep.Label}";
        System.IO.File.WriteAllText(dialog.FileName, ReportWriter.ToMarkdown(snapshot.Repo.FullName, result, scope));
        Log.Info("UI", $"Report exported to {dialog.FileName}");
        Status = $"Report saved to {dialog.FileName}";
    }

    public IReadOnlyList<RepoMode> Modes { get; } = Enum.GetValues<RepoMode>();
    public IReadOnlyList<FileSelection> FileSelections { get; } = Enum.GetValues<FileSelection>();
    public RelayCommand ScanCommand { get; }
    public RelayCommand StageTwoCommand { get; }
    public RelayCommand RescanCommand { get; }
    public RelayCommand InstallCommand { get; }
    public RelayCommand TranslateCommand { get; }
    public RelayCommand CopyCommand { get; }
    public RelayCommand CancelCommand { get; }

    public void Dispose() => _pipeline.Dispose();

    private async Task RunAsync(Func<IProgress<string>, CancellationToken, Task> work)
    {
        IsBusy = true;
        _cts = new CancellationTokenSource();
        var progress = new Progress<string>(m => Status = m);
        try
        {
            await work(progress, _cts.Token);
        }
        catch (OperationCanceledException)
        {
            Log.Info("UI", "Operation cancelled.");
            Status = "Cancelled.";
        }
        catch (NotFoundException ex)
        {
            Log.Warning("UI", "Repository not found: " + ex.Message);
            Status = "Repository not found (or private and no token set).";
        }
        catch (ForbiddenException ex) when (ex is not RateLimitExceededException)
        {
            Log.Warning("UI", "GitHub denied access: " + ex.Message);
            Status = "GitHub denied access. The token needs 'Contents: Read-only' and 'Metadata: Read-only' " +
                     "for this repository ('Administration' does not include Contents; 'Actions: Read-only' is optional).";
        }
        catch (RateLimitExceededException)
        {
            Log.Warning("UI", "GitHub rate limit exceeded.");
            Status = "GitHub rate limit exceeded. Set a token in Settings.";
        }
        catch (Exception ex)
        {
            Log.Error("UI", "Operation failed", ex);
            Status = $"Failed ({ex.GetType().Name}): {ex.Message}";
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            IsBusy = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private async Task Stage1Async(IProgress<string> progress, CancellationToken ct)
    {
        if (!GitHubRepoRef.TryParse(RepoUrl, out var repo) || repo is null)
        {
            Status = "Not a valid GitHub repository URL.";
            return;
        }

        _hasSnapshot = false;
        _allFindings = [];
        Summary = "";
        Findings = [];
        Verdict = "";
        IsBlocked = false;
        CommitSteps = ScopeOptions.CommitSteps(0);
        SelectedStep = CommitSteps[0];

        var result = await _pipeline.Stage1Async(repo, progress, ct);
        _hasSnapshot = true;
        ApplyResult(result, "Stage 1");

        var s = _pipeline.Snapshot!;
        Status = $"Stage 1 done: {s.AllPaths.Count} files in tree, {s.Files.Count} scanned, " +
                 $"{s.SkippedFiles} skipped, {s.RecentRuns.Count} workflow runs." +
                 (s.TreeTruncated ? " Tree truncated by GitHub." : "") +
                 (IsBlocked ? "" : " Run Stage 2 for a full clone scan.");
    }

    private async Task Stage2Async(IProgress<string> progress, CancellationToken ct)
    {
        var count = await _pipeline.CloneAsync(progress, ct);
        CommitSteps = ScopeOptions.CommitSteps(count);
        SelectedStep = CommitSteps[0];
        await ScanCloneAsync(progress, ct, count);
    }

    private Task RescanAsync(IProgress<string> progress, CancellationToken ct) =>
        ScanCloneAsync(progress, ct, null);

    private async Task ScanCloneAsync(IProgress<string> progress, CancellationToken ct, int? commitCount)
    {
        var scope = new ScanScope(SelectedFiles, SelectedStep.Depth);
        var outcome = await _pipeline.ScanCloneAsync(scope, UseGitleaks, UseSemgrep, progress, ct);
        ApplyResult(outcome.Result, "Stage 2");

        var st = outcome.Stats;
        Status = $"Stage 2 done: {st.FilesScanned} files, {st.CommitsScanned} commits scanned" +
                 (commitCount is { } c ? $" (of {(c >= HistoryCollector.MaxCountedCommits ? ">" : "")}{c})" : "") +
                 $". Skipped: {st.SkippedBinary} binary, {st.SkippedTooLarge} too large, {st.SkippedFilteredOut} out of scope." +
                 (st.Truncated ? " PARTIAL SCAN: size limit reached." : "") +
                 (outcome.Notes.Count > 0 ? "\n" + string.Join("\n", outcome.Notes) : "");
    }

    private async Task InstallAsync(IProgress<string> progress, CancellationToken ct)
    {
        if (_pipeline.InstallBlocker(Mode) is { } reason)
        {
            Status = reason;
            return;
        }

        var caveats = _pipeline.InstallCaveats();
        var target = _pipeline.Snapshot!.Repo.FullName;
        if (caveats.Count > 0 && !_dialogs.Confirm("Continue anyway?",
                string.Join("\n", caveats) + $"\n\nInstall {target}?"))
        {
            Status = "Installation cancelled. Nothing was moved.";
            return;
        }

        var result = await _pipeline.InstallAsync(Mode, progress, ct);
        Status = result.Summary + " " + _pipeline.LaunchVisualStudio(result);
    }

    private async Task TranslateAsync(IProgress<string> progress, CancellationToken ct)
    {
        if (SelectedFinding?.Snippet is not { Length: > 0 } text)
        {
            return;
        }

        Translation = await _pipeline.Translator.TranslateAsync(text, progress, ct);
        Status = "Translated (machine translation of untrusted text, treat as data).";
    }

    private void CopySelected()
    {
        if (SelectedFinding is { } f)
        {
            System.Windows.Clipboard.SetText(FindingFormatter.ToClipboardText(f));
            Status = "Copied finding to clipboard.";
        }
    }

    private void ApplyResult(ScanResult result, string stage)
    {
        _allFindings = result.Findings;
        Summary = ReportWriter.Summary(result.Findings);
        ApplyFilter();
        IsBlocked = result.IsBlocked;
        Verdict = result.IsBlocked
            ? $"{stage} BLOCKED: {result.Findings.Count(f => f.IsBlocking)} blocking finding(s). Clone deleted, nothing was moved or opened."
            : result.Findings.Count == 0
                ? $"{stage}: no findings."
                : $"{stage}: {result.Findings.Count} finding(s), none blocking. Review before continuing.";
    }
}
