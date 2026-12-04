using Novolis.Manuscript;
using Novolis.Manuscript.IO;

namespace BooksWriterStudio.Services;

/// <summary>Inserts in the selected book's catalog order and restores path-based Studio state.</summary>
internal sealed class ChapterInsertionService(WriterSession session)
{
    public static bool IsNumberedChapter(ChapterInfo chapter) =>
        chapter.Kind == ChapterKind.Chapter
        && !chapter.Id.Equals("frontmatter", StringComparison.OrdinalIgnoreCase)
        && !chapter.Id.EndsWith("-frontmatter", StringComparison.OrdinalIgnoreCase);

    public (ChapterInfo Chapter, IReadOnlyDictionary<string, string> RenamedPaths, string? RecoveryWarning) Insert(
        string anchorPath, bool before, string title)
    {
        var workspace = session.Workspace ?? throw new InvalidOperationException("Open a workspace first.");
        var selected = session.SelectedBook ?? throw new InvalidOperationException("Enter a book first.");
        var book = ManuscriptCatalog.LoadBookDirectory(selected.DirectoryPath, selected.SeriesId, workspace.IsProtocolLayout);
        var paths = book.Chapters.Where(IsNumberedChapter).Select(c => c.FilePath).ToArray();
        if (!paths.Contains(anchorPath, StringComparer.Ordinal))
            throw new InvalidOperationException("The selected chapter is no longer in this book.");

        var recovery = CaptureRecovery(paths);
        var result = ChapterInsertion.Insert(paths, anchorPath, before, title);
        string? warning = null;
        try { MoveRecovery(recovery, result.RenamedPaths); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            warning = $"Chapter added. Recovery drafts were retained but could not all be moved: {ex.Message}";
        }
        var refreshed = session.ReloadBook(book.DirectoryPath);
        return (refreshed.Chapters.Single(c => c.FilePath == result.InsertedPath), result.RenamedPaths, warning);
    }

    public static void RemapChapterIds(HashSet<string> selection, IReadOnlyDictionary<string, string> renamedPaths)
    {
        var ids = renamedPaths.ToDictionary(pair => Path.GetFileNameWithoutExtension(pair.Key)!,
            pair => Path.GetFileNameWithoutExtension(pair.Value)!, selection.Comparer);
        var remapped = selection.Select(id => ids.GetValueOrDefault(id, id)).ToArray();
        selection.Clear();
        selection.UnionWith(remapped);
    }

    Dictionary<string, string> CaptureRecovery(string[] paths)
    {
        var recovery = new Dictionary<string, string>();
        foreach (var path in paths)
        {
            var disk = File.ReadAllText(path);
            if (session.GetRecovery(path, disk) is { } snapshot && snapshot.Content != disk)
                recovery.Add(path, snapshot.Content);
        }

        return recovery;
    }

    void MoveRecovery(Dictionary<string, string> recovery, IReadOnlyDictionary<string, string> moved)
    {
        // Record all incoming drafts before clearing outgoing keys: numbered-only
        // filenames can be both the source of one move and the target of another.
        var written = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (oldPath, newPath) in moved)
            if (recovery.TryGetValue(oldPath, out var draft))
            {
                session.RecoveryStore!.WriteSnapshot(newPath, draft);
                written.Add(newPath);
            }
        foreach (var (oldPath, _) in moved)
            if (!written.Contains(oldPath))
                session.ClearRecovery(oldPath);
    }
}
