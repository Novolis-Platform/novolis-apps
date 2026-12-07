using Novolis.Avalonia.Mobile;
using Novolis.IO.GitHub;
using Novolis.Manuscript;
using Novolis.Work;
using Novolis.Work.GitHub;

namespace BooksMobile.Services;

/// <summary>
/// Host-side GitHub work stores for Books Mobile. Novel → project mapping stays here
/// (<c>novel:{bookId}</c>), not in Work.Abstractions or Work.GitHub defaults.
/// </summary>
public sealed class BooksWorkService
{
    readonly BooksMobileSession _session;
    readonly BooksMobileOptions _options;
    readonly ISecureTokenStore _tokens;

    readonly Dictionary<string, string> _chosen = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> _suppressed = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, bool> _closeAfterPush = new(StringComparer.OrdinalIgnoreCase);

    GitHubWorkSession? _workSession;
    GitHubWorkIssueStore? _issues;
    GitHubIssueTemplateCatalog? _templates;
    string? _boundToken;

    /// <summary>Creates the Books work façade.</summary>
    public BooksWorkService(
        BooksMobileSession session,
        BooksMobileOptions options,
        ISecureTokenStore tokens)
    {
        _session = session;
        _options = options;
        _tokens = tokens;
    }

    /// <summary>Membership label for a manuscript book id.</summary>
    public static string NovelLabel(string bookId) => $"novel:{bookId.Trim()}";

    /// <summary>Opaque work project id for a book (host mapping).</summary>
    public static WorkProjectId ProjectIdForBook(string bookId) => new(bookId.Trim());

    /// <summary>Whether GitHub work APIs can be used (signed in, not local-only).</summary>
    public bool IsAvailable =>
        _session.IsSignedIn && !_session.IsLocalWorkspace;

    /// <summary>Ensures stores are bound to the current device token.</summary>
    public async Task EnsureReadyAsync(CancellationToken cancellationToken = default)
    {
        if (!IsAvailable)
        {
            Clear();
            return;
        }

        var token = await _tokens.GetAsync(SecureTokenKeys.GitHubOAuthAccessToken, cancellationToken)
            .ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(token))
        {
            Clear();
            return;
        }

        if (_workSession is not null
            && string.Equals(_boundToken, token, StringComparison.Ordinal)
            && _issues is not null)
        {
            return;
        }

