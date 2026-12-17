using Lingua;

namespace RepoGuard.Core.Language;

public static class LanguageCodes
{
    private static readonly Dictionary<string, string> ScriptIso = new()
    {
        ["Chinese/Japanese (CJK)"] = "zh",
        ["Japanese"] = "ja",
        ["Korean"] = "ko",
        ["Cyrillic (e.g. Russian)"] = "ru",
        ["Arabic script"] = "ar",
        ["Hebrew"] = "he",
        ["Devanagari (e.g. Hindi)"] = "hi",
        ["Greek"] = "el",
        ["Thai"] = "th"
    };

    private static readonly Lazy<LanguageDetector> Detector = new(() =>
        LanguageDetectorBuilder.FromAllLanguages().WithMinimumRelativeDistance(0.1).Build());

    public static string? Detect(string text)
    {
        var script = Scripts.Dominant(text, 4);
        if (script is not null && ScriptIso.TryGetValue(script, out var iso))
        {
            return iso;
        }

        var language = Detector.Value.DetectLanguageOf(text);
        return language == Lingua.Language.Unknown ? null : language.IsoCode6391().ToString().ToLowerInvariant();
    }
}
