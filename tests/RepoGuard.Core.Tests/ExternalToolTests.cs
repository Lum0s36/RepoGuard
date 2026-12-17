using RepoGuard.Core.Git;
using RepoGuard.Core.Models;
using RepoGuard.Core.Scanners;
using RepoGuard.Core.Scanning;
using RepoGuard.Core.Tools;

namespace RepoGuard.Core.Tests;

public class ExternalToolTests
{
    private sealed class FakeConsent(bool answer) : IInstallConsent
    {
        public int Calls { get; private set; }
        public InstallPlan? LastPlan { get; private set; }

        public Task<bool> RequestAsync(InstallPlan plan, CancellationToken ct)
        {
            Calls++;
            LastPlan = plan;
            return Task.FromResult(answer);
        }
    }

    private static readonly ToolDef Missing = new(
        "fake", "Fake", "test", ["definitely-not-installed-xyz.exe"], ["--version"], () => [], []);

    [Fact]
    public async Task Missing_tool_asks_once_and_declining_skips_install()
    {
        var consent = new FakeConsent(false);
        var manager = new ToolManager(consent);

        var first = await manager.EnsureAsync(Missing, null, CancellationToken.None);
        var second = await manager.EnsureAsync(Missing, null, CancellationToken.None);

        Assert.False(first.Available);
        Assert.False(second.Available);
        Assert.Equal(1, consent.Calls);
        Assert.Equal("Fake", Assert.Single(consent.LastPlan!.Items).Name);
    }

    [Fact]
    public async Task Missing_prerequisite_is_part_of_the_plan()
    {
        var pre = new ToolDef("pre", "Pre", "p", ["no-pre-xyz.exe"], ["--version"], () => [], []);
        var tool = Missing with { Id = "fake2", Prerequisites = [pre] };
        var consent = new FakeConsent(false);

        await new ToolManager(consent).EnsureAsync(tool, null, CancellationToken.None);

        Assert.Equal(["Pre", "Fake"], consent.LastPlan!.Items.Select(i => i.Name));
    }

    [Fact]
    public void Install_commands_are_fixed_and_shown_in_preview()
    {
        Assert.Contains("winget install --id Gitleaks.Gitleaks", ToolInstaller.Preview(KnownTools.Gitleaks));
        Assert.Contains("pip install --user --upgrade semgrep", ToolInstaller.Preview(KnownTools.Semgrep));
    }

    [Theory]
    [InlineData("src/App.cs", true)]
    [InlineData("a/b/c.txt", true)]
    [InlineData("../evil.txt", false)]
    [InlineData("a/../../evil.txt", false)]
    [InlineData(".git/config", false)]
    [InlineData("sub/.GIT/hooks/pre-commit", false)]
    [InlineData("CON", false)]
    [InlineData("aux.txt", false)]
    [InlineData("file.txt::$DATA", false)]
    [InlineData("trailing.", false)]
    [InlineData("C:/windows/x", false)]
    public void Export_paths_are_sanitized(string path, bool safe)
    {
        Assert.Equal(safe, TreeExporter.TryMakeSafe(path, out _));
    }

    [Fact]
    public void Parses_gitleaks_report()
    {
        const string json = """
            [{"RuleID":"github-pat","Description":"GitHub PAT","StartLine":12,"File":"src/a.cs",
              "Match":"token = REDACTED","Commit":"0123456789abcdef"}]
            """;

        var f = Assert.Single(GitleaksScanner.ParseReport(json));

        Assert.Equal("GL:github-pat", f.RuleId);
        Assert.Equal(12, f.Line);
        Assert.Equal("01234567", f.Commit);
        Assert.Equal(DetectionGroup.SecretAccess, f.Group);
        Assert.Empty(GitleaksScanner.ParseReport(""));
    }

    [Fact]
    public void Parses_semgrep_report_and_maps_severity()
    {
        const string json = """
            {"results":[
              {"check_id":"rules.security.exec-injection","path":"src\\a.py","start":{"line":4},
               "extra":{"severity":"ERROR","message":"bad exec","lines":"  os.system(x)"}},
              {"check_id":"x.y.minor","path":"b.js","start":{"line":1},"extra":{"severity":"INFO","message":"m","lines":"l"}}
            ]}
            """;

        var list = SemgrepScanner.ParseReport(json);

        Assert.Equal(2, list.Count);
        Assert.Equal(Severity.High, list[0].Severity);
        Assert.Equal("src/a.py", list[0].FilePath);
        Assert.Equal("SG:exec-injection", list[0].RuleId);
        Assert.Equal(Severity.Low, list[1].Severity);
    }

    [Fact]
    public void Combining_results_keeps_order_and_block_state()
    {
        var baseResult = new ScanResult([new Finding(DetectionGroup.CommandExecution, Severity.Warning, "X", "m", "a")], 1);

        var combined = baseResult.With([new Finding(DetectionGroup.SecretAccess, Severity.Blocking, "Y", "m", "b")]);

        Assert.True(combined.IsBlocked);
        Assert.Equal("Y", combined.Findings[0].RuleId);
    }
}
