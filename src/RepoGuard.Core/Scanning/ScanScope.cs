namespace RepoGuard.Core.Scanning;

public enum FileSelection
{
    All,
    RelevantOnly
}

public sealed record ScanScope(FileSelection Files, int? CommitDepth)
{
    public static ScanScope Everything { get; } = new(FileSelection.All, null);
}

public sealed record CommitStep(string Label, int? Depth);

public static class ScopeOptions
{
    private static readonly int[] FixedSteps = [500, 100, 10];

    public static IReadOnlyList<CommitStep> CommitSteps(int commitCount)
    {
        var steps = new List<CommitStep> { new("All history", null) };
        if (commitCount <= 1)
        {
            steps.Add(new CommitStep("Working tree only (no history)", 0));
            return steps;
        }

        var candidates = FixedSteps.Append(commitCount / 2)
            .Where(n => n > 1 && n < commitCount)
            .Distinct()
            .OrderByDescending(n => n);

        foreach (var n in candidates)
        {
            steps.Add(new CommitStep($"Last {n} commits", n));
        }

        steps.Add(new CommitStep("Last commit only", 1));
        steps.Add(new CommitStep("Working tree only (no history)", 0));
        return steps;
    }
}
