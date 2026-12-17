namespace RepoGuard.Core.Models;

public enum DetectionGroup
{
    CommandExecution,
    DownloadNetworkObfuscation,
    SecretAccess,
    PersistenceSystemChanges,
    PromptInjection,
    StaticAnalysis
}
