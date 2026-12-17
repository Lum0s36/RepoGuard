using RepoGuard.Core.GitHub;

namespace RepoGuard.Core.Tests;

public class GitHubTests
{
    [Theory]
    [InlineData("https://github.com/octocat/Hello-World", "octocat", "Hello-World")]
    [InlineData("https://github.com/octocat/Hello-World.git", "octocat", "Hello-World")]
    [InlineData("github.com/octocat/Hello-World/tree/main/src", "octocat", "Hello-World")]
    [InlineData("git@github.com:octocat/Hello-World.git", "octocat", "Hello-World")]
    [InlineData("  https://www.github.com/a/b/  ", "a", "b")]
    public void Parses_valid_urls(string input, string owner, string name)
    {
        Assert.True(GitHubRepoRef.TryParse(input, out var repo));
        Assert.Equal(new GitHubRepoRef(owner, name), repo);
    }

    [Theory]
    [InlineData("")]
    [InlineData("https://gitlab.com/a/b")]
    [InlineData("https://github.com/onlyowner")]
    [InlineData("https://evil.com/github.com/a/b")]
    [InlineData("https://github.com/../b")]
    [InlineData("ftp://github.com/a/b")]
    public void Rejects_invalid_urls(string input)
    {
        Assert.False(GitHubRepoRef.TryParse(input, out _));
    }

    [Theory]
    [InlineData(".github/workflows/ci.yml", 100, true)]
    [InlineData("src/App.csproj", 100, true)]
    [InlineData("Makefile", 100, true)]
    [InlineData("assets/logo.png", 100, false)]
    [InlineData("scripts/run.ps1", RelevantFileFilter.MaxFileBytes + 1, false)]
    public void Filters_relevant_files(string path, long size, bool expected)
    {
        Assert.Equal(expected, RelevantFileFilter.IsRelevant(path, size));
    }
}
