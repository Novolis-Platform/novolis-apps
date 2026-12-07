using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Novolis.Work;
using Novolis.Work.GitHub;

namespace BooksWriterStudio.Services;

/// <summary>
/// GitHub issues for one repository. An issue belongs to a book when it carries the
/// Book hierarchy label, a legacy <c>novel:</c> label, or its title starts with the book title and a colon.
/// </summary>
internal sealed class RepoIssueStore : IWorkIssueStore, IDisposable
{
    static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    readonly HttpClient _http;
    readonly string _owner;
    readonly string _name;
    readonly IReadOnlyList<GitHubWorkProjectRegistration> _projects;
    IReadOnlyList<WorkIssueStatus> _statusOptions = [];

    /// <summary>Why GitHub issue statuses were not applied, when the last load failed.</summary>
    public string? StatusDiagnostic { get; private set; }

    RepoIssueStore(HttpClient http, string owner, string name, IReadOnlyList<GitHubWorkProjectRegistration> projects)
    {
        _http = http;
        _owner = owner;
        _name = name;
        _projects = projects;
    }

    public static RepoIssueStore Open(
        string token,
        string owner,
        string name,
        IReadOnlyList<GitHubWorkProjectRegistration> projects,
        HttpMessageHandler? handler = null)
    {
        var http = handler is null ? new HttpClient() : new HttpClient(handler);
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Novolis.BooksWriterStudio");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        http.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
        return new RepoIssueStore(http, owner, name, projects);
    }

