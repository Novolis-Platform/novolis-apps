using Avalonia;
using Avalonia.Layout;
using Avalonia.Threading;
using BooksWriterStudio.Services;
using BooksWriterStudio.Ui;
using Novolis.Avalonia.Controls;
using Novolis.Avalonia.Markdown;
using Novolis.Manuscript;

namespace BooksWriterStudio.Shell;

internal sealed class ChapterEditor
{
    readonly WriterShell _shell;
    readonly DispatcherTimer _autosave = new() { Interval = TimeSpan.FromSeconds(4) };
    bool _suppress;
    bool _handlingExternalChange;

    public ChapterEditor(WriterShell shell)
    {
        _shell = shell;
        Control = new MarkdownSourceEditor
        {
            HighlightingProfile = MarkdownSourceHighlightingProfile.BookAuthoring,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            ShowLineNumbers = false,
            HighlightCurrentLine = false,
            BorderThickness = new Thickness(0),
            PageSurface = true,
        };
    }

    public MarkdownSourceEditor Control { get; }

    public void Wire()
    {
        Control.TextChanged += (_, _) => OnTextChanged();
        Control.CaretMoved += (_, _) => _shell.Reading.Schedule();
        _shell.Session.FileWatcher.FileChanged += OnExternalFileChanged;
        _autosave.Tick += (_, _) =>
        {
            _autosave.Stop();
            Autosave();
        };
        _shell.Surface.SaveRequested += (_, _) => TrySave();
        _shell.Surface.EditorViewChanged += (_, _) =>
        {
            ApplyView();
            _shell.Settings.Settings.ShowLineNumbers = _shell.Surface.ShowLineNumbers;
            _shell.Settings.Settings.HighlightCurrentLine = _shell.Surface.HighlightCurrentLine;
            _shell.Settings.Save();
        };
    }

    public void RestoreView()
    {
        _shell.Surface.RestoreEditorView(_shell.Settings.Settings.ShowLineNumbers, _shell.Settings.Settings.HighlightCurrentLine);
        Control.BaseFontSize = _shell.Settings.Settings.EditorFontSize;
        Control.ZoomScale = _shell.Settings.Settings.EditorZoom;
        ApplyView();
    }

    public void ApplyView()
    {
        Control.ShowLineNumbers = _shell.Surface.ShowLineNumbers;
        Control.HighlightCurrentLine = _shell.Surface.HighlightCurrentLine;
    }

    public async Task LoadAsync(ChapterInfo chapter, bool skipSavePrompt, bool returnToDraft = true)
    {
        if (!skipSavePrompt && _shell.Session.IsDirty && !await SaveIfNeededAsync())
            return;

        var diskText = File.ReadAllText(chapter.FilePath);
        _autosave.Stop();
        var source = diskText;
        if (_shell.Session.GetRecovery(chapter.FilePath, diskText) is { } recovery
            && !string.Equals(recovery.Content, diskText, StringComparison.Ordinal))
        {
            var choice = await ChoiceDialog.ShowAsync(
                _shell.Window,
                "Recovery available",
                "A recovery snapshot differs from the file on disk.",
                $"{Path.GetFileName(chapter.FilePath)} · {recovery.TimestampUtc:g} UTC",
                [
                    new ChoiceOption("restore", "Restore recovery"),
                    new ChoiceOption("discard", "Discard recovery"),
                    new ChoiceOption("keep", "Keep file", IsDefault: true, IsCancel: true),
                ]);
            if (choice == "restore")
                source = recovery.Content;
            else if (choice == "discard")
                _shell.Session.ClearRecovery(chapter.FilePath);
        }

        if (returnToDraft)
        {
            _shell.View.Room = EditorRoom.Draft;
            _shell.View.JourneyFact = "";
            _shell.Reading.ClearReading();
        }
        _shell.Session.FileWatcher.Stop();
        _shell.Session.SelectChapter(chapter);
        _shell.Settings.Settings.LastChapterId = chapter.Id;
        LoadSource(diskText, source);
        ChapterReferences.EnsureStubs(_shell.Session, _shell.Content.Metadata, _shell.Content.InfoBox);
        _shell.Session.FileWatcher.Watch(chapter.FilePath);
        _shell.Pages.Show();
        _shell.Push.Refresh();
        if (_shell.View.Room == EditorRoom.Draft)
            Control.FocusEditor();
    }

