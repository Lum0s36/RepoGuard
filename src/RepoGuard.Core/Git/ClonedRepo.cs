namespace RepoGuard.Core.Git;

public sealed class ClonedRepo(string path, bool ownsDirectory = true) : IDisposable
{
    public static string TempRoot { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "RepoGuard");

    public string Path { get; } = path;

    public void Dispose()
    {
        if (ownsDirectory)
        {
            ForceDelete(Path);
        }
    }

    public static void CleanupStale()
    {
        if (!Directory.Exists(TempRoot))
        {
            return;
        }

        foreach (var dir in Directory.EnumerateDirectories(TempRoot, "clone-*"))
        {
            ForceDelete(dir);
        }

        foreach (var file in Directory.EnumerateFiles(TempRoot, "report-*.json"))
        {
            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
            }
        }
    }

    internal static void ForceDelete(string dir)
    {
        if (!Directory.Exists(dir))
        {
            return;
        }

        try
        {
            foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(dir, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
