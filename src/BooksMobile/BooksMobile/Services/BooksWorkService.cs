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

    /// <summary>Closes an issue.</summary>
    public async Task CloseIssueAsync(WorkIssueId id, CancellationToken cancellationToken = default)
    {
        await EnsureReadyAsync(cancellationToken).ConfigureAwait(false);
        if (_issues is null)
            throw new InvalidOperationException("Sign in with GitHub to update work issues.");
        await _issues.SetStateAsync(id, WorkIssueState.Closed, cancellationToken).ConfigureAwait(false);
    }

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
