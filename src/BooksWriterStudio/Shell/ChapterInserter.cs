using BooksWriterStudio.Services;
using BooksWriterStudio.Ui;

namespace BooksWriterStudio.Shell;

internal sealed class ChapterInserter
{
    readonly WriterShell _shell;
    bool _inserting;

    public ChapterInserter(WriterShell shell) => _shell = shell;

    public async Task InsertAsync(string path, bool before)
    {
        var anchor = _shell.Session.SelectedBook?.Chapters.FirstOrDefault(c => c.FilePath == path);
        if (_inserting || anchor is null || !ChapterInsertionService.IsNumberedChapter(anchor))
            return;

        _inserting = true;
        var watcherStopped = false;
        try
        {
            var title = await PromptDialog.AskAsync(
                _shell.Window,
                $"Add chapter {(before ? "before" : "after")} “{anchor.Title}”",
                "Chapter name",
                confirm: "Add chapter");
            if (title is null || !await _shell.Editor.SaveIfNeededAsync())
                return;

            _shell.Session.FileWatcher.Stop();
            watcherStopped = true;
            var (inserted, renames, warning) = _shell.InsertionService.Insert(path, before, title);
            _shell.Packet.Remap(renames);
            _shell.View.Room = EditorRoom.Draft;
            _shell.View.JourneyFact = "";
            _shell.Pages.DismissOverlays();
            await _shell.Editor.LoadAsync(inserted, skipSavePrompt: true);
            watcherStopped = false;
            _shell.Settings.Save();
            if (warning is not null)
                _shell.Feedback.FlashWarning(warning);
            else
                _shell.Feedback.Flash($"Added “{title}”. Chapters renumbered.");
        }
        catch (Exception ex)
        {
            _shell.Feedback.FlashError(ex.Message);
        }
        finally
        {
            if (watcherStopped && _shell.Session.SelectedChapter is { } current && File.Exists(current.FilePath))
                _shell.Session.FileWatcher.Watch(current.FilePath);
            _inserting = false;
        }
    }
}
