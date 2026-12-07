using BooksWriterStudio.Services;
using Novolis.Avalonia.Mobile;
using Novolis.IO.Git;
using Novolis.Work;

namespace BooksWriterStudio.Unit;

public sealed class BookWorkTests
{
    [Test]
    public async Task Project_id_matches_the_book_id()
    {
        await Assert.That(BookWork.ProjectIdFor("harbor").Value).IsEqualTo("harbor");
        await Assert.That(BookWork.ProjectIdFor(" harbor ").Value).IsEqualTo("harbor");
    }

    [Test]
    public async Task Signed_out_book_does_not_link_or_start()
    {
        var work = new BookWork(new MemoryTokens(), new WriterSession());
        await work.BindBookAsync("https://github.com/Ada/Harbor.git", "harbor", "Harbor");
        await Assert.That(work.IsReady).IsFalse();
        await Assert.That(work.CanSignIn).IsTrue();
        await Assert.That(work.Owner).IsEqualTo("Ada");
        await Assert.That(work.Name).IsEqualTo("Harbor");
        await Assert.That(work.PrepareCommit("harbor", "  Chapter  ")).IsEqualTo("Chapter");

        var started = false;
        try
        {
            await work.StartAsync("Draft", null);
        }
        catch (InvalidOperationException)
        {
            started = true;
        }

        await Assert.That(started).IsTrue();
    }

