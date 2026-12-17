namespace RepoGuard.Core.Tools;

public sealed record PlannedInstall(string Name, string Purpose, string Command);

public sealed record InstallPlan(IReadOnlyList<PlannedInstall> Items);

public interface IInstallConsent
{
    Task<bool> RequestAsync(InstallPlan plan, CancellationToken ct);
}
