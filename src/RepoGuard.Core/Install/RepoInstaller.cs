using LibGit2Sharp;
using Octokit;
using RepoGuard.Core.Git;
using Credentials = Octokit.Credentials;
using NotFoundException = Octokit.NotFoundException;
using Repository = LibGit2Sharp.Repository;
using RepoGuard.Core.GitHub;
using RepoGuard.Core.Models;

namespace RepoGuard.Core.Install;

public sealed record InstallRequest(
    GitHubRepoRef Repo,
    RepoMode Mode,
    string ScannedClonePath,
    string SourcesFolder,
    string? Token);

public sealed record InstallResult(string TargetPath, string? SolutionPath, string Summary);

public static class RepoInstaller
{
    public static async Task<InstallResult> InstallAsync(
        InstallRequest req, IProgress<string>? progress, CancellationToken ct)
    {
        if (!Directory.Exists(req.SourcesFolder))
        {
            throw new DirectoryNotFoundException("Sources folder does not exist. Set it in Settings.");
        }

        var sources = Path.GetFullPath(req.SourcesFolder);
        var target = Path.GetFullPath(Path.Combine(sources, req.Repo.Name));
        if (!string.Equals(Path.GetDirectoryName(target), sources.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Target folder would leave the sources folder.");
        }

        if (Directory.Exists(target) || File.Exists(target))
        {
            throw new IOException($"'{req.Repo.Name}' already exists in the sources folder.");
        }

        var originalUrl = $"https://github.com/{req.Repo.Owner}/{req.Repo.Name}.git";
        var originUrl = originalUrl;

        if (req.Mode == RepoMode.ForkAndClone)
        {
            if (string.IsNullOrWhiteSpace(req.Token))
            {
                throw new InvalidOperationException("Forking needs a GitHub token. Set it in Settings.");
            }

            originUrl = await ForkAsync(req, progress, ct);
        }

        progress?.Report("Creating working copy...");
        try
        {
            await Task.Run(() => Repository.Clone(req.ScannedClonePath, target, new CloneOptions(new FetchOptions())), ct);

            using (var repo = new Repository(target))
            {
                repo.Network.Remotes.Update("origin", r => r.Url = originUrl);
                if (req.Mode == RepoMode.ForkAndClone)
                {
                    repo.Network.Remotes.Add("upstream", originalUrl);
                }
            }
        }
        catch
        {
            ClonedRepo.ForceDelete(target);
            throw;
        }

        var solution = SolutionFinder.Find(target);
        var summary = req.Mode == RepoMode.ForkAndClone
            ? $"Forked and cloned to {target} (origin = your fork, upstream = original)."
            : $"Cloned to {target}.";
        return new InstallResult(target, solution, summary);
    }

    private static async Task<string> ForkAsync(InstallRequest req, IProgress<string>? progress, CancellationToken ct)
    {
        var client = new GitHubClient(new ProductHeaderValue("RepoGuard"))
        {
            Credentials = new Credentials(req.Token)
        };

        progress?.Report("Creating fork on GitHub...");
        var fork = await client.Repository.Forks.Create(req.Repo.Owner, req.Repo.Name, new NewRepositoryFork()).WaitAsync(ct);

        for (var attempt = 1; attempt <= 30; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await client.Repository.Branch.Get(fork.Owner.Login, fork.Name, fork.DefaultBranch).WaitAsync(ct);
                return fork.CloneUrl;
            }
            catch (NotFoundException)
            {
                progress?.Report($"Waiting for GitHub to finish the fork ({attempt}/30)...");
                await Task.Delay(2000, ct);
            }
        }

        throw new TimeoutException("GitHub did not finish creating the fork in time. Try again in a minute.");
    }
}
