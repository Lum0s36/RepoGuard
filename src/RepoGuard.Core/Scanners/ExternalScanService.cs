using RepoGuard.Core.Git;
using RepoGuard.Core.Models;
using RepoGuard.Core.Scanning;
using RepoGuard.Core.Tools;

namespace RepoGuard.Core.Scanners;

public sealed record ExternalScanOptions(bool UseGitleaks, bool UseSemgrep, string SemgrepConfig);

public sealed record ExternalScanOutcome(IReadOnlyList<Finding> Findings, IReadOnlyList<string> Notes);

public sealed class ExternalScanService(ToolManager tools)
{
    public async Task<ExternalScanOutcome> RunAsync(
        string repoPath, ScanScope scope, ExternalScanOptions options,
        IProgress<string> progress, CancellationToken ct)
    {
        var findings = new List<Finding>();
        var notes = new List<string>();

        if (options.UseGitleaks)
        {
            await Guard("Gitleaks", notes, async () =>
            {
                var status = await tools.EnsureAsync(KnownTools.Gitleaks, progress, ct);
                if (!status.Available)
                {
                    notes.Add(status.Message);
                    return;
                }

                progress.Report("Running Gitleaks...");
                var found = await GitleaksScanner.RunAsync(status.Path!, repoPath, scope.CommitDepth, ct);
                findings.AddRange(found);
                notes.Add($"Gitleaks: {found.Count} finding(s).");
            });
        }

        if (options.UseSemgrep)
        {
            await Guard("Semgrep", notes, async () =>
            {
                var status = await tools.EnsureAsync(KnownTools.Semgrep, progress, ct);
                if (!status.Available)
                {
                    notes.Add(status.Message);
                    return;
                }

                var exportDir = Path.Combine(ClonedRepo.TempRoot, "clone-export-" + Guid.NewGuid().ToString("N"));
                try
                {
                    progress.Report("Exporting files for Semgrep...");
                    var stats = await Task.Run(() => TreeExporter.Export(repoPath, exportDir, scope.Files, ct), ct);
                    progress.Report("Running Semgrep...");
                    var found = await SemgrepScanner.RunAsync(status.Path!, options.SemgrepConfig, exportDir, ct);
                    findings.AddRange(found);
                    notes.Add($"Semgrep: {found.Count} finding(s) in {stats.Exported} files (current tree only).");
                }
                finally
                {
                    new ClonedRepo(exportDir).Dispose();
                }
            });
        }

        return new ExternalScanOutcome(findings, notes);
    }

    private static async Task Guard(string name, List<string> notes, Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            notes.Add($"{name} failed: {ex.Message}");
        }
    }
}
