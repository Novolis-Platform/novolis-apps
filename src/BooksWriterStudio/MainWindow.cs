using Avalonia.Controls;
using BooksWriterStudio.Services;
using BooksWriterStudio.Ui;
using Novolis.Avalonia.Studio;

namespace BooksWriterStudio;

internal sealed partial class MainWindow : Window
{
    readonly WriterSession _session;
    readonly WriterSettingsStore _settings;
    readonly WriterLibrary _library;
    readonly BookContent _content;
    readonly WriterSpeech _speech;
    readonly BookChanges _changes;
    readonly ChapterInsertionService _chapterInsertion;
    readonly StudioSurface _surface = new();
    readonly StudioFeedback _feedback;

    public MainWindow(WriterSession session, WriterSettingsStore settings, WriterLibrary library,
        BookContent content, WriterSpeech speech, BookChanges changes, ChapterInsertionService chapterInsertion)
    {
        _session = session;
        _settings = settings;
        _library = library;
        _content = content;
        _speech = speech;
        _changes = changes;
        _chapterInsertion = chapterInsertion;

        Title = "Books Writer Studio";
        Width = 1480;
        Height = 920;
        var chrome = StudioChrome.Create();
        _feedback = chrome.CreateFeedback();
        Content = new Grid
        {
            Children =
            {
                StudioWorkspace.CreateViewportStack(_surface, chrome.FlashLine, chrome.StatusLine),
                chrome.BusyOverlay,
            },
        };

        WireLibrary();
        WireEditor();
        WirePage();
        WireReading();
        WirePacket();
        WirePush();
        KeyDown += OnKeyDown;
        Opened += OnOpened;
        Closing += OnClosing;
        Closed += (_, _) =>
        {
            _session.FileWatcher.FileChanged -= OnExternalFileChanged;
            _session.FileWatcher.Stop();
            _autosaveTimer.Stop();
            _refsTimer.Stop();
            _statusRequest++;
        };
    }

    async void OnOpened(object? sender, EventArgs e)
    {
        _settings.Load();
        RestoreEditorView();
        _content.LoadDictionary(_settings.Settings.CustomDictionaryPath);
        try { await _speech.InitializeAsync(); }
        catch (Exception ex) { _feedback.FlashError(ex.Message); }
        await OpenLibraryRootAsync(_library.StartupFolder, enterLastBook: true);
    }

    void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        TryAutosave();
        _settings.Save();
        if (_session.Workspace is { } workspace)
            _settings.SaveWorkspaceOverlay(workspace.ContentRoot);
    }
}
