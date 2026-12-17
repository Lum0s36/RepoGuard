using LibGit2Sharp;
using RepoGuard.Core.Git;
using RepoGuard.Core.GitHub;
using RepoGuard.Core.Install;
using RepoGuard.Core.Models;

namespace RepoGuard.Core.Tests;

public class InstallTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "repoguard-inst-" + Guid.NewGuid().ToString("N"));
    private readonly string _scanned;
    private readonly string _sources;

    public InstallTests()
    {
        _scanned = Path.Combine(_root, "scanned");
        _sources = Path.Combine(_root, "sources");
        Directory.CreateDirectory(_sources);

        Repository.Init(_scanned);
        using var repo = new Repository(_scanned);
        File.WriteAllText(Path.Combine(_scanned, "App.sln"), "sln");
        File.WriteAllText(Path.Combine(_scanned, "readme.txt"), "hi");
        Commands.Stage(repo, "*");
        var sig = new Signature("t", "t@example.com", DateTimeOffset.Now);
        repo.Commit("init", sig, sig);
    }

    public void Dispose() => new ClonedRepo(_root).Dispose();

    private InstallRequest Request(RepoMode mode = RepoMode.Clone, string? token = null) =>
        new(new GitHubRepoRef("octo", "demo"), mode, _scanned, _sources, token);

    [Fact]
    public async Task Clone_mode_checks_out_files_and_points_origin_to_github()
    {
        var result = await RepoInstaller.InstallAsync(Request(), null, CancellationToken.None);

        Assert.Equal(Path.Combine(_sources, "demo"), result.TargetPath);
        Assert.True(File.Exists(Path.Combine(result.TargetPath, "readme.txt")));
        Assert.EndsWith("App.sln", result.SolutionPath);

        using var repo = new Repository(result.TargetPath);
        Assert.Equal("https://github.com/octo/demo.git", repo.Network.Remotes["origin"].Url);
        Assert.Null(repo.Network.Remotes["upstream"]);
        Assert.All(Directory.GetFiles(Path.Combine(result.TargetPath, ".git", "hooks")), f => Assert.EndsWith(".sample", f));
    }

    [Fact]
    public async Task Existing_target_is_refused_and_left_untouched()
    {
        var target = Path.Combine(_sources, "demo");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "mine.txt"), "keep");

        await Assert.ThrowsAsync<IOException>(() => RepoInstaller.InstallAsync(Request(), null, CancellationToken.None));

        Assert.True(File.Exists(Path.Combine(target, "mine.txt")));
    }

    [Fact]
    public async Task Fork_mode_without_token_fails_before_touching_disk()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => RepoInstaller.InstallAsync(Request(RepoMode.ForkAndClone), null, CancellationToken.None));

        Assert.False(Directory.Exists(Path.Combine(_sources, "demo")));
    }

    [Fact]
    public async Task Missing_sources_folder_is_reported()
    {
        var req = Request() with { SourcesFolder = Path.Combine(_root, "nope") };

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => RepoInstaller.InstallAsync(req, null, CancellationToken.None));
    }

    [Fact]
    public void Solution_finder_prefers_shallowest_and_skips_build_dirs()
    {
        var dir = Path.Combine(_root, "sf");
        Directory.CreateDirectory(Path.Combine(dir, "bin"));
        Directory.CreateDirectory(Path.Combine(dir, "src", "inner"));
        File.WriteAllText(Path.Combine(dir, "bin", "x.sln"), "");
        File.WriteAllText(Path.Combine(dir, "src", "inner", "deep.sln"), "");
        File.WriteAllText(Path.Combine(dir, "src", "mid.slnx"), "");

        Assert.EndsWith("mid.slnx", SolutionFinder.Find(dir));
        Assert.Null(SolutionFinder.Find(Path.Combine(_root, "sources")));
    }
}