        Clear();
        _workSession = await GitHubWorkSession.CreateAsync(token, "Novolis.BooksMobile", cancellationToken)
            .ConfigureAwait(false);
        _boundToken = token;
        var options = BuildOptions();
        var labels = new GitHubWorkLabelStore(_workSession, options);
        var projects = new GitHubWorkProjectStore(_workSession, options, labels);
        _templates = new GitHubIssueTemplateCatalog(_workSession, options);
        _issues = new GitHubWorkIssueStore(_workSession, options, projects, _templates, labels);
    }

    /// <summary>Lists open issues for the current novel/book.</summary>
    public async Task<IReadOnlyList<WorkIssue>> ListOpenIssuesAsync(
        string bookId,
        CancellationToken cancellationToken = default)
    {
        await EnsureReadyAsync(cancellationToken).ConfigureAwait(false);
        if (_issues is null)
            return [];
        return await _issues
            .ListByProjectAsync(ProjectIdForBook(bookId), WorkIssueState.Open, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Lists issue templates from the repo catalog.</summary>
    public async Task<IReadOnlyList<IssueTemplate>> ListTemplatesAsync(
        CancellationToken cancellationToken = default)
    {
        await EnsureReadyAsync(cancellationToken).ConfigureAwait(false);
        if (_templates is null)
            return [];
        return await _templates.ListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Creates an issue for a book, optionally from a template.</summary>
    public async Task<WorkIssue> CreateIssueAsync(
        string bookId,
        string title,
        string? templateId = null,
        CancellationToken cancellationToken = default)
    {
        await EnsureReadyAsync(cancellationToken).ConfigureAwait(false);
        if (_issues is null)
            throw new InvalidOperationException("Sign in with GitHub to create work issues.");
        return await _issues
            .CreateAsync(
                new CreateWorkIssueRequest(ProjectIdForBook(bookId), title, templateId: templateId),
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Lists closed issues for the current novel/book.</summary>
    public async Task<IReadOnlyList<WorkIssue>> ListClosedIssuesAsync(
        string bookId,
        CancellationToken cancellationToken = default)
    {
        await EnsureReadyAsync(cancellationToken).ConfigureAwait(false);
        if (_issues is null)
            return [];
        return await _issues
            .ListByProjectAsync(ProjectIdForBook(bookId), WorkIssueState.Closed, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>GitHub issue statuses for the repository.</summary>
    public async Task<IReadOnlyList<WorkIssueStatus>> ListStatusesAsync(CancellationToken cancellationToken = default)
    {
        await EnsureReadyAsync(cancellationToken).ConfigureAwait(false);
        if (_issues is null)
            return [];
        return await _issues.ListStatusesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sets the GitHub issue status.</summary>
    public async Task SetStatusAsync(WorkIssueId id, string statusId, CancellationToken cancellationToken = default)
    {
        await EnsureReadyAsync(cancellationToken).ConfigureAwait(false);
        if (_issues is null)
            throw new InvalidOperationException("Sign in with GitHub to update work issues.");
        await _issues.SetStatusAsync(id, statusId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Comments on an issue.</summary>
    public async Task<IReadOnlyList<WorkComment>> ListNotesAsync(WorkIssueId id, CancellationToken cancellationToken = default)
    {
        await EnsureReadyAsync(cancellationToken).ConfigureAwait(false);
        if (_issues is null)
            return [];
        return await _issues.ListCommentsAsync(id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Adds a comment.</summary>
    public async Task AddNoteAsync(WorkIssueId id, string body, CancellationToken cancellationToken = default)
    {
        await EnsureReadyAsync(cancellationToken).ConfigureAwait(false);
        if (_issues is null)
            throw new InvalidOperationException("Sign in with GitHub to update work issues.");
        await _issues.AddCommentAsync(id, body, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Checks and releases associated with the issue.</summary>
    public async Task<WorkIssueActivity> ActivityAsync(WorkIssueId id, CancellationToken cancellationToken = default)
    {
        await EnsureReadyAsync(cancellationToken).ConfigureAwait(false);
        if (_issues is null)
            return WorkIssueActivity.None;
        return await _issues.ActivityAsync(id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Closes an issue.</summary>
    public async Task CloseIssueAsync(WorkIssueId id, CancellationToken cancellationToken = default)
    {
        await EnsureReadyAsync(cancellationToken).ConfigureAwait(false);
        if (_issues is null)
            throw new InvalidOperationException("Sign in with GitHub to update work issues.");
        await _issues.SetStateAsync(id, WorkIssueState.Closed, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reopens an issue.</summary>
    public async Task ReopenIssueAsync(WorkIssueId id, CancellationToken cancellationToken = default)
    {
        await EnsureReadyAsync(cancellationToken).ConfigureAwait(false);
        if (_issues is null)
            throw new InvalidOperationException("Sign in with GitHub to update work issues.");
        await _issues.SetStateAsync(id, WorkIssueState.Open, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Pins this open issue as the one commits from the book mention.</summary>
    public void ChooseForCommits(string bookId, string issueId)
    {
        _suppressed.Remove(bookId);
        _chosen[bookId] = issueId;
    }

    /// <summary>Turns commit linking for the book on or off.</summary>
    public void SetCommitLink(string bookId, bool enabled)
    {
        if (enabled)
            _suppressed.Remove(bookId);
        else
            _suppressed.Add(bookId);
    }

    /// <summary>Whether commits from the book mention its active issue.</summary>
    public bool CommitLinkEnabled(string bookId) => !_suppressed.Contains(bookId);

    /// <summary>Whether the next successful push should close the linked issue.</summary>
    public bool CloseAfterPush(string bookId) =>
        _closeAfterPush.TryGetValue(bookId, out var close) && close;

    /// <summary>Sets the close-after-push choice for the book.</summary>
    public void SetCloseAfterPush(string bookId, bool close) => _closeAfterPush[bookId] = close;

    /// <summary>The issue a commit from this book should mention.</summary>
    public WorkIssue? ActiveFor(string bookId, IReadOnlyList<WorkIssue> open) =>
        WorkActiveIssue.ForCommit(
            open,
            _chosen.TryGetValue(bookId, out var id) ? id : null,
            _suppressed.Contains(bookId));

    /// <summary>Commit message with the book's active issue attached. Does not close the issue itself.</summary>
    public async Task<CommitLink> LinkCommitAsync(
        string bookId,
        string? message,
        CancellationToken cancellationToken = default)
    {
        var text = (message ?? string.Empty).Trim();
        if (!IsAvailable || string.IsNullOrWhiteSpace(bookId))
            return new CommitLink(string.IsNullOrWhiteSpace(text) ? null : text, null, false);
        var open = await ListOpenIssuesAsync(bookId, cancellationToken).ConfigureAwait(false);
        var issue = ActiveFor(bookId, open);
        if (issue is null)
            return new CommitLink(string.IsNullOrWhiteSpace(text) ? null : text, null, false);
        var close = CloseAfterPush(bookId);
        var linked = GitHubWorkCommitLink.Apply(text, issue.Id, close, _options.RepoOwner, _options.RepoName);
        return new CommitLink(linked, issue.Id, close);
    }

    /// <summary>A commit message and the issue it should close after a successful push.</summary>
    public readonly record struct CommitLink(string? Message, WorkIssueId? IssueId, bool Close);

    GitHubWorkOptions BuildOptions()
    {
        var registrations = new List<GitHubWorkProjectRegistration>();
        foreach (var book in EnumerateBooks())
        {
            registrations.Add(new GitHubWorkProjectRegistration(
                book.Id,
                book.Title,
                book.Subtitle,
                NovelLabel(book.Id)));
        }

        return new GitHubWorkOptions(
            _options.RepoOwner,
            _options.RepoName,
            registrations,
            projectLabel: id => NovelLabel(id.Value));
    }

    IEnumerable<BookInfo> EnumerateBooks()
    {
        foreach (var series in _session.LoadSeries())
        {
            foreach (var book in series.Books)
                yield return book;
        }

        foreach (var book in _session.LoadStandaloneBooks())
            yield return book;
    }

    void Clear()
    {
        _workSession = null;
        _issues = null;
        _templates = null;
        _boundToken = null;
    }
}
