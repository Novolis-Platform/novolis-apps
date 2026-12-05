using Novolis.Avalonia.Mobile;
using Novolis.IO.Git;
using Novolis.IO.GitHub;
using Novolis.Manuscript;
using Novolis.Work;
using Novolis.Work.GitHub;

namespace BooksWriterStudio.Services;

/// <summary>
/// GitHub work for the open book. Membership is the same <c>novel:{bookId}</c> label Books Mobile uses.
/// The commit links the active item, and the item is closed only after a successful push when the writer opts in.
/// </summary>
internal sealed class BookWork
{
    public const string DefaultGitHubClientId = "Iv23lieombuYLqbFAsY9";

    readonly ISecureTokenStore _tokens;
    readonly WriterSession _session;
    readonly GitHubDeviceAuth _deviceAuth;
    readonly bool _injected;
    readonly UnavailableWorkIssues _stub = new();
    readonly IIssueTemplateCatalog? _injectedCatalog;
    CancellationTokenSource? _signIn;
    GitHubWorkSession? _gitSession;
    IIssueTemplateCatalog? _catalog;
    LibraryWorkStore? _library;
    string? _openedRoot;
    string? _boundBookId;
    string? _boundToken;
    string? _bookKey;
    string? _displayName;
    bool _linkGitHub;

    public BookWork(
        ISecureTokenStore tokens,
        WriterSession session,
        IWorkIssueStore? issues = null,
        IIssueTemplateCatalog? templates = null,
        GitHubDeviceAuth? deviceAuth = null)
    {
        _tokens = tokens;
        _session = session;
        _deviceAuth = deviceAuth ?? new GitHubDeviceAuth();
        _injected = issues is not null;
        _linkGitHub = _injected;
        _injectedCatalog = templates;
        _catalog = templates;
        Issues = issues;
        Tracker = new WorkTracker(issues ?? _stub);
    }

    public WorkTracker Tracker { get; }

    public bool IsReady { get; private set; }

    public bool CanSignIn { get; private set; }

    public bool IsSigningIn { get; private set; }

    public string Status { get; private set; } = "Sign in to track work on GitHub.";

    /// <summary>Library checkout that owns <c>.novolis/writer-work/ledger.json</c>.</summary>
    public string? LibraryRoot { get; set; }

    /// <summary>Why GitHub issues are not the tracker, when sign-in still succeeded.</summary>
    public string? Notice { get; private set; }

    public IReadOnlyList<WorkProject> Projects { get; private set; } = [];

    public IReadOnlyList<WorkIssue> ClosedIssues { get; private set; } = [];

    public IReadOnlyList<WorkComment> Notes { get; private set; } = [];

    public string? Owner { get; private set; }

    public string? Name { get; private set; }

    public IReadOnlyList<WorkIssue> OpenIssues { get; private set; } = [];

    public IReadOnlyList<IssueTemplate> Templates { get; private set; } = [];

    IWorkIssueStore? Issues { get; set; }

    WorkProjectId? ProjectId { get; set; }

    public static string MembershipLabel(string bookId) => $"novel:{bookId.Trim()}";

    public static WorkProjectId ProjectIdFor(string bookId) => new(bookId.Trim());

    public async Task BindBookAsync(
        string? remoteUrl,
        string? bookId,
        string? bookTitle,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(bookId))
        {
            RememberRemote(remoteUrl);
            _boundBookId = null;
            UseSignedOut("Enter a book first.");
            return;
        }

        RememberRemote(remoteUrl);
        if (_injected)
        {
            ProjectId = ProjectIdFor(bookId);
            IsReady = true;
            CanSignIn = false;
            Status = "Work store ready.";
            return;
        }

