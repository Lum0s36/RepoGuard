namespace RepoGuard.Core.Settings;

public sealed class AppSettings
{
    public string SourcesFolder { get; set; } = "";
    public string VisualStudioPath { get; set; } = "";
    public string ProtectedGitHubToken { get; set; } = "";
    public bool VerboseLogging { get; set; } = true;
    public bool ShowDevConsole { get; set; } = true;
    public string SemgrepConfig { get; set; } = "p/security-audit";
}
