namespace RepoGuard.Core.Tools;

public sealed record ToolDef(
    string Id,
    string DisplayName,
    string Purpose,
    IReadOnlyList<string> ExeNames,
    IReadOnlyList<string> VersionArgs,
    Func<IEnumerable<string>> ExtraDirs,
    IReadOnlyList<ToolDef> Prerequisites,
    bool RejectWindowsAppsStub = false);

public sealed record ToolStatus(ToolDef Tool, bool Available, string? Path, string Message);

public static class KnownTools
{
    private static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static string Roaming => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    private static string ProgramFiles => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

    public static ToolDef Git { get; } = new(
        "git", "Git", "Required by Gitleaks to read the commit history.",
        ["git.exe"], ["--version"],
        () => [System.IO.Path.Combine(ProgramFiles, "Git", "cmd"), System.IO.Path.Combine(Local, "Programs", "Git", "cmd")],
        []);

    public static ToolDef Python { get; } = new(
        "python", "Python 3", "Required to install and run Semgrep.",
        ["py.exe", "python.exe"], ["--version"],
        () => ToolEnvironment.Glob(System.IO.Path.Combine(Local, "Programs", "Python"), "Python3*")
            .Concat(ToolEnvironment.Glob(ProgramFiles, "Python3*")),
        [],
        RejectWindowsAppsStub: true);

    public static ToolDef Gitleaks { get; } = new(
        "gitleaks", "Gitleaks", "Finds hardcoded secrets and tokens in the whole commit history.",
        ["gitleaks.exe"], ["version"],
        () => new[] { System.IO.Path.Combine(Local, "Microsoft", "WinGet", "Links") }
            .Concat(ToolEnvironment.Glob(System.IO.Path.Combine(Local, "Microsoft", "WinGet", "Packages"), "Gitleaks.Gitleaks*")),
        [Git]);

    public static IEnumerable<string> PythonScriptDirs() =>
        ToolEnvironment.Glob(System.IO.Path.Combine(Roaming, "Python"), "Python3*")
            .Select(d => System.IO.Path.Combine(d, "Scripts"))
            .Concat(ToolEnvironment.Glob(System.IO.Path.Combine(Local, "Programs", "Python"), "Python3*")
                .Select(d => System.IO.Path.Combine(d, "Scripts")));

    public static ToolDef Semgrep { get; } = new(
        "semgrep", "Semgrep", "Static analysis with community security rules.",
        ["semgrep.exe"], ["--version"], PythonScriptDirs, [Python]);

    public static ToolDef Argos { get; } = new(
        "argos", "Argos Translate", "Offline machine translation of foreign-language passages into English.",
        ["argos-translate.exe"], ["--help"], PythonScriptDirs, [Python]);
}