    public static async Task<bool> CanReadAsync(string token, string owner, string name, CancellationToken cancellationToken = default)
    {
        using var store = Open(token, owner, name, []);
        using var response = await store._http.GetAsync(store.IssuesUri(1, "open"), cancellationToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
            return true;
        if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
            return false;
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        throw new InvalidOperationException($"GitHub issues request failed ({(int)response.StatusCode}). {Message(body)}");
    }

    public async Task<IReadOnlyList<WorkIssue>> ListByProjectAsync(
        WorkProjectId projectId,
        WorkIssueState? state = null,
        CancellationToken cancellationToken = default)
    {
        var project = RequireProject(projectId);
        var filter = state switch
        {
            WorkIssueState.Closed => "closed",
            WorkIssueState.Open => "open",
            _ => "all",
        };
        var issues = new List<WorkIssue>();
        for (var page = 1; page <= 10; page++)
        {
            var batch = await GetIssuesAsync(IssuesUri(page, filter), cancellationToken).ConfigureAwait(false);
            if (batch.Count == 0)
                break;
            foreach (var issue in batch)
            {
                if (IsPullRequest(issue))
                    continue;
                if (!Belongs(issue, project))
                    continue;
                issues.Add(ToIssue(issue, projectId));
            }

            if (batch.Count < 100)
                break;
        }

        return await AttachStatusesAsync(issues, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<WorkIssueStatus>> ListStatusesAsync(CancellationToken cancellationToken = default)
    {
        if (_statusOptions.Count > 0)
            return _statusOptions;
        var snapshot = await GitHubIssueStatuses.TryLoadAsync(_http, _owner, _name, [], cancellationToken)
            .ConfigureAwait(false);
        _statusOptions = snapshot?.Options ?? [];
        return _statusOptions;
    }

    public async Task<WorkIssueActivity> ActivityAsync(WorkIssueId id, CancellationToken cancellationToken = default)
    {
        if (!int.TryParse(id.Value, out var number))
            return WorkIssueActivity.None;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            return await GitHubIssueActivity.TryLoadAsync(_http, _owner, _name, number, limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return WorkIssueActivity.None;
        }
    }

    public async Task<WorkIssue> SetStatusAsync(WorkIssueId id, string statusId, CancellationToken cancellationToken = default)
    {
        if (!int.TryParse(id.Value, out var number))
            throw new InvalidOperationException($"Work item '{id.Value}' was not found.");
        await GitHubIssueStatuses.SetAsync(_http, _owner, _name, number, statusId, cancellationToken)
            .ConfigureAwait(false);
        return await GetRequiredAsync(id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<WorkIssue?> GetAsync(WorkIssueId id, CancellationToken cancellationToken = default)
    {
        if (!int.TryParse(id.Value, out _))
            return null;
        using var response = await _http.GetAsync(IssueUri(id.Value), cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;
        var issue = await ReadIssueAsync(response, cancellationToken).ConfigureAwait(false);
        if (IsPullRequest(issue))
            return null;
        var project = _projects.FirstOrDefault(item => Belongs(issue, item));
        if (project is null)
            return null;
        var attached = await AttachStatusesAsync([ToIssue(issue, new WorkProjectId(project.Id))], cancellationToken)
            .ConfigureAwait(false);
        return attached[0];
    }

    public async Task<WorkIssue> CreateAsync(CreateWorkIssueRequest request, CancellationToken cancellationToken = default)
    {
        var project = RequireProject(request.ProjectId);
        var title = Prefix(project.Title, request.Title);
        var labels = LabelsFor(project, request.Labels);
        await EnsureLabelsAsync(labels, cancellationToken).ConfigureAwait(false);
        var payload = JsonSerializer.Serialize(new { title, body = request.Body, labels }, JsonOptions);
        using var response = await _http.PostAsync(
            $"https://api.github.com/repos/{_owner}/{_name}/issues",
            new StringContent(payload, Encoding.UTF8, "application/json"),
            cancellationToken).ConfigureAwait(false);
        var issue = await ReadIssueAsync(response, cancellationToken).ConfigureAwait(false);
        var created = await AttachStatusesAsync([ToIssue(issue, request.ProjectId)], cancellationToken)
            .ConfigureAwait(false);
        return created[0];
    }

    public async Task<WorkIssue> SetStateAsync(WorkIssueId id, WorkIssueState state, CancellationToken cancellationToken = default)
    {
        var payload = JsonSerializer.Serialize(new { state = state == WorkIssueState.Closed ? "closed" : "open" }, JsonOptions);
        using var response = await _http.PatchAsync(
            IssueUri(id.Value),
            new StringContent(payload, Encoding.UTF8, "application/json"),
            cancellationToken).ConfigureAwait(false);
        var issue = await ReadIssueAsync(response, cancellationToken).ConfigureAwait(false);
        var updated = await AttachStatusesAsync([ToIssue(issue, ProjectOf(issue))], cancellationToken)
            .ConfigureAwait(false);
        return updated[0];
    }

    public async Task<WorkIssue> SetLabelsAsync(WorkIssueId id, IReadOnlyList<string> labels, CancellationToken cancellationToken = default)
    {
        var payload = JsonSerializer.Serialize(new { labels }, JsonOptions);
        using var response = await _http.PatchAsync(
            IssueUri(id.Value),
            new StringContent(payload, Encoding.UTF8, "application/json"),
            cancellationToken).ConfigureAwait(false);
        var issue = await ReadIssueAsync(response, cancellationToken).ConfigureAwait(false);
        var updated = await AttachStatusesAsync([ToIssue(issue, ProjectOf(issue))], cancellationToken)
            .ConfigureAwait(false);
        return updated[0];
    }

    public async Task<WorkComment> AddCommentAsync(WorkIssueId id, string body, CancellationToken cancellationToken = default)
    {
        var payload = JsonSerializer.Serialize(new { body }, JsonOptions);
        using var response = await _http.PostAsync(
            IssueUri(id.Value) + "/comments",
            new StringContent(payload, Encoding.UTF8, "application/json"),
            cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        var note = JsonSerializer.Deserialize<NoteDto>(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false), JsonOptions)
            ?? throw new InvalidOperationException("GitHub comment response was empty.");
        return new WorkComment(note.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), note.Body ?? body, note.CreatedAt);
    }

    public async Task<IReadOnlyList<WorkComment>> ListCommentsAsync(WorkIssueId id, CancellationToken cancellationToken = default)
    {
        using var response = await _http.GetAsync(IssueUri(id.Value) + "/comments?per_page=100", cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        var notes = JsonSerializer.Deserialize<List<NoteDto>>(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false), JsonOptions) ?? [];
        return notes
            .Select(note => new WorkComment(note.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), note.Body ?? "", note.CreatedAt))
            .ToArray();
    }

    public void Dispose() => _http.Dispose();

    async Task<IReadOnlyList<WorkIssue>> AttachStatusesAsync(
        IReadOnlyList<WorkIssue> issues,
        CancellationToken cancellationToken)
    {
        var ordered = issues.OrderByDescending(issue => issue.UpdatedAt).ToArray();
        var numbers = new List<int>(ordered.Length);
        foreach (var issue in ordered)
        {
            if (int.TryParse(issue.Id.Value, out var number))
                numbers.Add(number);
        }

        string? failure = null;
        var snapshot = await GitHubIssueStatuses.TryLoadAsync(
                _http,
                _owner,
                _name,
                numbers,
                cancellationToken,
                message => failure = message)
            .ConfigureAwait(false);
        StatusDiagnostic = snapshot is null ? failure ?? "Issue statuses were not returned." : null;
        if (snapshot is null)
            return ordered;
        _statusOptions = snapshot.Options;
        return ordered
            .Select(issue => int.TryParse(issue.Id.Value, out var number) && snapshot.ByNumber.TryGetValue(number, out var status)
                ? issue.WithStatus(status)
                : issue)
            .ToArray();
    }

    async Task<WorkIssue> GetRequiredAsync(WorkIssueId id, CancellationToken cancellationToken) =>
        await GetAsync(id, cancellationToken).ConfigureAwait(false)
        ?? throw new InvalidOperationException($"Work item '{id.Value}' was not found.");

    async Task<IReadOnlyList<IssueDto>> GetIssuesAsync(string uri, CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(uri, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize<List<IssueDto>>(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false), JsonOptions) ?? [];
    }

    async Task<IssueDto> ReadIssueAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize<IssueDto>(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false), JsonOptions)
            ?? throw new InvalidOperationException("GitHub issue response was empty.");
    }

    static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
            return;
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        throw new InvalidOperationException($"GitHub issues request failed ({(int)response.StatusCode}). {Message(body)}");
    }

    GitHubWorkProjectRegistration RequireProject(WorkProjectId id) =>
        _projects.FirstOrDefault(project => string.Equals(project.Id, id.Value, StringComparison.OrdinalIgnoreCase))
        ?? throw new InvalidOperationException($"Project '{id.Value}' was not found.");

    WorkProjectId ProjectOf(IssueDto issue)
    {
        var project = _projects.FirstOrDefault(item => Belongs(issue, item));
        return project is null ? new WorkProjectId(_projects[0].Id) : new WorkProjectId(project.Id);
    }

    string IssuesUri(int page, string state) =>
        $"https://api.github.com/repos/{_owner}/{_name}/issues?state={state}&per_page=100&page={page.ToString(System.Globalization.CultureInfo.InvariantCulture)}";

    string IssueUri(string number) =>
        $"https://api.github.com/repos/{_owner}/{_name}/issues/{number}";

    public async Task EnsureLabelsAsync(IEnumerable<string> names, CancellationToken cancellationToken = default)
    {
        foreach (var name in names.Where(static n => !string.IsNullOrWhiteSpace(n)))
            await EnsureLabelAsync(name.Trim(), cancellationToken).ConfigureAwait(false);
    }

    async Task EnsureLabelAsync(string name, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Serialize(new { name }, JsonOptions);
        using var response = await _http.PostAsync(
            $"https://api.github.com/repos/{_owner}/{_name}/labels",
            new StringContent(payload, Encoding.UTF8, "application/json"),
            cancellationToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode || response.StatusCode == System.Net.HttpStatusCode.UnprocessableEntity)
            return;
    }

    static List<string> LabelsFor(GitHubWorkProjectRegistration project, IReadOnlyList<string> extra)
    {
        var labels = new List<string>();
        // Membership is the Book hierarchy label (never novel: / status:*).
        if (!string.IsNullOrWhiteSpace(project.MembershipLabel)
            && !project.MembershipLabel.StartsWith("novel:", StringComparison.OrdinalIgnoreCase))
            labels.Add(project.MembershipLabel);
        foreach (var label in extra)
        {
            if (label.StartsWith("novel:", StringComparison.OrdinalIgnoreCase)
                || label.StartsWith("status:", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!labels.Contains(label, StringComparer.OrdinalIgnoreCase))
                labels.Add(label);
        }

        return labels;
    }

    static bool IsPullRequest(IssueDto issue) =>
        issue.PullRequest is { ValueKind: JsonValueKind.Object };

    static bool Belongs(IssueDto issue, GitHubWorkProjectRegistration project)
    {
        if (!string.IsNullOrWhiteSpace(project.MembershipLabel)
            && issue.Labels.Any(label => string.Equals(label.Name, project.MembershipLabel, StringComparison.OrdinalIgnoreCase)))
            return true;
        // Legacy Books Mobile membership — read only, never written by Writer Studio.
        if (issue.Labels.Any(label => string.Equals(label.Name, "novel:" + project.Id, StringComparison.OrdinalIgnoreCase)))
            return true;
        var title = issue.Title?.Trim() ?? "";
        return title.StartsWith(project.Title.Trim() + ":", StringComparison.OrdinalIgnoreCase);
    }

    static string Prefix(string projectTitle, string title)
    {
        var trimmed = title.Trim();
        var prefix = projectTitle.Trim() + ":";
        if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return trimmed;
        return projectTitle.Trim() + ": " + trimmed;
    }

    static WorkIssue ToIssue(IssueDto issue, WorkProjectId projectId) =>
        new(
            new WorkIssueId(issue.Number.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            projectId,
            issue.Title ?? "(untitled)",
            issue.Body,
            string.Equals(issue.State, "closed", StringComparison.OrdinalIgnoreCase) ? WorkIssueState.Closed : WorkIssueState.Open,
            issue.Labels.Select(label => label.Name ?? "").Where(name => name.Length > 0).ToArray(),
            issue.UpdatedAt ?? issue.CreatedAt);

    static string Message(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("message", out var message))
                return message.GetString() ?? "";
        }
        catch (JsonException)
        {
            return "";
        }

        return "";
    }

    sealed class IssueDto
    {
        public int Number { get; set; }

        public string? Title { get; set; }

        public string? Body { get; set; }

        public string? State { get; set; }

        public DateTimeOffset? UpdatedAt { get; set; }

        public DateTimeOffset? CreatedAt { get; set; }

        public JsonElement? PullRequest { get; set; }

        public List<LabelDto> Labels { get; set; } = [];
    }

    sealed class LabelDto
    {
        public string? Name { get; set; }
    }

    sealed class NoteDto
    {
        public long Id { get; set; }

        public string? Body { get; set; }

        public DateTimeOffset? CreatedAt { get; set; }
    }
}
