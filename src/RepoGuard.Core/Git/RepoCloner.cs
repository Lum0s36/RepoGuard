using LibGit2Sharp;
using RepoGuard.Core.GitHub;

namespace RepoGuard.Core.Git;

public static class RepoCloner
{
    public static async Task<ClonedRepo> CloneAsync(
        GitHubRepoRef repo, string? token, IProgress<string>? progress, CancellationToken ct)
    {
        var target = Path.Combine(ClonedRepo.TempRoot, "clone-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(ClonedRepo.TempRoot);

        var fetch = new FetchOptions
        {
            OnTransferProgress = p =>
            {
                progress?.Report($"Cloning: {p.ReceivedObjects}/{p.TotalObjects} objects, {p.ReceivedBytes / 1024 / 1024} MB");
                return !ct.IsCancellationRequested;
            }
        };

        if (!string.IsNullOrWhiteSpace(token))
        {
            fetch.CredentialsProvider = (_, _, _) =>
                new UsernamePasswordCredentials { Username = "x-access-token", Password = token };
        }

        var options = new CloneOptions(fetch) { IsBare = true };
        var url = $"https://github.com/{repo.Owner}/{repo.Name}.git";

        try
        {
            await Task.Run(() => Repository.Clone(url, target, options), ct);
            ct.ThrowIfCancellationRequested();
            return new ClonedRepo(target);
        }
        catch
        {
            ClonedRepo.ForceDelete(target);
            throw;
        }
    }
}
