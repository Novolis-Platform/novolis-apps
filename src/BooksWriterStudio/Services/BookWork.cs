using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Novolis.Avalonia.Mobile;
using Novolis.IO.Git;
using Novolis.IO.GitHub;
using Novolis.Manuscript;
using Novolis.Work;
using Novolis.Work.GitHub;

namespace BooksWriterStudio.Services;

/// <summary>
/// GitHub work for the open book. Membership is the Book hierarchy label and/or title prefix.
/// Working pins live in the session (editor side panel). Issue open/closed is intrinsic GitHub state.
/// </summary>
internal sealed class BookWork
{
    public const string DefaultGitHubClientId = "Iv23lieombuYLqbFAsY9";

    readonly ISecureTokenStore _tokens;
    readonly WriterSession _session;
    readonly ILogger<BookWork> _log;
    readonly GitHubDeviceAuth _deviceAuth;
    readonly bool _injected;
    readonly UnavailableWorkIssues _stub = new();
    readonly IIssueTemplateCatalog? _injectedCatalog;
    CancellationTokenSource? _signIn;
    GitHubWorkSession? _gitSession;
    IIssueTemplateCatalog? _catalog;
    LibraryWorkStore? _library;
    RepoIssueStore? _repoIssues;
    string? _openedRoot;
    string? _boundBookId;
    string? _boundToken;
    string? _displayName;
    bool _linkGitHub;

