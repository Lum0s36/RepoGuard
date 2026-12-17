namespace RepoGuard.Core.Tools;

public static class ToolEnvironment
{
    public static string RefreshedPath()
    {
        var sources = new[]
        {
            Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine),
            Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User),
            Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Process)
        };

        return string.Join(';', sources
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .SelectMany(s => s!.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Select(Environment.ExpandEnvironmentVariables)
            .Distinct(StringComparer.OrdinalIgnoreCase));
    }

    public static IEnumerable<string> Glob(string parent, string pattern)
    {
        if (!Directory.Exists(parent))
        {
            return [];
        }

        try
        {
            return Directory.EnumerateDirectories(parent, pattern).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public static string? FindExecutable(IEnumerable<string> names, IEnumerable<string> extraDirs, bool rejectWindowsApps = false)
    {
        var dirs = RefreshedPath().Split(';', StringSplitOptions.RemoveEmptyEntries).Concat(extraDirs).ToList();

        foreach (var name in names)
        {
            foreach (var dir in dirs)
            {
                if (rejectWindowsApps && dir.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                try
                {
                    var candidate = Path.Combine(dir, name);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
                catch (ArgumentException)
                {
                }
            }
        }

        return null;
    }
}
