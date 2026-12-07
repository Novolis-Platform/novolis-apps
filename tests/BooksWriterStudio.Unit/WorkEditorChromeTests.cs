using BooksWriterStudio.Services;
using Novolis.Work;

namespace BooksWriterStudio.Unit;

public sealed class WorkEditorChromeTests
{
    [Test]
    public async Task In_progress_status_shows_beside_the_editor_without_a_pin()
    {
        var project = new WorkProjectId("calypso");
        var progress = new WorkIssue(
            new WorkIssueId("14"),
            project,
            "Coffee",
            status: new WorkIssueStatus("S2", "In progress", "started", keepsOpen: true));
        var review = new WorkIssue(
            new WorkIssueId("15"),
            project,
            "Review",
            status: new WorkIssueStatus("S4", "In review", "started", keepsOpen: true));
        var plain = new WorkIssue(new WorkIssueId("16"), project, "Galley");

        var beside = WorkEditorChrome.Issues([progress, review, plain], []);

        await Assert.That(beside.Count).IsEqualTo(1);
        await Assert.That(beside[0].Id.Value).IsEqualTo("14");
    }
}
