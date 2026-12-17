using System.Text.Json;
using RepoGuard.Core.Models;
using RepoGuard.Core.Tools;

namespace RepoGuard.Core.Scanners;

public static class SemgrepScanner
{
    private static readonly Dictionary<string, string> Env = new()
    {
        ["SEMGREP_SEND_METRICS"] = "off",
        ["SEMGREP_ENABLE_VERSION_CHECK"] = "0",
        ["PYTHONUTF8"] = "1",
        ["PYTHONIOENCODING"] = "utf-8"
    };

    public static async Task<IReadOnlyList<Finding>> RunAsync(
        string exe, string ruleConfig, string exportDir, CancellationToken ct)
    {
        Directory.CreateDirectory(Git.ClonedRepo.TempRoot);
        var report = Path.Combine(Git.ClonedRepo.TempRoot, "report-" + Guid.NewGuid().ToString("N") + ".json");

        string[] args =
        [
            "scan", "--config", ruleConfig, "--json", "--output", report, "--quiet",
            "--metrics", "off", "--disable-version-check", "--timeout", "20",
            "--max-target-bytes", "2000000", "."
        ];

        try
        {
            var result = await ProcessRunner.RunAsync(exe, args, TimeSpan.FromMinutes(15), ct, exportDir, env: Env);
            if (result.TimedOut)
            {
                throw new TimeoutException("Semgrep timed out.");
            }

            if (!File.Exists(report))
            {
                var detail = result.StdErr.Trim();
                throw new InvalidOperationException(
                    $"Semgrep produced no report (exit {result.ExitCode}): {(detail.Length > 300 ? detail[..300] : detail)}");
            }

            return ParseReport(File.ReadAllText(report));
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
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("results", out var results))
        {
            return [];
        }

        var findings = new List<Finding>();
        foreach (var r in results.EnumerateArray())
        {
            var extra = r.TryGetProperty("extra", out var x) ? x : default;
            var severity = Str(extra, "severity") switch
            {
                "ERROR" => Severity.High,
                "WARNING" => Severity.Warning,
                _ => Severity.Low
            };

            var lines = Str(extra, "lines")?.Trim() ?? "";
            var checkId = Str(r, "check_id") ?? "unknown";
            var path = (Str(r, "path") ?? "?").Replace('\\', '/');
            var line = r.TryGetProperty("start", out var s) && s.TryGetProperty("line", out var l) && l.TryGetInt32(out var n)
                ? n
                : (int?)null;

            findings.Add(new Finding(
                DetectionGroup.StaticAnalysis,
                severity,
                "SG:" + checkId[(checkId.LastIndexOf('.') + 1)..],
                Str(extra, "message") ?? checkId,
                path,
                line,
                lines.Length > 200 ? lines[..200] + "..." : lines));
        }

        return findings;
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;
}
