using System.Text.RegularExpressions;
using RepoGuard.Core.Models;

namespace RepoGuard.Core.Scanning;

public static class DefaultRules
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    private static Regex R(string pattern) =>
        new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Timeout);

    private static bool IsProjectFile(string path) =>
        path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".vbproj", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".fsproj", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".vcxproj", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".props", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".targets", StringComparison.OrdinalIgnoreCase);

    private static bool IsPackageJson(string path) =>
        path.Equals("package.json", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith("/package.json", StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<Rule> Create() => [.. CreateCore(), .. PromptInjectionRules.Create()];

    private static IReadOnlyList<Rule> CreateCore() =>
    [
        new("CE001", DetectionGroup.CommandExecution, Severity.Warning,
            "Starts a process.",
            R(@"\b(Process\.Start|ProcessStartInfo|child_process|subprocess\.(run|Popen|call)|os\.system|Runtime\.getRuntime\(\)\.exec)\b")),
        new("CE002", DetectionGroup.CommandExecution, Severity.High,
            "Dynamic command evaluation (Invoke-Expression / iex).",
            R(@"\b(Invoke-Expression|iex)\b\s*[\(\$""'@]")),
        new("CE003", DetectionGroup.CommandExecution, Severity.High,
            "PowerShell with encoded command, hidden window or execution-policy bypass.",
            R(@"powershell(\.exe)?[^\r\n]*?\s-(enc|encodedcommand|ep\s+bypass|executionpolicy\s+bypass|w(indowstyle)?\s+hidden)\b")),
        new("CE004", DetectionGroup.CommandExecution, Severity.Warning,
            "Shell invocation (cmd /c, bash -c, sh -c).",
            R(@"\b(cmd(\.exe)?\s+/[ck]|(ba)?sh\s+-c)\b")),
        new("CE005", DetectionGroup.CommandExecution, Severity.High,
            "Build event or Exec task in a project file runs commands on build.",
            R(@"<(PreBuildEvent|PostBuildEvent|PreLinkEvent|PostLinkEvent)\b|<Exec\s[^>]*Command\s*=|<Target\b[^>]*\bBeforeTargets\s*=""(Restore|CollectPackageReferences|_GenerateRestoreGraph)"),
            FileScope.Any, IsProjectFile),
        new("CE006", DetectionGroup.CommandExecution, Severity.High,
            "npm lifecycle script runs automatically on install.",
            R(@"""(preinstall|install|postinstall|prepare|prepublish)""\s*:\s*"""),
            FileScope.Any, IsPackageJson),
        new("CE007", DetectionGroup.CommandExecution, Severity.Warning,
            "Makefile / CI step with shell command substitution of downloaded content.",
            R(@"\beval\s+""?\$\(")),

        new("DL001", DetectionGroup.DownloadNetworkObfuscation, Severity.High,
            "Downloads from a remote host.",
            R(@"\b(curl|wget|Invoke-WebRequest|iwr|Invoke-RestMethod|irm|DownloadFile|DownloadString|DownloadData|bitsadmin|certutil)\b[^\r\n]{0,300}?https?://(?<host>[^/\s'""`)<>]+)"),
            Refine: m => KnownHosts.Classify(m.Groups["host"].Value)),
        new("DL002", DetectionGroup.DownloadNetworkObfuscation, Severity.High,
            "Download piped directly into an interpreter.",
            R(@"\b(curl|wget|iwr|irm|Invoke-WebRequest|Invoke-RestMethod)\b[^\r\n]*\|\s*(sudo\s+)?(ba)?sh\b|\b(curl|wget|iwr|irm|Invoke-WebRequest|Invoke-RestMethod)\b[^\r\n]*\|\s*(iex|Invoke-Expression|powershell|python\d?|node)\b")),
        new("DL003", DetectionGroup.DownloadNetworkObfuscation, Severity.Warning,
            "Very long Base64 blob.",
            R(@"[A-Za-z0-9+/]{300,}={0,2}")),
        new("DL004", DetectionGroup.DownloadNetworkObfuscation, Severity.Warning,
            "Decodes Base64 data at runtime.",
            R(@"\b(FromBase64String|atob\(|b64decode|base64\s+(-d|--decode))")),
        new("DL005", DetectionGroup.DownloadNetworkObfuscation, Severity.High,
            "Loads code from memory (Assembly.Load of bytes, reflective loading).",
            R(@"\b(Assembly\.Load\s*\(\s*(Convert|\w*bytes|\w*data)|\[Reflection\.Assembly\]::Load|CreateRemoteThread|WriteProcessMemory|VirtualAlloc(Ex)?\b[^\r\n]{0,120}PAGE_EXECUTE_READWRITE)")),

        new("SA001", DetectionGroup.SecretAccess, Severity.Blocking,
            "Accesses browser password / cookie stores.",
            R(@"\bLogin Data\b|logins\.json|key4\.db|cookies\.sqlite|User Data[\\/]+(Default|Local State)|BraveSoftware|Chrome[\\/]+User Data|Mozilla[\\/]+Firefox[\\/]+Profiles")),
        new("SA002", DetectionGroup.SecretAccess, Severity.Blocking,
            "Accesses SSH keys.",
            R(@"\.ssh[\\/]+(id_[a-z0-9]+|authorized_keys|known_hosts)|\bid_(rsa|ed25519|ecdsa)\b")),
        new("SA003", DetectionGroup.SecretAccess, Severity.Blocking,
            "Accesses crypto wallets.",
            R(@"wallet\.dat|[\\/]Exodus[\\/]|[\\/]Electrum[\\/]|nkbihfbeogaeaoehlefnkodbefgpgknn|Atomic[\\/]+Local Storage")),
        new("SA004", DetectionGroup.SecretAccess, Severity.Blocking,
            "Accesses chat-client tokens or Windows credential stores.",
            R(@"discord[\\/]+Local Storage|CredEnumerate|vaultcmd|\blsass\b|mimikatz|Credential Manager")),
        new("SA005", DetectionGroup.SecretAccess, Severity.Warning,
            "Reads all environment variables.",
            R(@"\b(GetEnvironmentVariables\s*\(\s*\)|os\.environ\b(?!\s*[\[.])|printenv)\b")),

        new("PS001", DetectionGroup.PersistenceSystemChanges, Severity.Blocking,
            "Creates a scheduled task.",
            R(@"\bschtasks(\.exe)?\s+/create|\b(Register|New)-ScheduledTask\b")),
        new("PS002", DetectionGroup.PersistenceSystemChanges, Severity.Blocking,
            "Writes autostart or logon-persistence registry keys.",
            R(@"CurrentVersion[\\/]+Run(Once)?\b|Image File Execution Options|CurrentVersion[\\/]+Winlogon|AppInit_DLLs|CurrentVersion[\\/]+Windows[\\/]+Load\b")),
        new("PS006", DetectionGroup.PersistenceSystemChanges, Severity.High,
            "Writes registry values (system change).",
            R(@"\breg(\.exe)?\s+add\b|\b(Set|New)-ItemProperty\b[^\r\n]*\b(HKLM|HKCU|HKEY_)|Registry\.(CurrentUser|LocalMachine)\.(CreateSubKey|OpenSubKey\([^)]*true)|\bRegSetValueEx|\bRegCreateKeyEx")),
        new("PS003", DetectionGroup.PersistenceSystemChanges, Severity.Blocking,
            "Changes Windows Defender settings or exclusions.",
            R(@"\b(Add|Set)-MpPreference\b|DisableRealtimeMonitoring|ExclusionPath|\bsc(\.exe)?\s+(stop|config)\s+WinDefend")),
        new("PS004", DetectionGroup.PersistenceSystemChanges, Severity.Blocking,
            "Places files in the Startup folder.",
            R(@"Start Menu[\\/]+Programs[\\/]+Startup|shell:startup")),
        new("PS005", DetectionGroup.PersistenceSystemChanges, Severity.Blocking,
            "Installs a Windows service.",
            R(@"\bsc(\.exe)?\s+create\b|\bNew-Service\b"))
    ];
}
