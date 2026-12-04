using Avalonia;
using Avalonia.Layout;
using Avalonia.Threading;
using Novolis.Avalonia.Controls;
using Novolis.Avalonia.Markdown;
using Novolis.Manuscript;

namespace BooksWriterStudio;

internal sealed partial class MainWindow
{
    readonly MarkdownSourceEditor _editor = new()
    {
        HighlightingProfile = MarkdownSourceHighlightingProfile.BookAuthoring,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch,
        ShowLineNumbers = false,
        HighlightCurrentLine = false,
        BorderThickness = new Thickness(0),
        PageSurface = true,
    };
    readonly DispatcherTimer _autosaveTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    bool _suppressEditorSync;
    bool _handlingExternalChange;

    void WireEditor()
    {
        _editor.TextChanged += OnEditorTextChanged;
        _editor.CaretMoved += (_, _) => ScheduleReferences();
        _session.FileWatcher.FileChanged += OnExternalFileChanged;
        _autosaveTimer.Tick += (_, _) =>
        {
            _autosaveTimer.Stop();
            TryAutosave();
        };
        _surface.SaveRequested += (_, _) => TrySaveCurrent();
        _surface.EditorViewChanged += (_, _) =>
        {
            ApplyEditorView();
            _settings.Settings.ShowLineNumbers = _surface.ShowLineNumbers;
            _settings.Settings.HighlightCurrentLine = _surface.HighlightCurrentLine;
            _settings.Save();
        };
    }

    void RestoreEditorView()
    {
        _surface.RestoreEditorView(_settings.Settings.ShowLineNumbers, _settings.Settings.HighlightCurrentLine);
        _editor.BaseFontSize = _settings.Settings.EditorFontSize;
        _editor.ZoomScale = _settings.Settings.EditorZoom;
        ApplyEditorView();
    }

    void ApplyEditorView()
    {
        _editor.ShowLineNumbers = _surface.ShowLineNumbers;
        _editor.HighlightCurrentLine = _surface.HighlightCurrentLine;
    }

    async Task LoadChapterAsync(ChapterInfo chapter, bool skipSavePrompt)
    {
        if (!skipSavePrompt && _session.IsDirty)
        {
            if (!await SaveCurrentIfNeededAsync())
                return;
        }

        var diskText = File.ReadAllText(chapter.FilePath);
        _autosaveTimer.Stop();
        var source = diskText;
        if (_session.GetRecovery(chapter.FilePath, diskText) is { } recovery
            && !string.Equals(recovery.Content, diskText, StringComparison.Ordinal))
        {
            var choice = await ChoiceDialog.ShowAsync(
                this,
                "Recovery available",
                "A recovery snapshot differs from the file on disk.",
                $"{Path.GetFileName(chapter.FilePath)} · {recovery.TimestampUtc:g} UTC",
                [
                    new ChoiceOption("restore", "Restore recovery"),
                    new ChoiceOption("discard", "Discard recovery"),
                    new ChoiceOption("keep", "Keep file", IsDefault: true, IsCancel: true),
                ]);

            if (choice == "restore")
            {
                source = recovery.Content;
            }
            else if (choice == "discard")
            {
                _session.ClearRecovery(chapter.FilePath);
            }
        }

        _session.FileWatcher.Stop();
        _session.SelectChapter(chapter);
        _settings.Settings.LastChapterId = chapter.Id;
        LoadEditorSource(diskText, source);

        _session.FileWatcher.Watch(chapter.FilePath);
        ShowPage();
        RefreshPushAvailability();
        _editor.FocusEditor();
    }

    async Task<bool> SaveCurrentIfNeededAsync()
    {
        if (!_session.IsDirty)
            return true;

        var choice = await ChoiceDialog.ShowAsync(
            this,
            "Unsaved changes",
            "Save changes before switching chapters?",
            _session.SelectedChapter?.FilePath,
            [
                new ChoiceOption("save", "Save", IsDefault: true),
                new ChoiceOption("discard", "Discard"),
                new ChoiceOption("cancel", "Cancel", IsCancel: true),
            ]);

        if (choice is not ("discard" or "save"))
            return false;
        if (choice == "discard")
        {
            _autosaveTimer.Stop();
            if (_session.SelectedChapter is { } chapter)
                _session.ClearRecovery(chapter.FilePath);
            return true;
        }

        return TrySaveCurrent();
    }

    bool TrySaveCurrent()
    {
        if (_session.SelectedChapter is null)
        {
            _feedback.FlashWarning("No chapter selected.");
            return false;
        }

        try
        {
            _session.SaveCurrent();
            _autosaveTimer.Stop();
            UpdateStatus();
            RefreshPushAvailability();
            _feedback.Flash("Saved.");
            return true;
        }
        catch (Exception ex)
        {
            _feedback.FlashError(ex.Message);
            return false;
        }
    }

    void OnEditorTextChanged(object? sender, EventArgs e)
    {
        if (_suppressEditorSync)
            return;

        _content.UpdateSource(_editor.Text ?? string.Empty);
        UpdateStatus();
        _autosaveTimer.Stop();
        _autosaveTimer.Start();
    }

    void TryAutosave()
    {
        if (!_session.IsDirty || _session.SelectedChapter is null || _session.RecoveryStore is null)
            return;

        _session.RecoveryStore.WriteSnapshot(_session.SelectedChapter.FilePath, _session.EditorText);
    }

    async void OnExternalFileChanged(string path)
    {
        if (_handlingExternalChange || _session.SelectedChapter?.FilePath != path)
            return;

        await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            if (_handlingExternalChange || _session.SelectedChapter?.FilePath != path)
                return;

            _handlingExternalChange = true;
            try
            {
                if (File.Exists(path) && File.ReadAllText(path) == _session.LoadedSnapshot)
                    return;
                var choice = await ChoiceDialog.ShowAsync(
                    this,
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
                    LoadEditorSource(text, text);
                    _session.ClearRecovery(path);
                    ShowPage();
                    _feedback.Flash("Reloaded from disk.");
                }
            }
            finally
            {
                _handlingExternalChange = false;
            }
        });
    }

    void LoadEditorSource(string diskText, string source)
    {
        _suppressEditorSync = true;
        try
        {
            _session.LoadChapterText(diskText);
            _editor.Text = source;
            _content.UpdateSource(source);
        }
        finally
        {
            _suppressEditorSync = false;
        }
    }

    void UpdateStatus()
    {
        var chapterLabel = _session.SelectedChapter?.Title ?? "Chapter";
        var text = $"{chapterLabel} · {_content.ChapterWords} words · book {_content.BookWords} words";
        if (_session.IsDirty)
            text += " · unsaved";
        else if (_canPush)
            text += " · not pushed";
        if (_content.Issues.Count > 0)
            text += $" · {_content.Issues[0]}";
        _feedback.SetStatus(text);
        _surface.UpdatePageStatus(_session.IsDirty, _canPush);
    }
}
