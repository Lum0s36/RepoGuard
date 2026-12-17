using System.Text.Json;
using RepoGuard.Core.Models;
using RepoGuard.Core.Tools;

namespace RepoGuard.Core.Scanners;

public static class GitleaksScanner
{
    public static async Task<IReadOnlyList<Finding>> RunAsync(
        string exe, string repoPath, int? commitDepth, CancellationToken ct)
    {
        Directory.CreateDirectory(Git.ClonedRepo.TempRoot);
        var report = Path.Combine(Git.ClonedRepo.TempRoot, "report-" + Guid.NewGuid().ToString("N") + ".json");

        var args = new List<string>
        {
            "git", "--no-banner", "--redact", "--exit-code", "0",
            "--report-format", "json", "--report-path", report
        };

        if (commitDepth is { } depth)
        {
            args.Add($"--log-opts=-n {Math.Max(depth, 1)}");
        }

        args.Add(repoPath);

        try
        {
            var result = await ProcessRunner.RunAsync(exe, args, TimeSpan.FromMinutes(10), ct);
            if (result.TimedOut)
            {
                throw new TimeoutException("Gitleaks timed out.");
            }

            if (result.ExitCode != 0)
            {
                throw new InvalidOperationException($"Gitleaks exited with {result.ExitCode}: {result.StdErr.Trim()}");
            }

            return File.Exists(report) ? ParseReport(File.ReadAllText(report)) : [];
        }
        finally
        {
            if (File.Exists(report))
            {
                File.Delete(report);
            }
        }
    }

    public static IReadOnlyList<Finding> ParseReport(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var findings = new List<Finding>();
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            var commit = Str(e, "Commit");
            var match = Str(e, "Match") ?? "";
            findings.Add(new Finding(
                DetectionGroup.SecretAccess,
                Severity.Warning,
                "GL:" + (Str(e, "RuleID") ?? "unknown"),
                "Hardcoded secret: " + (Str(e, "Description") ?? "secret"),
                Str(e, "File") ?? "?",
                e.TryGetProperty("StartLine", out var l) && l.TryGetInt32(out var line) ? line : null,
                match.Length > 200 ? match[..200] + "..." : match,
                commit is { Length: >= 8 } ? commit[..8] : commit));
        }

        return findings;
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
