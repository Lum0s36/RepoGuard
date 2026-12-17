namespace RepoGuard.Core.Settings;

public static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RepoGuard");

    public static string Logs { get; } = Path.Combine(Root, "logs");
}
