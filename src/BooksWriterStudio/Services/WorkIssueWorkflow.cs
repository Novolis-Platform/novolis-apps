using Novolis.Work;

namespace BooksWriterStudio.Services;

/// <summary>Groups open issues by <see cref="WorkFlowState"/> for the Work board and editor strip.</summary>
internal static class WorkIssueWorkflow
{
    public static IReadOnlyList<WorkIssue> Inbox(IEnumerable<WorkIssue> open) =>
        open.Where(issue => WorkFlowStates.Of(issue) == WorkFlowState.Inbox).ToArray();

    public static IReadOnlyList<WorkIssue> Working(IEnumerable<WorkIssue> open) =>
        open.Where(WorkFlowStates.IsWorking).ToArray();

    public static IReadOnlyList<WorkIssue> Todo(IEnumerable<WorkIssue> open) =>
        open.Where(issue => WorkFlowStates.Of(issue) == WorkFlowState.Todo).ToArray();

    public static IReadOnlyList<WorkIssue> Backlog(IEnumerable<WorkIssue> open) =>
        open.Where(issue => WorkFlowStates.Of(issue) == WorkFlowState.Backlog).ToArray();
}