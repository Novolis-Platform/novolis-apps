using Novolis.Manuscript;

namespace BooksWriterStudio.Services;

internal sealed record WriterStartup(string? Folder);

/// <summary>Opens the catalog and restores book selection from the workspace settings.</summary>
internal sealed class WriterLibrary(WriterSession session, WriterSettingsStore settings, WriterStartup startup)
{
    public LibrarySelection.Decision Location { get; private set; }
    public string StartupFolder => startup.Folder ?? settings.Settings.RepoRoot
        ?? settings.Settings.ContentRoot ?? Environment.CurrentDirectory;

    public bool Open(string path, bool restoreSelection)
    {
        var saved = settings.Settings;
        var repo = LibrarySelection.FindRepo(path);
        Location = LibrarySelection.Decide(repo, saved.ManuscriptFolder, saved.ManuscriptFolderIsAutomatic);
        saved.RepoRoot = repo;
        saved.ManuscriptFolder = Location.ManuscriptFolder;
        saved.ManuscriptFolderIsAutomatic = Location.AutomaticSrc;
        settings.Save();
        if (Location.ManuscriptFolder is not { } folder
            || !ManuscriptWorkspace.TryOpen(LibrarySelection.WorkspaceRoot(repo, folder), out var workspace)
            || workspace is null)
            return false;

        session.OpenWorkspace(workspace);
        saved.ContentRoot = workspace.ContentRoot;
        settings.LoadWorkspaceOverlay(workspace.ContentRoot);
        settings.Save();
        if (restoreSelection && saved.LastBookId is { } id)
            SelectBook(saved.LastSeriesId, id);
        return true;
    }

    public BookInfo? SelectBook(string? seriesId, string bookId)
    {
        var series = session.Series.FirstOrDefault(s => SameId(s.Id, seriesId));
        if (seriesId is not null && series is null)
            return null;
        var book = (series?.Books ?? session.StandaloneBooks).FirstOrDefault(b => SameId(b.Id, bookId));
        if (book is null)
            return null;
        if (series is null)
            session.SelectStandaloneBook(book);
        else
        {
            session.SelectSeries(series);
            session.SelectBook(book);
        }

        settings.Settings.LastSeriesId = series?.Id;
        settings.Settings.LastBookId = book.Id;
        return book;
    }

    public ChapterInfo? PreferredChapter => session.SelectedBook?.Chapters.FirstOrDefault(ch =>
        SameId(ch.Id, settings.Settings.LastChapterId)) ?? session.SelectedChapter;

    static bool SameId(string a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
