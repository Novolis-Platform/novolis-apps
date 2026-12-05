using System.Text.Json;
using System.Text.Json.Serialization;
using Novolis.Work;

namespace BooksWriterStudio.Services;

/// <summary>
/// Projects and work items kept in the library. GitHub is optional; this file is the tracker.
/// </summary>
internal sealed class LibraryWorkStore : IWorkIssueStore, IWorkProjectStore
{
    static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
    };

    readonly string _path;
    readonly object _gate = new();
    LedgerFile _file;

    LibraryWorkStore(string path, LedgerFile file)
    {
        _path = path;
        _file = file;
    }

    public static LibraryWorkStore Open(string libraryRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(libraryRoot);
        var directory = Path.Combine(libraryRoot, ".novolis", "writer-work");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "ledger.json");
        return new LibraryWorkStore(path, Read(path));
    }

    public WorkProject EnsureProject(string id, string title, string? description = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        lock (_gate)
        {
            var key = id.Trim();
            var existing = _file.Projects.FirstOrDefault(project =>
                string.Equals(project.Id, key, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                existing = new ProjectRecord { Id = key, Title = title.Trim(), Description = Blank(description) };
                _file.Projects.Add(existing);
                Save();
            }
            else if (!string.Equals(existing.Title, title.Trim(), StringComparison.Ordinal))
            {
                existing.Title = title.Trim();
                existing.Description = Blank(description) ?? existing.Description;
                Save();
            }

            return ToProject(existing);
        }
    }

    public Task<IReadOnlyList<WorkProject>> ListAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            IReadOnlyList<WorkProject> projects = _file.Projects
                .Select(ToProject)
                .OrderBy(project => project.Title, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            return Task.FromResult(projects);
        }
    }

    public Task<WorkProject?> GetAsync(WorkProjectId id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var record = FindProject(id.Value);
            return Task.FromResult(record is null ? null : ToProject(record));
        }
    }

    public Task<WorkProject> CreateAsync(
        string title,
        string? description = null,
        IReadOnlyList<string>? membershipLabels = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var id = UniqueProjectId(Slug(title));
            var record = new ProjectRecord { Id = id, Title = title.Trim(), Description = Blank(description) };
            _file.Projects.Add(record);
            Save();
            return Task.FromResult(ToProject(record));
        }
    }

    public Task<IReadOnlyList<WorkIssue>> ListByProjectAsync(
        WorkProjectId projectId,
        WorkIssueState? state = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            IReadOnlyList<WorkIssue> issues = _file.Items
                .Where(item => string.Equals(item.ProjectId, projectId.Value, StringComparison.OrdinalIgnoreCase))
                .Where(item => state is null || SameState(item, state.Value))
                .Select(ToIssue)
                .OrderByDescending(issue => issue.UpdatedAt)
                .ToArray();
            return Task.FromResult(issues);
        }
    }

    public Task<WorkIssue?> GetAsync(WorkIssueId id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
            return Task.FromResult(FindItem(id.Value) is { } item ? ToIssue(item) : null);
    }

    public Task<WorkIssue> CreateAsync(CreateWorkIssueRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (FindProject(request.ProjectId.Value) is null)
                throw new InvalidOperationException($"Project '{request.ProjectId.Value}' was not found.");
            var record = new ItemRecord
            {
                Id = NextItemId(),
                ProjectId = request.ProjectId.Value,
                Title = request.Title.Trim(),
                Body = Blank(request.Body),
                State = "open",
                UpdatedAt = DateTimeOffset.UtcNow,
            };
            _file.Items.Add(record);
            Save();
            return Task.FromResult(ToIssue(record));
        }
    }

    public Task<WorkIssue> SetStateAsync(WorkIssueId id, WorkIssueState state, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var record = RequireItem(id.Value);
            record.State = state == WorkIssueState.Closed ? "closed" : "open";
            record.UpdatedAt = DateTimeOffset.UtcNow;
            Save();
            return Task.FromResult(ToIssue(record));
        }
    }

    public Task<WorkIssue> SetLabelsAsync(WorkIssueId id, IReadOnlyList<string> labels, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var record = RequireItem(id.Value);
            record.Labels = labels.Where(label => !string.IsNullOrWhiteSpace(label)).Select(label => label.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            record.UpdatedAt = DateTimeOffset.UtcNow;
            Save();
            return Task.FromResult(ToIssue(record));
        }
    }

    public Task<WorkComment> AddCommentAsync(WorkIssueId id, string body, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(body);
        lock (_gate)
        {
            var record = RequireItem(id.Value);
            var note = new NoteRecord
            {
                Id = record.Id + "." + (record.Notes.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Body = body.Trim(),
                CreatedAt = DateTimeOffset.UtcNow,
            };
            record.Notes.Add(note);
            record.UpdatedAt = note.CreatedAt;
            Save();
            return Task.FromResult(new WorkComment(note.Id, note.Body, note.CreatedAt));
        }
    }

    public Task<IReadOnlyList<WorkComment>> ListCommentsAsync(WorkIssueId id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var record = FindItem(id.Value);
            IReadOnlyList<WorkComment> notes = record is null
                ? []
                : record.Notes.Select(note => new WorkComment(note.Id, note.Body, note.CreatedAt)).ToArray();
            return Task.FromResult(notes);
        }
    }

    string NextItemId()
    {
        var next = 1;
        foreach (var item in _file.Items)
        {
            if (int.TryParse(item.Id, out var number) && number >= next)
                next = number + 1;
        }

        return next.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    string UniqueProjectId(string slug)
    {
        var id = slug;
        var suffix = 2;
        while (FindProject(id) is not null)
        {
            id = slug + "-" + suffix.ToString(System.Globalization.CultureInfo.InvariantCulture);
            suffix++;
        }

        return id;
    }

    ProjectRecord? FindProject(string id) =>
        _file.Projects.FirstOrDefault(project => string.Equals(project.Id, id, StringComparison.OrdinalIgnoreCase));

    ItemRecord? FindItem(string id) =>
        _file.Items.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));

    ItemRecord RequireItem(string id) =>
        FindItem(id) ?? throw new InvalidOperationException($"Work item '{id}' was not found.");

    void Save()
    {
        var json = JsonSerializer.Serialize(_file, JsonOptions);
        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, json);
        File.Move(temporary, _path, overwrite: true);
    }

    static LedgerFile Read(string path)
    {
        if (!File.Exists(path))
            return new LedgerFile();
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<LedgerFile>(json, JsonOptions) ?? new LedgerFile();
    }

    static WorkProject ToProject(ProjectRecord record) =>
        new(new WorkProjectId(record.Id), record.Title, record.Description);

    static WorkIssue ToIssue(ItemRecord record) =>
        new(
            new WorkIssueId(record.Id),
            new WorkProjectId(record.ProjectId),
            record.Title,
            record.Body,
            string.Equals(record.State, "closed", StringComparison.OrdinalIgnoreCase) ? WorkIssueState.Closed : WorkIssueState.Open,
            record.Labels,
            record.UpdatedAt);

    static bool SameState(ItemRecord record, WorkIssueState state) =>
        string.Equals(record.State, "closed", StringComparison.OrdinalIgnoreCase) == (state == WorkIssueState.Closed);

    static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    static string Slug(string title)
    {
        var chars = title.Trim().ToLowerInvariant().Select(character => char.IsLetterOrDigit(character) ? character : '-').ToArray();
        var slug = new string(chars);
        while (slug.Contains("--", StringComparison.Ordinal))
            slug = slug.Replace("--", "-", StringComparison.Ordinal);
        slug = slug.Trim('-');
        return string.IsNullOrWhiteSpace(slug) ? Guid.NewGuid().ToString("N")[..8] : slug;
    }

    sealed class LedgerFile
    {
        public List<ProjectRecord> Projects { get; set; } = [];

        public List<ItemRecord> Items { get; set; } = [];
    }

    sealed class ProjectRecord
    {
        public string Id { get; set; } = "";

        public string Title { get; set; } = "";

        public string? Description { get; set; }
    }

    sealed class ItemRecord
    {
        public string Id { get; set; } = "";

        public string ProjectId { get; set; } = "";

        public string Title { get; set; } = "";

        public string? Body { get; set; }

        public string State { get; set; } = "open";

        public List<string> Labels { get; set; } = [];

        public DateTimeOffset UpdatedAt { get; set; }

        public List<NoteRecord> Notes { get; set; } = [];
    }

    sealed class NoteRecord
    {
        public string Id { get; set; } = "";

        public string Body { get; set; } = "";

        public DateTimeOffset CreatedAt { get; set; }
    }
}
