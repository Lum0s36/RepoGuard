using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using RepoGuard.Core.GitHub;
using RepoGuard.Core.Language;
using RepoGuard.Core.Models;

namespace RepoGuard.Core.Scanning;

public sealed class ScanEngine(IReadOnlyList<Rule>? rules = null, ProseLanguageAnalyzer? language = null)
{
    private const int MaxSnippet = 200;

    private static readonly HashSet<string> DocExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".md", ".txt", ".rst", ".adoc"
    };

    private readonly IReadOnlyList<Rule> _rules = rules ?? DefaultRules.Create();

    public ScanResult Scan(IEnumerable<SnapshotFile> files, CancellationToken ct = default)
    {
        var findings = new List<Finding>();
        var count = 0;

        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            count++;
            ScanFile(file, findings);
        }

        var ordered = Collapse(findings)
            .OrderByDescending(f => f.Severity)
            .ThenBy(f => f.FilePath, StringComparer.OrdinalIgnoreCase)
            .ThenBy(f => f.Line)
            .ToList();
        return new ScanResult(ordered, count);
    }

    internal static List<Finding> Collapse(List<Finding> findings)
    {
        static (string, string, string?) Key(Finding f) => (f.RuleId, f.FilePath, f.Snippet);

        var result = new List<Finding>();
        var history = findings.Where(f => f.Commit is not null).GroupBy(Key).ToDictionary(g => g.Key, g => g.ToList());
        var annotated = new HashSet<(string, string, string?)>();

        foreach (var f in findings.Where(f => f.Commit is null))
        {
            if (history.TryGetValue(Key(f), out var old) && annotated.Add(Key(f)))
            {
                result.Add(f with { Message = $"{f.Message} (also in {old.Count} older commit(s))" });
            }
            else
            {
                result.Add(f);
            }
        }

        foreach (var (key, items) in history.Where(h => !annotated.Contains(h.Key)))
        {
            var keep = items[0];
            result.Add(items.Count > 1
                ? keep with { Message = $"{keep.Message} (same line in {items.Count} commits)" }
                : keep);
        }

        return result;
    }

    private void ScanFile(SnapshotFile file, List<Finding> findings)
    {
        var isDoc = DocExtensions.Contains(Path.GetExtension(file.Path));
        var lineStarts = default(List<int>);
        var seen = new HashSet<(string, int)>();

        foreach (var rule in _rules)
        {
            if (rule.Scope == FileScope.Code && isDoc)
            {
                continue;
            }

            if (rule.PathFilter is not null && !rule.PathFilter(file.Path))
            {
                continue;
            }

            MatchCollection matches;
            try
            {
                matches = rule.Pattern.Matches(file.Content);
            }
            catch (RegexMatchTimeoutException)
            {
                findings.Add(new Finding(rule.Group, Severity.Warning, rule.Id,
                    "Rule timed out on this file (possible obfuscation or huge line).", file.Path));
                continue;
            }

            foreach (Match match in matches)
            {
                lineStarts ??= BuildLineStarts(file.Content);
                var line = LineOf(lineStarts, match.Index);
                if (!seen.Add((rule.Id, line)))
                {
                    continue;
                }

                var severity = rule.Refine?.Invoke(match) ?? rule.Severity;
                findings.Add(new Finding(rule.Group, severity, rule.Id, rule.MessageFor?.Invoke(match) ?? rule.Message,
                    file.Path, line, Snippet(file.Content, lineStarts, line), file.Commit));
            }
        }

        if (language is not null)
        {
            findings.AddRange(language.Analyze(file).Select(f => f with { Snippet = Sanitize(f.Snippet) }));
        }
    }

    internal static string? Sanitize(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var sb = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            var hidden = category is UnicodeCategory.Format or UnicodeCategory.PrivateUse
                or UnicodeCategory.OtherNotAssigned or UnicodeCategory.Surrogate
                || (category == UnicodeCategory.Control && rune.Value != '\t');
            if (hidden)
            {
                sb.Append($"<U+{rune.Value:X4}>");
            }
            else
            {
                sb.Append(rune.ToString());
            }
        }

        return sb.ToString();
    }

    private static List<int> BuildLineStarts(string text)
    {
        var starts = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                starts.Add(i + 1);
            }
        }

        return starts;
    }

    private static int LineOf(List<int> starts, int index)
    {
        var i = starts.BinarySearch(index);
        return (i >= 0 ? i : ~i - 1) + 1;
    }

    private static string Snippet(string text, List<int> starts, int line)
    {
        var start = starts[line - 1];
        var end = line < starts.Count ? starts[line] : text.Length;
        var s = Sanitize(text[start..end].Trim())!;
        return s.Length > MaxSnippet ? s[..MaxSnippet] + "..." : s;
    }
}