    [Test]
    public async Task Library_tracks_projects_and_items_without_github()
    {
        var root = Path.Combine(Path.GetTempPath(), "writer-work-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var work = new BookWork(new MemoryTokens(), new WriterSession()) { LibraryRoot = root };
            await work.BindBookAsync("https://github.com/Ada/Harbor.git", "harbor", "Harbor");
            await Assert.That(work.IsReady).IsTrue();
            await Assert.That(work.CanSignIn).IsTrue();
            await work.RefreshAsync();
            await Assert.That(work.Projects.Count).IsEqualTo(1);
            await Assert.That(work.Projects[0].Title).IsEqualTo("Harbor");

            var project = await work.CreateProjectAsync("Revision");
            var item = await work.StartAsync("Check the quay", null);
            await work.AddNoteAsync("Look at the lamp.");
            await work.CloseActiveAsync();
            await Assert.That(work.ClosedIssues.Count).IsEqualTo(1);
            await Assert.That(work.Notes[0].Body).IsEqualTo("Look at the lamp.");
            await Assert.That(work.PrepareCommit(project.Id.Value, "Chapter")).IsEqualTo("Chapter\n\nWork 1.");

            var again = new BookWork(new MemoryTokens(), new WriterSession()) { LibraryRoot = root };
            await again.BindBookAsync("https://github.com/Ada/Harbor.git", "harbor", "Harbor");
            await again.SelectProjectAsync(project.Id.Value);
            await Assert.That(again.OpenIssues.Count).IsEqualTo(0);
            await Assert.That(again.ClosedIssues[0].Id).IsEqualTo(item.Id);
            await Assert.That(again.ClosedIssues[0].Title).IsEqualTo("Check the quay");
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task Missing_remote_cannot_start_sign_in()
    {
        var work = new BookWork(new MemoryTokens(), new WriterSession());
        await work.BindBookAsync("No remote", "harbor", "Harbor");
        await Assert.That(work.CanSignIn).IsFalse();
        await Assert.That(work.Status).Contains("GitHub remote");
        var thrown = false;
        try
        {
            await work.BeginSignInAsync();
        }
        catch (InvalidOperationException)
        {
            thrown = true;
        }

        await Assert.That(thrown).IsTrue();
    }

    [Test]
    public async Task Push_links_the_active_item_and_closes_only_after_success_when_chosen()
    {
        var store = new ScriptedIssues();
        var work = new BookWork(new MemoryTokens(), new WriterSession(), store);
        await work.BindBookAsync("git@github.com:Ada/Harbor.git", "harbor", "Harbor");
        var created = await work.StartAsync("Draft the quay", null);
        await Assert.That(created.Id.Value).IsEqualTo("1");
        await Assert.That(work.PrepareCommit("harbor", "Fixes Ada/Harbor#1")).IsEqualTo("Refs Ada/Harbor#1");
        work.Tracker.CloseAfterPush = true;
        await Assert.That(work.PrepareCommit("harbor", "Fixes Other/Repo#1")).IsEqualTo("Fixes Other/Repo#1\n\nFixes #1");
        work.Tracker.CloseAfterPush = false;

        string? seen = null;
        var rejected = await work.PushAsync(
            "harbor",
            "Chapter",
            (linked, _) =>
            {
                seen = linked;
                return Task.FromResult(GitOperationResult.Fail("push", "rejected"));
            });
        await Assert.That(seen).IsEqualTo("Chapter\n\n#1");
        await Assert.That(rejected.Closed).IsFalse();
        await Assert.That(store.CloseAttempts).IsEqualTo(0);
        await Assert.That((await store.GetAsync(created.Id))!.State).IsEqualTo(WorkIssueState.Open);

        var exploded = false;
        try
        {
            await work.PushAsync(
                "harbor",
                "Chapter",
                (_, _) => Task.FromException<GitOperationResult>(new InvalidOperationException("down")));
        }
        catch (InvalidOperationException)
        {
            exploded = true;
        }

        await Assert.That(exploded).IsTrue();
        await Assert.That(store.CloseAttempts).IsEqualTo(0);

        var linkedOnly = await work.PushAsync(
            "harbor",
            "Chapter",
            (message, _) => Task.FromResult(GitOperationResult.Success("push", message)));
        await Assert.That(linkedOnly.Message).IsEqualTo("Chapter\n\n#1");
        await Assert.That(linkedOnly.Closed).IsFalse();
        await Assert.That(store.CloseAttempts).IsEqualTo(0);

        var otherBook = await work.PushAsync(
            "headland",
            "Chapter",
            (message, _) => Task.FromResult(GitOperationResult.Success("push", message)));
        await Assert.That(otherBook.Message).IsEqualTo("Chapter");
        await Assert.That(otherBook.Closed).IsFalse();

        work.Tracker.CloseAfterPush = true;
        store.ThrowOnClose = true;
        var failedClose = await work.PushAsync(
            "harbor",
            "Chapter",
            (_, _) => Task.FromResult(GitOperationResult.Success("push", "ok")));
        await Assert.That(failedClose.Result.Ok).IsTrue();
        await Assert.That(failedClose.Closed).IsFalse();
        await Assert.That(failedClose.CloseError).IsNotNull();
        await Assert.That(failedClose.Message).Contains("Fixes #1");
        await Assert.That((await store.GetAsync(created.Id))!.State).IsEqualTo(WorkIssueState.Open);
        await Assert.That(work.Tracker.CloseAfterPush).IsTrue();

        store.ThrowOnClose = false;
        var closed = await work.PushAsync(
            "harbor",
            "Chapter",
            (_, _) => Task.FromResult(GitOperationResult.Success("push", "ok")));
        await Assert.That(closed.Closed).IsTrue();
        await Assert.That(closed.CloseError).IsNull();
        await Assert.That(work.Tracker.Active!.State).IsEqualTo(WorkIssueState.Closed);
        await Assert.That(work.Tracker.CloseAfterPush).IsFalse();
        await Assert.That(store.CloseAttempts).IsEqualTo(2);
    }

    [Test]
    public async Task Commit_links_the_books_in_progress_issue_without_a_manual_choice()
    {
        var store = new ScriptedIssues();
        store.Seed(new WorkIssue(
            new WorkIssueId("14"),
            BookWork.ProjectIdFor("harbor"),
            "Coffee",
            status: new WorkIssueStatus("S", "In progress", "started", keepsOpen: true)));
        var work = new BookWork(new MemoryTokens(), new WriterSession(), store);
        await work.BindBookAsync("git@github.com:Ada/Harbor.git", "harbor", "Harbor");
        await work.RefreshAsync();
        await Assert.That(work.Tracker.Active!.Id.Value).IsEqualTo("14");
        await Assert.That(work.PrepareCommit("harbor", "Chapter")).IsEqualTo("Chapter\n\n#14");
        await Assert.That(work.PrepareCommit("headland", "Chapter")).IsEqualTo("Chapter");

        work.Tracker.Clear();
        await Assert.That(work.PrepareCommit("harbor", "Chapter")).IsEqualTo("Chapter");
    }

    sealed class MemoryTokens : ISecureTokenStore
    {
        public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) =>
            Task.FromResult<string?>(null);

        public Task SetAsync(string key, string value, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    sealed class ScriptedIssues : IWorkIssueStore
    {
        readonly Dictionary<string, WorkIssue> _issues = new(StringComparer.OrdinalIgnoreCase);
        int _next = 1;

        public int CloseAttempts { get; private set; }

        public bool ThrowOnClose { get; set; }

        public Task<IReadOnlyList<WorkIssue>> ListByProjectAsync(
            WorkProjectId projectId,
            WorkIssueState? state = null,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<WorkIssue> list = _issues.Values
                .Where(issue => issue.ProjectId == projectId)
                .Where(issue => state is null || issue.State == state)
                .ToArray();
            return Task.FromResult(list);
        }

        public void Seed(WorkIssue issue) => _issues[issue.Id.Value] = issue;

        public Task<WorkIssue?> GetAsync(WorkIssueId id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_issues.TryGetValue(id.Value, out var issue) ? issue : null);

        public Task<WorkIssue> CreateAsync(CreateWorkIssueRequest request, CancellationToken cancellationToken = default)
        {
            var issue = new WorkIssue(new WorkIssueId((_next++).ToString(System.Globalization.CultureInfo.InvariantCulture)), request.ProjectId, request.Title, request.Body);
            _issues[issue.Id.Value] = issue;
            return Task.FromResult(issue);
        }

        public Task<WorkIssue> SetStateAsync(WorkIssueId id, WorkIssueState state, CancellationToken cancellationToken = default)
        {
            CloseAttempts++;
            if (ThrowOnClose)
                throw new InvalidOperationException("close failed");
            var existing = _issues[id.Value];
            var updated = new WorkIssue(existing.Id, existing.ProjectId, existing.Title, existing.Body, state, existing.Labels);
            _issues[id.Value] = updated;
            return Task.FromResult(updated);
        }

        public Task<WorkIssue> SetLabelsAsync(WorkIssueId id, IReadOnlyList<string> labels, CancellationToken cancellationToken = default) =>
            Task.FromResult(_issues[id.Value]);

        public Task<WorkComment> AddCommentAsync(WorkIssueId id, string body, CancellationToken cancellationToken = default) =>
            Task.FromResult(new WorkComment("1", body));

        public Task<IReadOnlyList<WorkComment>> ListCommentsAsync(WorkIssueId id, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<WorkComment>>([]);
    }
}
