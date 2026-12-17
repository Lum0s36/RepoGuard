using RepoGuard.Core.Models;
using RepoGuard.Core.Scanning;

namespace RepoGuard.Core.Tests;

public class ReportTests
{
    private static ScanResult Sample() => new([
        new Finding(DetectionGroup.PersistenceSystemChanges, Severity.Blocking, "PS001", "Creates a scheduled task.", "a.ps1", 3, "schtasks /create", "abc12345"),
        new Finding(DetectionGroup.CommandExecution, Severity.Warning, "CE001", "Starts a process.", "b.cs", 9, "Process.Start(x)")
    ], 12);

    [Fact]
    public void Markdown_contains_verdict_groups_and_untrusted_notice()
    {
        var md = ReportWriter.ToMarkdown("octo/demo", Sample(), "Stage 2, all files");

        Assert.Contains("# RepoGuard report: octo/demo", md);
        Assert.Contains("Verdict: BLOCKED", md);
        Assert.Contains("## PersistenceSystemChanges", md);
        Assert.Contains("`a.ps1:3 (commit abc12345)`", md);
        Assert.Contains("untrusted repository text", md);
    }

    [Fact]
    public void Snippet_cannot_break_out_of_its_code_fence()
    {
        var f = new Finding(DetectionGroup.PromptInjection, Severity.High, "PI001", "m", "r.md", 1, "x ```` # injected heading");

        var md = ReportWriter.ToMarkdown("o/r", new ScanResult([f], 1), "s");

        Assert.Equal(2, md.Split('\n').Count(l => l.Trim() == "````"));
    }

    [Fact]
    public void Summary_counts_by_severity_most_severe_first()
    {
        Assert.Equal("Blocking 1  |  Warning 1", ReportWriter.Summary(Sample().Findings));
        Assert.Equal("No findings", ReportWriter.Summary([]));
    }
}
