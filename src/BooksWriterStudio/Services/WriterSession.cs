using Novolis.IO.Recovery;
using Novolis.IO.Watching;
using Novolis.Manuscript;
using ChapterSourceValidation = Novolis.Manuscript.Protocol.ChapterSourceValidation;

namespace BooksWriterStudio.Services;

internal sealed class WriterSession : IDisposable
{
    readonly HashSet<string> _dirtyPaths = new(StringComparer.OrdinalIgnoreCase);

    public ManuscriptWorkspace? Workspace { get; private set; }
    public IReadOnlyList<SeriesInfo> Series { get; private set; } = [];
    public IReadOnlyList<BookInfo> StandaloneBooks { get; private set; } = [];
    public SeriesInfo? SelectedSeries { get; private set; }
    public BookInfo? SelectedBook { get; private set; }
    public ChapterInfo? SelectedChapter { get; private set; }

    public string EditorText { get; set; } = string.Empty;
    public string LoadedSnapshot { get; private set; } = string.Empty;

    public ContentRecoveryStore? RecoveryStore { get; private set; }
    ContentRecoveryStore? _legacyRecovery;
    public DebouncedFileWatcher FileWatcher { get; } = new(400);

    public bool IsDirty =>
        SelectedChapter is not null
        && !string.Equals(EditorText, LoadedSnapshot, StringComparison.Ordinal);

    public bool IsChapterDirty(string filePath) => _dirtyPaths.Contains(filePath);

    public void OpenWorkspace(ManuscriptWorkspace workspace)
    {
        Workspace = workspace;
        Series = workspace.Catalog.Load(workspace.ContentRoot);
        StandaloneBooks = workspace.Catalog.LoadStandaloneBooks(workspace.ContentRoot);
        _legacyRecovery = new ContentRecoveryStore(Path.Combine(workspace.ContentRoot, ".writer", "recovery"));
        RecoveryStore = new ContentRecoveryStore(Path.Combine(workspace.ContentRoot, ".writer", "recovery-source"));
        SelectedSeries = null;
        SelectedBook = null;
        SelectedChapter = null;
        EditorText = string.Empty;
        LoadedSnapshot = string.Empty;
        _dirtyPaths.Clear();
        FileWatcher.Stop();
    }

    public void SelectSeries(SeriesInfo? series)
    {
        SelectedSeries = series;
        SelectedBook = series?.Books.FirstOrDefault();
        SelectedChapter = SelectedBook?.Chapters.FirstOrDefault();
    }

    public void SelectStandaloneBook(BookInfo book)
    {
        SelectedSeries = null;
        SelectedBook = book;
        SelectedChapter = book.Chapters.FirstOrDefault();
    }

    public void SelectBook(BookInfo? book)
    {
        SelectedBook = book;
        SelectedChapter = book?.Chapters.FirstOrDefault();
    }

    public BookInfo ReloadBook(string directory)
    {
        var workspace = Workspace ?? throw new InvalidOperationException("No workspace is open.");
        var seriesBooks = workspace.Catalog.Load(workspace.ContentRoot);
        var standaloneBooks = workspace.Catalog.LoadStandaloneBooks(workspace.ContentRoot);
        var series = seriesBooks.FirstOrDefault(s => s.Books.Any(b => b.DirectoryPath == directory));
        var book = (series?.Books ?? standaloneBooks).Single(b => b.DirectoryPath == directory);
        Series = seriesBooks;
        StandaloneBooks = standaloneBooks;
        SelectedSeries = series;
        SelectedBook = book;
        return book;
    }

    public void SelectChapter(ChapterInfo chapter)
    {
        SelectedChapter = chapter;
    }

    public void LoadChapterText(string text)
    {
        EditorText = text;
        LoadedSnapshot = text;
        if (SelectedChapter is not null)
            _dirtyPaths.Remove(SelectedChapter.FilePath);
    }

    public void MarkDirty()
    {
        if (SelectedChapter is null)
            return;

        if (IsDirty)
            _dirtyPaths.Add(SelectedChapter.FilePath);
        else
            _dirtyPaths.Remove(SelectedChapter.FilePath);
    }

    public (string Content, DateTime TimestampUtc)? GetRecovery(string path, string disk)
    {
        var source = RecoveryStore?.GetLatest(path);
        if (source is not null)
            return (source.Content, source.TimestampUtc);
        var old = _legacyRecovery?.GetLatest(path);
        return old is null ? null : (ChapterDraft.RestoreLegacySnapshot(disk, old.Content), old.TimestampUtc);
    }

    public void ClearRecovery(string path)
    {
        _legacyRecovery?.Clear(path);
        RecoveryStore?.Clear(path);
    }

    public void SaveCurrent()
    {
        if (SelectedChapter is null)
            throw new InvalidOperationException("No chapter selected.");

        var issues = ChapterSourceValidation.Validate(EditorText);
        if (issues.Count != 0)
            throw new InvalidDataException(issues[0]);
        var sourcePath = SelectedChapter.FilePath;
        var path = File.ResolveLinkTarget(sourcePath, returnFinalTarget: true)?.FullName ?? sourcePath;
        if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0)
            throw new UnauthorizedAccessException($"Chapter is read-only: {sourcePath}");
        // Preserve the file's encoding (including a BOM if present) and leave
        // the original intact if writing the replacement fails.
        using var reader = new StreamReader(path, new System.Text.UTF8Encoding(false), detectEncodingFromByteOrderMarks: true);
        _ = reader.Peek();
        var encoding = reader.CurrentEncoding;
        reader.Close();
        var temp = path + $".{Guid.NewGuid():N}.tmp";
        try
        {
            File.Copy(path, temp);
            File.WriteAllText(temp, EditorText, encoding);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
        LoadChapterText(EditorText);
        ClearRecovery(sourcePath);
    }

    public string WriterRoot =>
        Workspace?.ContentRoot ?? Environment.CurrentDirectory;

    public string PrintSettingsPath =>
        Path.Combine(WriterRoot, ".writer", "print-settings.json");

    public string VoiceMapPath
    {
        get
        {
            var writerMap = Path.Combine(WriterRoot, ".writer", "voice-map.yaml");
            if (File.Exists(writerMap))
                return writerMap;

            var toolsMap = Path.Combine(WriterRoot, "tools", "audio", "voice-map.yaml");
            return File.Exists(toolsMap) ? toolsMap : writerMap;
        }
    }

    public void Dispose() => FileWatcher.Dispose();
}