    public async Task<bool> SaveIfNeededAsync()
    {
        if (!_shell.Session.IsDirty)
            return true;

        var choice = await ChoiceDialog.ShowAsync(
            _shell.Window,
            "Unsaved changes",
            "Save changes before switching chapters?",
            _shell.Session.SelectedChapter?.FilePath,
            [
                new ChoiceOption("save", "Save", IsDefault: true),
                new ChoiceOption("discard", "Discard"),
                new ChoiceOption("cancel", "Cancel", IsCancel: true),
            ]);
        if (choice is not ("discard" or "save"))
            return false;
        if (choice == "discard")
        {
            _autosave.Stop();
            if (_shell.Session.SelectedChapter is { } chapter)
                _shell.Session.ClearRecovery(chapter.FilePath);
            return true;
        }

        return TrySave();
    }

    public bool TrySave()
    {
        if (_shell.Session.SelectedChapter is null)
        {
            _shell.Feedback.FlashWarning("No chapter selected.");
            return false;
        }

        try
        {
            _shell.Session.SaveCurrent();
            _autosave.Stop();
            UpdateStatus();
            _shell.Push.Refresh();
            _shell.Feedback.Flash("Saved.");
            return true;
        }
        catch (Exception ex)
        {
            _shell.Feedback.FlashError(ex.Message);
            return false;
        }
    }

    public void OnTextChanged()
    {
        if (_suppress)
            return;
        _shell.Content.UpdateSource(Control.Text ?? string.Empty);
        UpdateStatus();
        _autosave.Stop();
        _autosave.Start();
    }

    public void Autosave()
    {
        if (!_shell.Session.IsDirty || _shell.Session.SelectedChapter is null || _shell.Session.RecoveryStore is null)
            return;
        _shell.Session.RecoveryStore.WriteSnapshot(_shell.Session.SelectedChapter.FilePath, _shell.Session.EditorText);
    }

    public async void OnExternalFileChanged(string path)
    {
        if (_handlingExternalChange || _shell.Session.SelectedChapter?.FilePath != path)
            return;

        await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            if (_handlingExternalChange || _shell.Session.SelectedChapter?.FilePath != path)
                return;

            _handlingExternalChange = true;
            try
            {
                if (File.Exists(path) && File.ReadAllText(path) == _shell.Session.LoadedSnapshot)
                    return;
                var choice = await ChoiceDialog.ShowAsync(
                    _shell.Window,
                    "External change",
                    "The file changed on disk while you were editing.",
                    Path.GetFileName(path),
                    [
                        new ChoiceOption("keep", "Keep local", IsDefault: true),
                        new ChoiceOption("reload", "Reload disk"),
                        new ChoiceOption("compare", "Compare later", IsCancel: true),
                    ]);
                if (choice == "reload")
                {
                    var text = File.ReadAllText(path);
                    LoadSource(text, text);
                    _shell.Session.ClearRecovery(path);
                    _shell.Pages.Show();
                    _shell.Feedback.Flash("Reloaded from disk.");
                }
            }
            finally
            {
                _handlingExternalChange = false;
            }
        });
    }

    public void LoadSource(string diskText, string source)
    {
        _suppress = true;
        try
        {
            _shell.Session.LoadChapterText(diskText);
            Control.Text = source;
            _shell.Content.UpdateSource(source);
        }
        finally
        {
            _suppress = false;
        }
    }

    public void UpdateStatus()
    {
        if (_shell.View.Room == EditorRoom.Journey && !string.IsNullOrWhiteSpace(_shell.View.JourneyFact))
        {
            _shell.Feedback.SetStatus(_shell.View.JourneyFact);
            _shell.Surface.UpdatePageStatus(_shell.Session.IsDirty, _shell.View.CanPush);
            return;
        }

        var chapterLabel = _shell.Session.SelectedChapter?.Title ?? "Chapter";
        var text = $"{chapterLabel} · {_shell.Content.ChapterWords} words · book {_shell.Content.BookWords} words";
        if (_shell.Session.IsDirty)
            text += " · unsaved";
        else if (_shell.View.CanPush)
            text += " · not pushed";
        if (_shell.Content.Issues.Count > 0)
            text += $" · {_shell.Content.Issues[0]}";
        _shell.Feedback.SetStatus(text);
        _shell.Surface.UpdatePageStatus(_shell.Session.IsDirty, _shell.View.CanPush);
    }

    public void StopAutosave() => _autosave.Stop();
}
