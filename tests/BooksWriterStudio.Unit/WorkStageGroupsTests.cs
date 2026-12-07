using BooksWriterStudio.Services;
using Novolis.Work;

namespace BooksWriterStudio.Unit;

public sealed class WorkStageGroupsTests
{
    [Test]
    public async Task Open_issues_group_by_github_status_without_status_labels()
    {
        var backlog = new WorkIssueStatus("S1", "Backlog", "backlog", keepsOpen: true);
        var progress = new WorkIssueStatus("S2", "In progress", "started", keepsOpen: true);
        var done = new WorkIssueStatus("S3", "Done", "completed", keepsOpen: false);
        var coffee = new WorkIssue(
            new WorkIssueId("14"),
            new WorkProjectId("calypso"),
            "Coffee",
            labels: ["Book: Calypso"],
            status: progress);
        var galley = new WorkIssue(new WorkIssueId("16"), new WorkProjectId("calypso"), "Galley");
        var open = new[] { coffee, galley };

        var groups = WorkStageGroups.From(open, [backlog, progress, done], []);
        var unstaged = WorkStageGroups.Unstaged(open, groups, []);

        await Assert.That(groups.Count).IsEqualTo(2);
        await Assert.That(groups[0].Name).IsEqualTo("Backlog");
        await Assert.That(groups[1].Name).IsEqualTo("In progress");
        await Assert.That(groups[0].Issues.Count).IsEqualTo(0);
        await Assert.That(groups[1].Issues[0].Id.Value).IsEqualTo("14");
        await Assert.That(unstaged.Single().Id.Value).IsEqualTo("16");
        await Assert.That(coffee.Labels.Any(label => label.StartsWith("status:", StringComparison.OrdinalIgnoreCase))).IsFalse();
        await Assert.That(coffee.Status!.Name).IsEqualTo("In progress");
    }
}