    public BookWork(
        ISecureTokenStore tokens,
        WriterSession session,
        IWorkIssueStore? issues = null,
        IIssueTemplateCatalog? templates = null,
        GitHubDeviceAuth? deviceAuth = null,
        ILogger<BookWork>? log = null)
    {
        _tokens = tokens;
        _session = session;
        _log = log ?? NullLogger<BookWork>.Instance;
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

    /// <summary>GitHub device code while sign-in is waiting for approval.</summary>
    public string? UserCode { get; private set; }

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

    /// <summary>GitHub issue statuses for the open repository, in display order.</summary>
    public IReadOnlyList<WorkIssueStatus> StatusOptions { get; private set; } = [];

    /// <summary>Pins and GitHub In progress issues for the open book, shown beside the editor.</summary>
    public IReadOnlyList<WorkIssue> WorkingChromeIssues =>
        WorkEditorChrome.Issues(OpenIssues, Tracker.Working);

    /// <summary>Checks and releases for the issues beside the editor, keyed by issue id.</summary>
    public IReadOnlyDictionary<string, WorkIssueActivity> Activity { get; private set; } =
        new Dictionary<string, WorkIssueActivity>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<IssueTemplate> Templates { get; private set; } = [];

    /// <summary>Local library ledger shows the project picker; GitHub uses hierarchy labels + workflow state.</summary>
    public bool UsesLocalProjectPicker => _library is not null && ReferenceEquals(Issues, _library);

    /// <summary>Hierarchy candidates inferred from the manuscript domain (not stored locally).</summary>
    public WorkHierarchyCandidates HierarchyCandidates => WorkHierarchyCatalog.Infer(_session);

    /// <summary>Default hierarchy labels for the open book.</summary>
    public (string? Universe, string? Series, string? Book) OpenBookHierarchy
    {
        get
        {
            var book = _session.SelectedBook;
            if (book is null)
                return (null, null, null);
            var series = _session.SelectedSeries
                ?? _session.Series.FirstOrDefault(entry =>
                    entry.Books.Any(b => string.Equals(b.Id, book.Id, StringComparison.OrdinalIgnoreCase)));
            return (
                WorkHierarchyCatalog.UniverseLabelFor(series),
                series is null ? null : WorkHierarchyCatalog.SeriesLabelFor(series),
                WorkHierarchyCatalog.BookLabelFor(book, series));
        }
    }

    IWorkIssueStore? Issues { get; set; }

    WorkProjectId? ProjectId { get; set; }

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
        UserCode = device.UserCode;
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
            UserCode = null;
        }
    }

    public void CancelSignIn()
    {
        IsSigningIn = false;
        UserCode = null;
        _signIn?.Cancel();
    }

    public async Task SyncForOpenBookAsync(
        string? remoteUrl,
        string bookId,
        string? bookTitle,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await BindBookAsync(remoteUrl, bookId, bookTitle, cancellationToken).ConfigureAwait(false);
            await RefreshAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning(ex, "Work sync failed book={BookId} remote={HasRemote}", bookId, !string.IsNullOrWhiteSpace(remoteUrl));
            throw;
        }
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (!IsReady || ProjectId is null)
        {
            OpenIssues = [];
            ClosedIssues = [];
            StatusOptions = [];
            Projects = [];
            Notes = [];
            Activity = new Dictionary<string, WorkIssueActivity>(StringComparer.OrdinalIgnoreCase);
            if (!_injected)
                Templates = [];
            LogChrome("not-ready");
            return;
        }

        Projects = _library is not null && ReferenceEquals(Issues, _library)
            ? await _library.ListAsync(cancellationToken).ConfigureAwait(false)
            : [];
        OpenIssues = await Tracker.RefreshAsync(ProjectId.Value, cancellationToken).ConfigureAwait(false);
        ClosedIssues = Issues is null
            ? []
            : await Issues.ListByProjectAsync(ProjectId.Value, WorkIssueState.Closed, cancellationToken).ConfigureAwait(false);
        Notes = Tracker.Active is null || Issues is null
            ? []
            : await Issues.ListCommentsAsync(Tracker.Active.Id, cancellationToken).ConfigureAwait(false);
        Templates = await ReadTemplatesAsync(cancellationToken).ConfigureAwait(false);
        StatusOptions = Issues is null
            ? []
            : await Issues.ListStatusesAsync(cancellationToken).ConfigureAwait(false);
        await LoadActivityAsync(cancellationToken).ConfigureAwait(false);
        LogChrome("refresh");
    }

    async Task LoadActivityAsync(CancellationToken cancellationToken)
    {
        if (Issues is null)
        {
            Activity = new Dictionary<string, WorkIssueActivity>(StringComparer.OrdinalIgnoreCase);
            return;
        }

        var map = new Dictionary<string, WorkIssueActivity>(StringComparer.OrdinalIgnoreCase);
        foreach (var issue in WorkingChromeIssues.Take(6))
        {
            try
            {
                map[issue.Id.Value] = await Issues.ActivityAsync(issue.Id, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                map[issue.Id.Value] = WorkIssueActivity.None;
            }
        }

        Activity = map;
    }

    void LogChrome(string reason)
    {
        var progress = OpenIssues.Where(WorkEditorChrome.IsInProgress).ToArray();
        _log.LogInformation(
            "Work {Reason} book={BookId} ready={Ready} source={Source} owner={Owner} repo={Repo} open={Open} closed={Closed} statuses={Statuses} inProgress={InProgress} pins={Pins} besideEditor={Beside} statusNote={StatusNote} notice={Notice} line={Line}",
            reason,
            _boundBookId,
            IsReady,
            _repoIssues is null ? "local" : "github",
            Owner,
            Name,
            OpenIssues.Count,
            ClosedIssues.Count,
            StatusOptions.Count,
            progress.Length,
            Tracker.Working.Count,
            WorkingChromeIssues.Count,
            _repoIssues?.StatusDiagnostic,
            Notice,
            Status);
        foreach (var issue in progress.Take(12))
        {
            _log.LogInformation(
                "In progress #{Number} {Title} status={Status}",
                issue.Id.Value,
                issue.Title,
                issue.Status?.Name);
        }

        if (OpenIssues.Count > 0 && progress.Length == 0)
        {
            var sample = OpenIssues[0];
            _log.LogInformation(
                "No In progress status on {Open} open issues. First #{Number} status={Status}",
                OpenIssues.Count,
                sample.Id.Value,
                sample.Status?.Name ?? "(none)");
        }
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

    public void SelectPreview(WorkIssueId? id)
    {
        if (id is null)
            return;
        var issue = OpenIssues.FirstOrDefault(item => item.Id == id.Value)
            ?? ClosedIssues.FirstOrDefault(item => item.Id == id.Value);
        if (issue is not null)
            Tracker.Select(issue);
    }

    public async Task SetStatusAsync(WorkIssueId id, string statusId, CancellationToken cancellationToken = default)
    {
        if (Issues is null)
            throw new InvalidOperationException("Work is not ready.");
        await Issues.SetStatusAsync(id, statusId, cancellationToken).ConfigureAwait(false);
        await RefreshAsync(cancellationToken).ConfigureAwait(false);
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
        var created = await Tracker.StartAsync(
                ProjectId.Value,
                title,
                templateId: templateId,
                labels: LabelsForNewIssue(),
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        await RefreshAsync(cancellationToken).ConfigureAwait(false);
        return created;
    }

    public IReadOnlyList<WorkLabelSyncRow> BuildHierarchyUpsertPlan() =>
        WorkHierarchyCatalog.UpsertPlan(HierarchyCandidates);

    public async Task UpsertHierarchyLabelsAsync(CancellationToken cancellationToken = default)
    {
        if (_repoIssues is null)
            throw new InvalidOperationException("GitHub issues are not connected.");
        var plan = BuildHierarchyUpsertPlan().Select(row => row.Label);
        await _repoIssues.EnsureLabelsAsync(
                plan.Where(label => !string.IsNullOrWhiteSpace(label)).Distinct(StringComparer.OrdinalIgnoreCase),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public void PinWorking(WorkIssueId id)
    {
        var issue = OpenIssues.FirstOrDefault(item => item.Id == id)
            ?? throw new InvalidOperationException($"Work item '{id.Value}' was not found.");
        Tracker.PinWorking(issue);
    }

    public void UnpinWorking(WorkIssueId id) => Tracker.UnpinWorking(id);

    public async Task SetHierarchyAsync(
        WorkIssueId id,
        string? universeLabel,
        string? seriesLabel,
        string? bookLabel,
        CancellationToken cancellationToken = default)
    {
        if (Issues is null)
            throw new InvalidOperationException("Work is not ready.");
        var issue = await Issues.GetAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Work item '{id.Value}' was not found.");
        var labels = new List<string>();
        if (!string.IsNullOrWhiteSpace(universeLabel))
            labels.Add(universeLabel.Trim());
        if (!string.IsNullOrWhiteSpace(seriesLabel))
            labels.Add(seriesLabel.Trim());
        if (!string.IsNullOrWhiteSpace(bookLabel))
            labels.Add(bookLabel.Trim());
        // Keep unrelated labels (never re-add novel: or status:*).
        foreach (var existing in issue.Labels)
        {
            if (existing.StartsWith("Universe - ", StringComparison.OrdinalIgnoreCase)
                || existing.StartsWith("Series - ", StringComparison.OrdinalIgnoreCase)
                || existing.StartsWith("Book:", StringComparison.OrdinalIgnoreCase)
                || existing.StartsWith("Book ", StringComparison.OrdinalIgnoreCase)
                || existing.StartsWith("novel:", StringComparison.OrdinalIgnoreCase)
                || existing.StartsWith("status:", StringComparison.OrdinalIgnoreCase))
                continue;
            labels.Add(existing);
        }

        await Issues.SetLabelsAsync(id, labels.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), cancellationToken)
            .ConfigureAwait(false);
        await RefreshAsync(cancellationToken).ConfigureAwait(false);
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

    Task BindTokenAsync(string token, string bookId, string? bookTitle, CancellationToken cancellationToken) =>
        RememberGitHubAsync(token, bookId, bookTitle, cancellationToken);

    IReadOnlyList<GitHubWorkProjectRegistration> Registrations(string bookId, string? bookTitle)
    {
        var list = new List<GitHubWorkProjectRegistration>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var book in EnumerateBooks())
        {
            if (!seen.Add(book.Id))
                continue;
            var title = string.IsNullOrWhiteSpace(book.Title) ? book.Id : book.Title;
            var series = _session.Series.FirstOrDefault(entry =>
                entry.Books.Any(b => string.Equals(b.Id, book.Id, StringComparison.OrdinalIgnoreCase)));
            list.Add(new GitHubWorkProjectRegistration(
                book.Id,
                title,
                book.Subtitle,
                WorkHierarchyCatalog.BookLabelFor(book, series)));
        }

        if (seen.Add(bookId.Trim()))
        {
            var title = string.IsNullOrWhiteSpace(bookTitle) ? bookId.Trim() : bookTitle.Trim();
            list.Add(new GitHubWorkProjectRegistration(
                bookId.Trim(),
                title,
                null,
                WorkHierarchyCatalog.BookLabel(title, number: null)));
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
        if (_repoIssues is not null)
        {
            _repoIssues.Dispose();
            _repoIssues = null;
        }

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
        var registrations = Registrations(bookId, bookTitle);
        var readable = await ReadableTokenAsync(token, cancellationToken).ConfigureAwait(false);
        if (readable is null)
        {
            Notice = "Sign in again and approve Issues access for this library.";
            if (_library is not null)
                ReadyLocal(bookId, string.IsNullOrWhiteSpace(_displayName) ? "Tracking work in this library." : _displayName!);
            else
                UseSignedOut(string.IsNullOrWhiteSpace(_displayName) ? "Sign in to track work on GitHub." : _displayName!);
            Notice = "Sign in again and approve Issues access for this library.";
            CanSignIn = !string.IsNullOrWhiteSpace(Owner);
            return;
        }

        try
        {
            if (_gitSession is not null)
                await _gitSession.DisposeAsync().ConfigureAwait(false);
            var session = await GitHubWorkSession.CreateAsync(readable, "Novolis.BooksWriterStudio", cancellationToken)
                .ConfigureAwait(false);
            _gitSession = session;
            _displayName = session.DisplayName;
            _boundToken = readable;
            var store = RepoIssueStore.Open(readable, Owner!, Name!, registrations);
            var book = string.IsNullOrWhiteSpace(bookTitle) ? bookId : bookTitle.Trim();
            var who = string.IsNullOrWhiteSpace(_displayName) ? "Signed in" : _displayName;
            ReadyGitHub(bookId, store, who + " · " + book);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Notice = GitHubNotice(ex);
            if (_gitSession is null)
                _displayName = null;
            ReadyLocal(bookId, string.IsNullOrWhiteSpace(_displayName) ? "Tracking work in this library." : _displayName!);
            CanSignIn = !string.IsNullOrWhiteSpace(Owner);
        }
    }

    async Task<string?> ReadableTokenAsync(string token, CancellationToken cancellationToken)
    {
        if (await RepoIssueStore.CanReadAsync(token, Owner!, Name!, cancellationToken).ConfigureAwait(false))
            return token;
        var cli = await GitHubCliAccess.TryReadAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(cli))
            return null;
        return await RepoIssueStore.CanReadAsync(cli, Owner!, Name!, cancellationToken).ConfigureAwait(false) ? cli : null;
    }

    void ReadyGitHub(string bookId, RepoIssueStore store, string status)
    {
        if (_repoIssues is not null && !ReferenceEquals(_repoIssues, store))
            _repoIssues.Dispose();
        _repoIssues = store;
        Tracker.Attach(store);
        Issues = store;
        _linkGitHub = true;
        _catalog = null;
        ProjectId = ProjectIdFor(bookId);
        IsReady = true;
        CanSignIn = false;
        Notice = null;
        Status = status;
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
        _displayName = null;
        ProjectId = null;
        IsReady = false;
        CanSignIn = !_injected && !string.IsNullOrWhiteSpace(Owner);
        Status = status;
        OpenIssues = [];
        ClosedIssues = [];
        StatusOptions = [];
        Projects = [];
        Notes = [];
    }

    IReadOnlyList<string> LabelsForNewIssue()
    {
        var (universe, series, book) = OpenBookHierarchy;
        return new[] { universe, series, book }
            .Where(label => !string.IsNullOrWhiteSpace(label))
            .Select(label => label!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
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
