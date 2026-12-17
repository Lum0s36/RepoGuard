namespace RepoGuard.Core.Install;

public static class SolutionFinder
{
    private static readonly string[] Extensions = [".sln", ".slnx"];

    public static string? Find(string root, int maxDepth = 2)
    {
        var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".git", "node_modules", "bin", "obj" };

        for (var depth = 0; depth <= maxDepth; depth++)
        {
            var hit = Level(root, depth, skip)
                .Where(f => Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            if (hit is not null)
            {
                return hit;
            }
        }

        return null;
    }

    private static IEnumerable<string> Level(string dir, int depth, HashSet<string> skip)
    {
        if (depth == 0)
        {
            return Safe(() => Directory.EnumerateFiles(dir));
        }

        return Safe(() => Directory.EnumerateDirectories(dir))
            .Where(d => !skip.Contains(Path.GetFileName(d)))
            .SelectMany(d => Level(d, depth - 1, skip));
    }

    private static IEnumerable<string> Safe(Func<IEnumerable<string>> source)
    {
        try
        {
            return source().ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
