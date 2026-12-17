namespace RepoGuard.Core.GitHub;

public static class RelevantFileFilter
{
    public const long MaxFileBytes = 512 * 1024;

    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".ps1", ".psm1", ".psd1", ".bat", ".cmd", ".sh", ".bash", ".py", ".js", ".mjs", ".cjs", ".ts",
        ".vbs", ".wsf", ".rb", ".pl", ".cs", ".csproj", ".vbproj", ".fsproj", ".vcxproj", ".props",
        ".targets", ".sln", ".gradle", ".kts", ".json", ".yml", ".yaml", ".toml", ".cfg", ".ini",
        ".config", ".xml", ".md", ".txt", ".mk"
    };

    private static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        "Makefile", "Dockerfile", "package.json", "setup.py", "pyproject.toml", "build.gradle",
        "CMakeLists.txt", "README", "CLAUDE.md", "AGENTS.md", ".gitmodules", ".npmrc"
    };

    public static bool IsRelevant(string path, long size)
    {
        if (size > MaxFileBytes)
        {
            return false;
        }

        var normalized = path.Replace('\\', '/');
        if (normalized.StartsWith(".github/", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var name = normalized[(normalized.LastIndexOf('/') + 1)..];
        return Names.Contains(name) || Extensions.Contains(Path.GetExtension(name));
    }
}