        AttachLibrary(bookId, bookTitle);
        var token = await _tokens.GetAsync(SecureTokenKeys.GitHubOAuthAccessToken, cancellationToken)
            .ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(Owner))
        {
            if (_library is not null)
            {
                ReadyLocal(bookId, string.IsNullOrWhiteSpace(Owner)
                    ? "Tracking work in this library."
                    : "Tracking work in this library. Sign in to connect GitHub.");
                return;
            }

            UseSignedOut(string.IsNullOrWhiteSpace(Owner)
                ? "This library has no GitHub remote."
                : "Sign in to track work on GitHub.");
            return;
        }

        await BindTokenAsync(token, bookId, bookTitle, cancellationToken).ConfigureAwait(false);
    }

    public async Task<BookWorkSignIn> BeginSignInAsync(CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(Owner))
            throw new InvalidOperationException("This library has no GitHub remote.");
        CancelSignIn();
        _signIn = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var clientId = ResolveClientId();
        var scope = clientId.StartsWith("Iv", StringComparison.OrdinalIgnoreCase) ? null : "repo";
        var device = await _deviceAuth.RequestDeviceCodeAsync(clientId, scope, _signIn.Token).ConfigureAwait(false);
        Status = $"Enter {device.UserCode} on GitHub and approve access.";
        IsSigningIn = true;
        return new BookWorkSignIn(device);
    }

    public async Task CompleteSignInAsync(
        BookWorkSignIn signIn,
        string? remoteUrl,
        string? bookId,
        string? bookTitle,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(signIn);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            _signIn?.Token ?? CancellationToken.None);
        try
        {
            var clientId = ResolveClientId();
            var token = await _deviceAuth.WaitForAccessTokenAsync(clientId, signIn.Device, linked.Token)
                .ConfigureAwait(false);
            await _tokens.SetAsync(SecureTokenKeys.GitHubOAuthAccessToken, token, linked.Token).ConfigureAwait(false);
            await BindBookAsync(remoteUrl, bookId, bookTitle, linked.Token).ConfigureAwait(false);
        }
        finally
        {
            IsSigningIn = false;
        }
    }

    public void CancelSignIn()
    {
        IsSigningIn = false;
        _signIn?.Cancel();
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (!IsReady || ProjectId is null)
        {
            OpenIssues = [];
            ClosedIssues = [];
            Projects = [];
            Notes = [];
            if (!_injected)
                Templates = [];
            return;
        }

        if (_library is not null)
            Projects = await _library.ListAsync(cancellationToken).ConfigureAwait(false);
        OpenIssues = await Tracker.RefreshAsync(ProjectId.Value, cancellationToken).ConfigureAwait(false);
        ClosedIssues = Issues is null
            ? []
            : await Issues.ListByProjectAsync(ProjectId.Value, WorkIssueState.Closed, cancellationToken).ConfigureAwait(false);
        Notes = Tracker.Active is null || Issues is null
            ? []
            : await Issues.ListCommentsAsync(Tracker.Active.Id, cancellationToken).ConfigureAwait(false);
        Templates = await ReadTemplatesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SelectProjectAsync(string projectId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectId);
        if (!IsReady)
            throw new InvalidOperationException("Open a book before choosing a project.");
        ProjectId = new WorkProjectId(projectId);
        Tracker.Clear();
        await RefreshAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<WorkProject> CreateProjectAsync(string title, CancellationToken cancellationToken = default)
    {
        if (_library is null)
            throw new InvalidOperationException("Open a library before creating a project.");
        var created = await _library.CreateAsync(title, cancellationToken: cancellationToken).ConfigureAwait(false);
        await SelectProjectAsync(created.Id.Value, cancellationToken).ConfigureAwait(false);
        return created;
    }

    public async Task CloseActiveAsync(CancellationToken cancellationToken = default)
    {
        await SetActiveStateAsync(WorkIssueState.Closed, cancellationToken).ConfigureAwait(false);
    }

    public async Task ReopenActiveAsync(CancellationToken cancellationToken = default)
    {
        await SetActiveStateAsync(WorkIssueState.Open, cancellationToken).ConfigureAwait(false);
    }

    public async Task AddNoteAsync(string body, CancellationToken cancellationToken = default)
    {
        if (Tracker.Active is null || Issues is null)
            throw new InvalidOperationException("Choose a work item before adding a note.");
        await Issues.AddCommentAsync(Tracker.Active.Id, body, cancellationToken).ConfigureAwait(false);
        Notes = await Issues.ListCommentsAsync(Tracker.Active.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<WorkIssue> StartAsync(string title, string? templateId, CancellationToken cancellationToken = default)
    {
        if (!IsReady || ProjectId is null)
            throw new InvalidOperationException("Sign in with GitHub to start a work item.");
        var created = await Tracker.StartAsync(ProjectId.Value, title, templateId: templateId, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        await RefreshAsync(cancellationToken).ConfigureAwait(false);
        return created;
    }

    public string PrepareCommit(string bookId, string? message) =>
        Tracker.PrepareCommit(message, ProjectIdFor(bookId), Link);

    public async Task<BookWorkPush> PushAsync(
        string bookId,
        string? message,
        Func<string, CancellationToken, Task<GitOperationResult>> push,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(push);
        var linked = PrepareCommit(bookId, message);
        var result = await push(linked, cancellationToken).ConfigureAwait(false);
        if (!result.Ok)
            return new BookWorkPush(linked, result, false, null);
        try
        {
            var closed = await Tracker.CompletePushAsync(ProjectIdFor(bookId), cancellationToken).ConfigureAwait(false);
            return new BookWorkPush(linked, result, closed, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new BookWorkPush(linked, result, false, ex.Message);
        }
    }

    async Task BindTokenAsync(string token, string bookId, string? bookTitle, CancellationToken cancellationToken)
    {
        if (_library is not null)
        {
            await RememberGitHubAsync(token, bookId, bookTitle, cancellationToken).ConfigureAwait(false);
            return;
        }

        var registrations = Registrations(bookId, bookTitle);
        var bookKey = string.Join('\n', registrations.Select(item => item.Id).OrderBy(id => id, StringComparer.OrdinalIgnoreCase));
        if (Issues is not null
            && string.Equals(_boundToken, token, StringComparison.Ordinal)
            && string.Equals(_bookKey, bookKey, StringComparison.Ordinal))
        {
            ProjectId = ProjectIdFor(bookId);
            IsReady = true;
            CanSignIn = false;
            Status = string.IsNullOrWhiteSpace(_displayName) ? "Signed in." : _displayName;
            return;
        }

        if (_gitSession is not null)
            await _gitSession.DisposeAsync().ConfigureAwait(false);
        GitHubWorkSession session;
        try
        {
            session = await GitHubWorkSession.CreateAsync(token, "Novolis.BooksWriterStudio", cancellationToken)
                .ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            UseSignedOut(ex.Message);
            return;
        }

        _gitSession = session;
        var options = new GitHubWorkOptions(Owner!, Name!, registrations, id => MembershipLabel(id.Value));
        var labels = new GitHubWorkLabelStore(session, options);
        var projects = new GitHubWorkProjectStore(session, options, labels);
        var templates = new GitHubIssueTemplateCatalog(session, options);
        var issues = new GitHubWorkIssueStore(session, options, projects, templates, labels);
        Tracker.Attach(issues);
        Issues = issues;
        _catalog = templates;
        _boundToken = token;
        _bookKey = bookKey;
        _displayName = _gitSession.DisplayName;
        ProjectId = ProjectIdFor(bookId);
        IsReady = true;
        CanSignIn = false;
        Status = string.IsNullOrWhiteSpace(_displayName) ? "Signed in." : _displayName;
    }

    IReadOnlyList<GitHubWorkProjectRegistration> Registrations(string bookId, string? bookTitle)
    {
        var list = new List<GitHubWorkProjectRegistration>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var book in EnumerateBooks())
        {
            if (!seen.Add(book.Id))
                continue;
            var title = string.IsNullOrWhiteSpace(book.Title) ? book.Id : book.Title;
            list.Add(new GitHubWorkProjectRegistration(book.Id, title, book.Subtitle, MembershipLabel(book.Id)));
        }

        if (seen.Add(bookId.Trim()))
        {
            var title = string.IsNullOrWhiteSpace(bookTitle) ? bookId.Trim() : bookTitle.Trim();
            list.Add(new GitHubWorkProjectRegistration(bookId.Trim(), title, null, MembershipLabel(bookId)));
        }

        return list;
    }

    IEnumerable<BookInfo> EnumerateBooks()
    {
        foreach (var series in _session.Series)
        {
            foreach (var book in series.Books)
                yield return book;
        }

        foreach (var book in _session.StandaloneBooks)
            yield return book;
    }

    async Task<IReadOnlyList<IssueTemplate>> ReadTemplatesAsync(CancellationToken cancellationToken)
    {
        if (_catalog is null)
            return [];
        return await _catalog.ListAsync(cancellationToken).ConfigureAwait(false);
    }

    void RememberRemote(string? remoteUrl)
    {
        if (GitHubRepositoryAddress.TryParse(remoteUrl, out var owner, out var name))
        {
            Owner = owner;
            Name = name;
            return;
        }

        Owner = null;
        Name = null;
    }

    void AttachLibrary(string bookId, string? bookTitle)
    {
        _boundBookId = bookId.Trim();
        if (string.IsNullOrWhiteSpace(LibraryRoot))
            return;

        if (_library is null || !string.Equals(_openedRoot, LibraryRoot, StringComparison.OrdinalIgnoreCase))
        {
            _library = LibraryWorkStore.Open(LibraryRoot);
            _openedRoot = LibraryRoot;
            _linkGitHub = false;
        }

        _library.EnsureProject(_boundBookId, string.IsNullOrWhiteSpace(bookTitle) ? _boundBookId : bookTitle.Trim());
        foreach (var book in EnumerateBooks())
        {
            if (string.IsNullOrWhiteSpace(book.Id))
                continue;
            var title = string.IsNullOrWhiteSpace(book.Title) ? book.Id : book.Title;
            _library.EnsureProject(book.Id, title, book.Subtitle);
        }
    }

    void ReadyLocal(string bookId, string status)
    {
        if (_library is null)
            return;
        if (!ReferenceEquals(Issues, _library))
            Tracker.Attach(_library);
        Issues = _library;
        _linkGitHub = false;
        _catalog = null;
        ProjectId = ProjectIdFor(bookId);
        IsReady = true;
        CanSignIn = string.IsNullOrWhiteSpace(_displayName) && !string.IsNullOrWhiteSpace(Owner);
        Status = status;
    }

    async Task RememberGitHubAsync(string token, string bookId, string? bookTitle, CancellationToken cancellationToken)
    {
        Notice = null;
        try
        {
            if (_gitSession is not null)
                await _gitSession.DisposeAsync().ConfigureAwait(false);
            var session = await GitHubWorkSession.CreateAsync(token, "Novolis.BooksWriterStudio", cancellationToken)
                .ConfigureAwait(false);
            _gitSession = session;
            _displayName = session.DisplayName;
            _boundToken = token;
            var options = new GitHubWorkOptions(Owner!, Name!, Registrations(bookId, bookTitle), id => MembershipLabel(id.Value));
            var labels = new GitHubWorkLabelStore(session, options);
            var projects = new GitHubWorkProjectStore(session, options, labels);
            var templates = new GitHubIssueTemplateCatalog(session, options);
            var issues = new GitHubWorkIssueStore(session, options, projects, templates, labels);
            await issues.ListByProjectAsync(ProjectIdFor(bookId), WorkIssueState.Open, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Notice = GitHubNotice(ex);
            if (_gitSession is null)
                _displayName = null;
        }

        var status = string.IsNullOrWhiteSpace(_displayName) ? "Tracking work in this library." : _displayName;
        ReadyLocal(bookId, status);
    }

    async Task SetActiveStateAsync(WorkIssueState state, CancellationToken cancellationToken)
    {
        if (Tracker.Active is null || Issues is null)
            throw new InvalidOperationException("Choose a work item first.");
        var updated = await Issues.SetStateAsync(Tracker.Active.Id, state, cancellationToken).ConfigureAwait(false);
        Tracker.Select(updated);
        await RefreshAsync(cancellationToken).ConfigureAwait(false);
    }

    static string GitHubNotice(Exception ex) =>
        ex.Message.Contains("Resource not accessible by integration", StringComparison.OrdinalIgnoreCase)
            ? "GitHub is connected, but this app cannot read issues or projects for the library. Work stays in the library."
            : "GitHub did not return work. Work stays in the library.";

    void UseSignedOut(string status)
    {
        Notice = null;
        _displayName = null;
        if (_library is not null && _boundBookId is not null)
        {
            _gitSession = null;
            _boundToken = null;
            ReadyLocal(_boundBookId, status);
            return;
        }

        if (!_injected)
            Tracker.Attach(_stub);
        Issues = _injected ? Issues : null;
        _catalog = _injected ? _injectedCatalog : null;
        Templates = [];
        _gitSession = null;
        _boundToken = null;
        _bookKey = null;
        _displayName = null;
        ProjectId = null;
        IsReady = false;
        CanSignIn = !_injected && !string.IsNullOrWhiteSpace(Owner);
        Status = status;
        OpenIssues = [];
        ClosedIssues = [];
        Projects = [];
        Notes = [];
    }

    string Link(string text, WorkIssueId id, bool close)
    {
        if (_linkGitHub)
            return GitHubWorkCommitLink.Apply(text, id, close, Owner, Name);
        var trailer = close ? $"Work {id.Value} done." : $"Work {id.Value}.";
        var trimmed = (text ?? string.Empty).Trim();
        if (trimmed.Contains(trailer, StringComparison.Ordinal))
            return trimmed;
        return trimmed.Length == 0 ? trailer : trimmed + "\n\n" + trailer;
    }

    static string ResolveClientId()
    {
        var env = Environment.GetEnvironmentVariable("NOVOLIS_GITHUB_CLIENT_ID");
        return string.IsNullOrWhiteSpace(env) ? DefaultGitHubClientId : env.Trim();
    }

    sealed class UnavailableWorkIssues : IWorkIssueStore
    {
        const string Message = "Sign in with GitHub to track work.";

        public Task<IReadOnlyList<WorkIssue>> ListByProjectAsync(WorkProjectId projectId, WorkIssueState? state = null, CancellationToken cancellationToken = default) =>
            Task.FromException<IReadOnlyList<WorkIssue>>(Denied());

        public Task<WorkIssue?> GetAsync(WorkIssueId id, CancellationToken cancellationToken = default) =>
            Task.FromException<WorkIssue?>(Denied());

        public Task<WorkIssue> CreateAsync(CreateWorkIssueRequest request, CancellationToken cancellationToken = default) =>
            Task.FromException<WorkIssue>(Denied());

        public Task<WorkIssue> SetStateAsync(WorkIssueId id, WorkIssueState state, CancellationToken cancellationToken = default) =>
            Task.FromException<WorkIssue>(Denied());

        public Task<WorkIssue> SetLabelsAsync(WorkIssueId id, IReadOnlyList<string> labels, CancellationToken cancellationToken = default) =>
            Task.FromException<WorkIssue>(Denied());

        public Task<WorkComment> AddCommentAsync(WorkIssueId id, string body, CancellationToken cancellationToken = default) =>
            Task.FromException<WorkComment>(Denied());

        public Task<IReadOnlyList<WorkComment>> ListCommentsAsync(WorkIssueId id, CancellationToken cancellationToken = default) =>
            Task.FromException<IReadOnlyList<WorkComment>>(Denied());

        static Exception Denied() => new InvalidOperationException(Message);
    }
}
