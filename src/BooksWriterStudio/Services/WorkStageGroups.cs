using Novolis.Avalonia.Work;
using Novolis.Work;

namespace BooksWriterStudio.Services;

/// <summary>Groups open issues by GitHub issue status. Pins stay out of the groups.</summary>
internal static class WorkStageGroups
{
    public static IReadOnlyList<WorkStageGroup> From(
        IReadOnlyList<WorkIssue> open,
        IReadOnlyList<WorkIssueStatus> options,
        IReadOnlyList<WorkIssue> pinned)
    {
        var openOptions = options.Where(option => option.KeepsOpen).ToArray();
        if (openOptions.Length == 0)
            return [];

        var pinnedIds = pinned.Select(issue => issue.Id.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var remaining = open.Where(issue => !pinnedIds.Contains(issue.Id.Value)).ToArray();
        var placed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var groups = new List<WorkStageGroup>(openOptions.Length);
        foreach (var option in openOptions)
        {
            var issues = remaining.Where(issue => Same(issue, option)).ToArray();
            foreach (var issue in issues)
                placed.Add(issue.Id.Value);
            groups.Add(new WorkStageGroup(option.Name, issues));
        }

        foreach (var extra in remaining
            .Where(issue => issue.Status is { KeepsOpen: true } && !placed.Contains(issue.Id.Value))
            .GroupBy(issue => issue.Status!.Name, StringComparer.OrdinalIgnoreCase))
            groups.Add(new WorkStageGroup(extra.Key, extra.ToArray()));

        return groups;
    }

    public static IReadOnlyList<WorkIssue> Unstaged(
        IReadOnlyList<WorkIssue> open,
        IReadOnlyList<WorkStageGroup> stages,
        IReadOnlyList<WorkIssue> pinned)
    {
        var placed = stages.SelectMany(stage => stage.Issues).Select(issue => issue.Id.Value)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var issue in pinned)
            placed.Add(issue.Id.Value);
        return open.Where(issue => !placed.Contains(issue.Id.Value)).ToArray();
    }

    static bool Same(WorkIssue issue, WorkIssueStatus option) =>
        issue.Status is not null
        && (string.Equals(issue.Status.Id, option.Id, StringComparison.Ordinal)
            || string.Equals(issue.Status.Name, option.Name, StringComparison.OrdinalIgnoreCase));
}
