namespace RepoGuard.Core.GitHub;

public sealed record GitHubRepoRef(string Owner, string Name)
{
    public string FullName => $"{Owner}/{Name}";

    public static bool TryParse(string? input, out GitHubRepoRef? repo)
    {
        repo = null;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var text = input.Trim();
        string path;

        if (text.StartsWith("git@github.com:", StringComparison.OrdinalIgnoreCase))
        {
            path = text["git@github.com:".Length..];
        }
        else
        {
            if (!text.Contains("://", StringComparison.Ordinal))
            {
                text = "https://" + text;
            }

            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) ||
                uri.Scheme is not ("http" or "https") ||
                !(uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
                  uri.Host.Equals("www.github.com", StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            path = uri.AbsolutePath;
        }

        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return false;
        }

        var owner = parts[0];
        var name = parts[1];
        if (name.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        if (!IsValidSegment(owner) || !IsValidSegment(name))
        {
            return false;
        }

        repo = new GitHubRepoRef(owner, name);
        return true;
    }

    private static bool IsValidSegment(string s) =>
        s.Length > 0 && s != "." && s != ".." &&
        s.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');
}
