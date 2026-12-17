using System.Text;
using System.Text.RegularExpressions;
using RepoGuard.Core.GitHub;
using RepoGuard.Core.Models;

namespace RepoGuard.Core.Language;

public sealed class ProseLanguageAnalyzer(ILanguageDetector detector)
{
    private const int MinScriptLetters = 8;
    private const int MinLatinLetters = 150;
    private const double MinLetterRatio = 0.7;
    private const int ChunkChars = 400;

    private static readonly HashSet<string> DocExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".md", ".txt", ".rst", ".adoc"
    };

    private static readonly HashSet<string> ConfigExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".json", ".yml", ".yaml", ".toml"
    };

    private static readonly string[] SkipDirs =
    [
        "locales", "i18n", "l10n", "lang", "translations", "po",
        "third-party", "third_party", "thirdparty", "3rdparty", "vendor", "vendors", "node_modules", "external", "extern", "deps"
    ];

    private static readonly Regex QuotedValue = new(@"""(?<t>[^""\\\r\n]{20,})""|:\s+(?<t>[^\s#'""][^#\r\n]{19,})$",
        RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly string[] SkipNames = ["LICENSE", "COPYING", "NOTICE", "AUTHORS", "CONTRIBUTORS"];

    private static readonly Regex Url = new(@"https?://\S+", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Regex InlineCode = new(@"`[^`]*`", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Regex CommentLine = new(@"^\s*(?://+|#+|--|;+|\*+|/\*+)\s?(?<t>.*)$", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    public IEnumerable<Finding> Analyze(SnapshotFile file)
    {
        if (ShouldSkip(file.Path))
        {
            yield break;
        }

        var extension = Path.GetExtension(file.Path);
        var isDoc = DocExtensions.Contains(extension);
        var isConfig = ConfigExtensions.Contains(extension);
        var prose = ExtractProse(file.Content, isDoc, isConfig).ToList();
        if (prose.Count == 0)
        {
            yield break;
        }

        var reportedScripts = new HashSet<string>();
        foreach (var (line, text) in prose)
        {
            var script = Scripts.Dominant(text, MinScriptLetters);
            if (script is not null && reportedScripts.Add(script))
            {
                yield return Make(file, line, script, text);
            }
        }

        if (!isDoc)
        {
            yield break;
        }

        foreach (var (line, text) in Chunk(prose.Where(p => Scripts.Dominant(p.Text, MinScriptLetters) is null)))
        {
            var letters = text.Count(char.IsLetter);
            var visible = text.Count(c => !char.IsWhiteSpace(c));
            if (letters < MinLatinLetters || visible == 0 || (double)letters / visible < MinLetterRatio)
            {
                continue;
            }

            var language = detector.DetectLatinLanguageOutsideAllowed(text);
            if (language is not null && reportedScripts.Add(language))
            {
                yield return Make(file, line, language, text);
            }
        }
    }

    private static Finding Make(SnapshotFile file, int line, string language, string text) => new(
        DetectionGroup.PromptInjection,
        Severity.Warning,
        "PI100",
        $"Text in a language other than English/German ({language}). Review the passage; it may hide instructions.",
        file.Path,
        line,
        text.Length > 200 ? text[..200] + "..." : text,
        file.Commit);

    private static bool ShouldSkip(string path)
    {
        var parts = path.Replace('\\', '/').Split('/');
        if (parts[..^1].Any(p => SkipDirs.Contains(p, StringComparer.OrdinalIgnoreCase)))
        {
            return true;
        }

        var name = Path.GetFileNameWithoutExtension(parts[^1]);
        return SkipNames.Contains(name, StringComparer.OrdinalIgnoreCase);
    }

    private static IEnumerable<(int Line, string Text)> ExtractProse(string content, bool isDoc, bool isConfig)
    {
        var inFence = false;
        var number = 0;

        foreach (var raw in content.Split('\n'))
        {
            number++;
            var line = raw.TrimEnd('\r');

            if (isDoc)
            {
                if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
                {
                    inFence = !inFence;
                    continue;
                }

                if (inFence)
                {
                    continue;
                }
            }
            else if (isConfig)
            {
                var values = QuotedValue.Matches(line).Select(m => m.Groups["t"].Value);
                line = string.Join(' ', values);
            }
            else
            {
                var m = CommentLine.Match(line);
                if (!m.Success)
                {
                    continue;
                }

                line = m.Groups["t"].Value;
            }

            line = InlineCode.Replace(Url.Replace(line, " "), " ").Trim();
            if (line.Length > 0)
            {
                yield return (number, line);
            }
        }
    }

    private static IEnumerable<(int Line, string Text)> Chunk(IEnumerable<(int Line, string Text)> lines)
    {
        var sb = new StringBuilder();
        var start = 0;

        foreach (var (line, text) in lines)
        {
            if (sb.Length == 0)
            {
                start = line;
            }

            sb.Append(text).Append(' ');
            if (sb.Length >= ChunkChars)
            {
                yield return (start, sb.ToString().Trim());
                sb.Clear();
            }
        }

        if (sb.Length > 0)
        {
            yield return (start, sb.ToString().Trim());
        }
    }
}

public static class Scripts
{
    public static string? Dominant(string text, int minLetters)
    {
        var counts = new Dictionary<string, int>();
        foreach (var rune in text.EnumerateRunes())
        {
            var name = ScriptOf(rune.Value);
            if (name is not null)
            {
                counts[name] = counts.GetValueOrDefault(name) + 1;
            }
        }

        if (counts.Count == 0)
        {
            return null;
        }

        var top = counts.MaxBy(kv => kv.Value);
        return top.Value >= minLetters ? top.Key : null;
    }

    private static string? ScriptOf(int c) => c switch
    {
        >= 0x4E00 and <= 0x9FFF or >= 0x3400 and <= 0x4DBF => "Chinese/Japanese (CJK)",
        >= 0x3040 and <= 0x30FF => "Japanese",
        >= 0xAC00 and <= 0xD7AF => "Korean",
        >= 0x0400 and <= 0x04FF => "Cyrillic (e.g. Russian)",
        >= 0x0600 and <= 0x06FF => "Arabic script",
        >= 0x0590 and <= 0x05FF => "Hebrew",
        >= 0x0E00 and <= 0x0E7F => "Thai",
        >= 0x0900 and <= 0x097F => "Devanagari (e.g. Hindi)",
        >= 0x0370 and <= 0x03FF => "Greek",
        _ => null
    };
}
