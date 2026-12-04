using BooksWriterStudio.Services;
using BooksWriterStudio.Ui;

namespace BooksWriterStudio;

internal sealed partial class MainWindow
{
    bool _insertingChapter;

    async Task InsertChapterAsync(string path, bool before)
    {
        var anchor = _session.SelectedBook?.Chapters.FirstOrDefault(c => c.FilePath == path);
        if (_insertingChapter || anchor is null || !ChapterInsertionService.IsNumberedChapter(anchor))
            return;

        _insertingChapter = true;
        var watcherStopped = false;
        try
        {
            var title = await PromptDialog.AskAsync(this,
                $"Add chapter {(before ? "before" : "after")} “{anchor.Title}”", "Chapter name", confirm: "Add chapter");
            if (title is null || !await SaveCurrentIfNeededAsync())
                return;

            _session.FileWatcher.Stop();
            watcherStopped = true;
            var (inserted, renames, warning) = _chapterInsertion.Insert(path, before, title);
            ChapterInsertionService.RemapChapterIds(_packetChapterIds, renames);
            _previewOpen = false;
            _refsOpen = false;
            DismissFlags();
            await LoadChapterAsync(inserted, skipSavePrompt: true);
            watcherStopped = false;
            _settings.Save();
            if (warning is not null)
                _feedback.FlashWarning(warning);
            else
                _feedback.Flash($"Added “{title}”. Chapters renumbered.");
        }
        catch (Exception ex)
        {
            _feedback.FlashError(ex.Message);
        }
        finally
        {
            if (watcherStopped && _session.SelectedChapter is { } current && File.Exists(current.FilePath))
                _session.FileWatcher.Watch(current.FilePath);
            _insertingChapter = false;
        }
    }
}
