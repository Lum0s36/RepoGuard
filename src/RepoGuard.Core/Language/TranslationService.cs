using RepoGuard.Core.Tools;

namespace RepoGuard.Core.Language;

public sealed class TranslationService(ToolManager tools, IInstallConsent consent)
{
    private const int MaxChars = 1500;

    private static readonly Dictionary<string, string> Env = new()
    {
        ["PYTHONUTF8"] = "1",
        ["PYTHONIOENCODING"] = "utf-8"
    };

    public async Task<string> TranslateAsync(string text, IProgress<string>? progress, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new InvalidOperationException("Nothing to translate.");
        }

        var iso = LanguageCodes.Detect(text)
            ?? throw new InvalidOperationException("The language of this passage could not be determined.");
        if (iso is "en")
        {
            return text;
        }

        var argos = await tools.EnsureAsync(KnownTools.Argos, progress, ct);
        if (!argos.Available)
        {
            throw new InvalidOperationException(argos.Message);
        }

        await EnsurePackAsync(iso, progress, ct);

        progress?.Report($"Translating ({iso} -> en)...");
        var input = text.Length > MaxChars ? text[..MaxChars] : text;
        var result = await ProcessRunner.RunAsync(argos.Path!,
            ["--from-lang", iso, "--to-lang", "en", input], TimeSpan.FromMinutes(5), ct, env: Env);

        if (result.TimedOut || result.ExitCode != 0 || string.IsNullOrWhiteSpace(result.StdOut))
        {
            throw new InvalidOperationException("Translation failed: " + FirstLine(result));
        }

        return result.StdOut.Trim();
    }

    public static bool HasPack(string argospmListOutput, string iso) =>
        argospmListOutput.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Any(l => l.Contains($"translate-{iso}_en", StringComparison.OrdinalIgnoreCase));

    private async Task EnsurePackAsync(string iso, IProgress<string>? progress, CancellationToken ct)
    {
        var argospm = ToolEnvironment.FindExecutable(["argospm.exe"], KnownTools.PythonScriptDirs())
            ?? throw new InvalidOperationException("argospm was not found next to Argos Translate.");

        var list = await ProcessRunner.RunAsync(argospm, ["list"], TimeSpan.FromMinutes(1), ct, env: Env);
        if (list.ExitCode == 0 && HasPack(list.StdOut, iso))
        {
            return;
        }

        var plan = new InstallPlan([new PlannedInstall(
            $"Translation model {iso} -> en",
            "Language model for offline translation (download, roughly 100 MB).",
            $"argospm update && argospm install translate-{iso}_en")]);

        if (!await consent.RequestAsync(plan, ct))
        {
            throw new InvalidOperationException("Translation skipped: model installation declined.");
        }

        progress?.Report("Updating model index...");
        var update = await ProcessRunner.RunAsync(argospm, ["update"], TimeSpan.FromMinutes(5), ct, env: Env);
        if (update.ExitCode != 0)
        {
            throw new InvalidOperationException("Model index update failed: " + FirstLine(update));
        }

        progress?.Report($"Installing model {iso} -> en...");
        var install = await ProcessRunner.RunAsync(argospm, ["install", $"translate-{iso}_en"],
            TimeSpan.FromMinutes(20), ct, env: Env,
            onLine: l => { if (l.Any(char.IsLetterOrDigit)) { progress?.Report("Model: " + l.Trim()); } });
        if (install.ExitCode != 0)
        {
            throw new InvalidOperationException($"Model translate-{iso}_en could not be installed: " + FirstLine(install));
        }
    }

    private static string FirstLine(ProcessResult r) =>
        (r.StdErr.Length > 0 ? r.StdErr : r.StdOut).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault() ?? (r.TimedOut ? "timed out" : $"exit code {r.ExitCode}");
}
