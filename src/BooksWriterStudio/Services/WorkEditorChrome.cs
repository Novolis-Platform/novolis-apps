using Novolis.Work;

namespace BooksWriterStudio.Services;

/// <summary>Issues shown beside the editor: session pins plus GitHub In progress items for this book.</summary>
internal static class WorkEditorChrome
{
    public static IReadOnlyList<WorkIssue> Issues(IReadOnlyList<WorkIssue> open, IReadOnlyList<WorkIssue> pinned)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<WorkIssue>();
        foreach (var issue in pinned)
        {
            if (seen.Add(issue.Id.Value))
                list.Add(issue);
        }

        foreach (var issue in open)
        {
            if (!IsInProgress(issue) || !seen.Add(issue.Id.Value))
                continue;
            list.Add(issue);
        }

        return list;
    }

    public static bool IsInProgress(WorkIssue issue) =>
        issue.State == WorkIssueState.Open
        && issue.Status is { KeepsOpen: true } status
        && (status.Name.Equals("In progress", StringComparison.OrdinalIgnoreCase)
            || (status.CategoryKey.Equals("started", StringComparison.OrdinalIgnoreCase)
                && status.Name.Contains("progress", StringComparison.OrdinalIgnoreCase)));
}
