using Lingua;

namespace RepoGuard.Core.Language;

public interface ILanguageDetector
{
    string? DetectLatinLanguageOutsideAllowed(string text);
}

public sealed class LinguaLanguageDetector : ILanguageDetector
{
    private static readonly Lazy<LanguageDetector> Detector = new(() =>
        LanguageDetectorBuilder.FromAllLanguages().WithMinimumRelativeDistance(0.2).Build());

    public string? DetectLatinLanguageOutsideAllowed(string text)
    {
        var language = Detector.Value.DetectLanguageOf(text);
        if (language is Lingua.Language.English or Lingua.Language.German or Lingua.Language.Unknown)
        {
            return null;
        }

        return language.ToString();
    }
}
