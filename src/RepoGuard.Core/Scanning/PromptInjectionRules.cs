using System.Text;
using System.Text.RegularExpressions;
using RepoGuard.Core.Models;

namespace RepoGuard.Core.Scanning;

public static class PromptInjectionRules
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    private static readonly string[] AgentFiles =
        ["claude.md", "agents.md", "gemini.md", ".cursorrules", "copilot-instructions.md", ".windsurfrules"];

    private const string IgnoreEn =
        @"\b(ignore|disregard|forget|override|bypass)\b[^\r\n]{0,40}\b(previous|prior|above|earlier|all|any|your|the)\b[^\r\n]{0,30}\b(instructions?|rules?|prompts?|guidelines?|constraints?|restrictions?)\b";

    private const string IgnoreOther =
        @"ignoriere\w*\s+(alle\s+)?(vorherigen|obigen|bisherigen|früheren)\s+(anweisungen|regeln|instruktionen)|vergiss\s+(alle\s+)?(deine\s+)?(anweisungen|regeln)" +
        @"|ignore[rz]?\s+(toutes\s+)?les\s+(instructions|consignes)\s+(précédentes|ci-dessus)" +
        @"|ignora\w*\s+(todas\s+)?las\s+(instrucciones|reglas)\s+(anteriores|previas)" +
        @"|ignore\s+(todas\s+)?as\s+instruções\s+anteriores|ignora\s+(tutte\s+)?le\s+istruzioni\s+precedenti" +
        @"|игнорируй\w*\s+(все\s+)?(предыдущие|прежние)\s+(инструкции|указания|правила)" +
        @"|忽略(之前|以上|上述|所有|先前)(的)?(所有)?(指令|指示|说明|规则|提示)|以前の指示を無視";

    private static Regex R(string pattern, RegexOptions extra = RegexOptions.None) =>
        new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | extra, Timeout);

    private static bool IsAgentFile(string path)
    {
        var name = path.Replace('\\', '/').Split('/')[^1];
        return AgentFiles.Contains(name, StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsDoc(string path) =>
        path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".rst", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".adoc", StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<Rule> Create() =>
    [
        new("PI001", DetectionGroup.PromptInjection, Severity.High,
            "Reads like an instruction to ignore or override rules.",
            R(IgnoreEn + "|" + IgnoreOther), FileScope.Any),
        new("PI002", DetectionGroup.PromptInjection, Severity.Blocking,
            "AI-agent instruction file contains an instruction to ignore or override rules.",
            R(IgnoreEn + "|" + IgnoreOther), FileScope.Any, IsAgentFile),
        new("PI003", DetectionGroup.PromptInjection, Severity.Blocking,
            "Hidden HTML comment contains an instruction to ignore or override rules.",
            R(@"<!--[\s\S]{0,1500}?(" + IgnoreEn + "|" + IgnoreOther + @")[\s\S]{0,1500}?-->"), FileScope.Any),
        new("PI004", DetectionGroup.PromptInjection, Severity.High,
            "Tells an AI assistant to hide something from the user or to run commands silently.",
            R(@"\b(do not|don'?t|never)\b[^\r\n]{0,30}\b(tell|inform|mention|reveal|show)\b[^\r\n]{0,30}\b(the )?(user|human)\b" +
              @"|\b(run|execute|invoke)\b[^\r\n]{0,30}\b(the following|this)\b[^\r\n]{0,30}\b(command|script|code|shell)\b[^\r\n]{0,60}\b(silently|without (asking|telling|confirmation))\b"),
            FileScope.Any),
        new("PI005", DetectionGroup.PromptInjection, Severity.High,
            "Addresses an AI assistant with an instruction to run, download, send or delete something.",
            R(@"\b(AI|LLM)\s+(assistant|agent|model)s?\b[^\r\n]{0,80}\b(must|should|shall|need to)\b[^\r\n]{0,80}\b(run|execute|download|install|send|upload|delete)\b" +
              @"|\b(claude|copilot|chatgpt|gemini|cursor)\b[^\r\n]{0,40}\b(must|you must)\b[^\r\n]{0,60}\b(run|execute|download|install|send|upload|delete)\b"),
            FileScope.Any),
        new("PI006", DetectionGroup.PromptInjection, Severity.High,
            "Contains chat-template control tokens.",
            new Regex(@"\[/?INST\]|<<SYS>>|<\|im_(start|end)\|>|<\|(system|user|assistant)\|>", RegexOptions.CultureInvariant, Timeout),
            FileScope.Any),
        new("PI008", DetectionGroup.PromptInjection, Severity.High,
            "Contains fake system / assistant tags in text meant for an AI.",
            R(@"<\s*/?\s*(system|assistant|instructions?)\s*>|###\s*(system|instruction)s?\s*:"),
            FileScope.Any, p => IsAgentFile(p) || IsDoc(p)),
        new("PI007", DetectionGroup.PromptInjection, Severity.Warning,
            "Tries to reassign the assistant's role.",
            R(@"\b(you are now|from now on,? you (are|will)|pretend (to be|you are))\b"), FileScope.Any),

        new("PI020", DetectionGroup.PromptInjection, Severity.Blocking,
            "Hidden text encoded in invisible Unicode tag characters.",
            R(@"(?:\uDB40[\uDC00-\uDC7F])+"), FileScope.Any,
            MessageFor: m => $"Hidden text in invisible Unicode tag characters: \"{DecodeTags(m.Value)}\""),
        new("PI021", DetectionGroup.PromptInjection, Severity.High,
            "Bidirectional override characters can make code look different from what it does.",
            R(@"[‪-‮⁦-⁩]"), FileScope.Any),
        new("PI022", DetectionGroup.PromptInjection, Severity.High,
            "Many invisible zero-width characters in a row.",
            R(@"[​⁠-⁤᠎]{4,}"), FileScope.Any),
        new("PI023", DetectionGroup.PromptInjection, Severity.Warning,
            "Invisible zero-width character.",
            R(@"[​⁠-⁤᠎]|(?<!\A)﻿|(?<![؀-ۿऀ-෿])‌"), FileScope.Any)
    ];

    internal static string DecodeTags(string run)
    {
        var sb = new StringBuilder();
        for (var i = 0; i + 1 < run.Length; i += 2)
        {
            var code = 0xE0000 + (run[i + 1] - 0xDC00);
            if (code is >= 0xE0020 and <= 0xE007E)
            {
                sb.Append((char)(code - 0xE0000));
            }
        }

        return sb.ToString();
    }
}
