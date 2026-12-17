using LibGit2Sharp;
using RepoGuard.Core.Git;
using RepoGuard.Core.Scanning;

namespace RepoGuard.Core.Tests;

public class Stage2Tests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "repoguard-s2-" + Guid.NewGuid().ToString("N"));

    public Stage2Tests()
    {
        Repository.Init(_dir);
        using var repo = new Repository(_dir);
        var sig = new Signature("t", "t@example.com", DateTimeOffset.Now);

        File.WriteAllText(Path.Combine(_dir, "run.ps1"), "schtasks /create /tn x /tr evil.exe");
        Commands.Stage(repo, "*");
        repo.Commit("add bad", sig, sig);

        File.Delete(Path.Combine(_dir, "run.ps1"));
        File.WriteAllText(Path.Combine(_dir, "clean.cs"), "class A {}");
        Commands.Stage(repo, "*");
        repo.Commit("remove bad", sig, sig);
    }

    public void Dispose() => new ClonedRepo(_dir).Dispose();

    private ScanResult Run(ScanScope scope, out CollectStats stats)
    {
        var collector = new HistoryCollector(_dir);
        var result = new ScanEngine().Scan(collector.Enumerate(scope));
        stats = collector.Stats;
        return result;
    }

    [Fact]
    public void Full_history_finds_removed_malicious_file()
    {
        var result = Run(ScanScope.Everything, out var stats);

        var f = Assert.Single(result.Findings, x => x.RuleId == "PS001");
        Assert.NotNull(f.Commit);
        Assert.True(result.IsBlocked);
        Assert.Equal(2, stats.CommitsScanned);
    }

    [Fact]
    public void Working_tree_only_does_not_see_history()
    {
        var result = Run(new ScanScope(FileSelection.All, 0), out _);

        Assert.Empty(result.Findings);
    }

    [Fact]
    public void Last_commit_only_skips_older_commit()
    {
        var result = Run(new ScanScope(FileSelection.All, 1), out var stats);

        Assert.Empty(result.Findings);
        Assert.Equal(1, stats.CommitsScanned);
    }

    [Fact]
    public void Count_commits_matches()
    {
        Assert.Equal(2, HistoryCollector.CountCommits(_dir));
    }

    [Theory]
    [InlineData(4, new[] { "All history", "Last 2 commits", "Last commit only", "Working tree only (no history)" })]
    [InlineData(1, new[] { "All history", "Working tree only (no history)" })]
    [InlineData(250, new[] { "All history", "Last 125 commits", "Last 100 commits", "Last 10 commits", "Last commit only", "Working tree only (no history)" })]
    public void Commit_steps_adapt_to_repo_size(int count, string[] expected)
    {
        Assert.Equal(expected, ScopeOptions.CommitSteps(count).Select(s => s.Label));
    }
}
