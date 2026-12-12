using Avalonia.Controls;
using BooksWriterStudio.Services;
using BooksWriterStudio.Ui;
using Novolis.Avalonia.Studio;

namespace BooksWriterStudio.Shell;

/// <summary>Studio interactions. The window only hosts this.</summary>
internal sealed class WriterShell
{
    public WriterShell(
        WriterSession session,
        WriterSettingsStore settings,
        WriterLibrary books,
        BookContent content,
        WriterSpeech speech,
        BookChanges changes,
        ChapterInsertionService insertion,
        BookWork work)
    {
        Session = session;
        Settings = settings;
        Books = books;
        Content = content;
        Speech = speech;
        Changes = changes;
        InsertionService = insertion;
        WorkItems = work;
        Surface = new StudioSurface();
        View = new StudioViewState();
        Editor = new ChapterEditor(this);
        Library = new LibraryScreen(this);
        Pages = new PagePresenter(this);
        Reading = new ReadingScreen(this);
        Packet = new PacketScreen(this);
        Push = new PushScreen(this);
        Work = new WorkScreen(this);
        Pdf = new PdfDocuments(this);
        Cartography = new CartographyScreen(this);
        Insertion = new ChapterInserter(this);
        Keys = new StudioKeys(this);
    }

    public Window Window { get; private set; } = null!;
    public StudioSurface Surface { get; }
    public StudioFeedback Feedback { get; private set; } = null!;
    public StudioViewState View { get; }
    public WriterSession Session { get; }
    public WriterSettingsStore Settings { get; }
    public WriterLibrary Books { get; }
    public BookContent Content { get; }
    public WriterSpeech Speech { get; }
    public BookChanges Changes { get; }
    public ChapterInsertionService InsertionService { get; }
    public BookWork WorkItems { get; }
    public ChapterEditor Editor { get; }
    public LibraryScreen Library { get; }
    public PagePresenter Pages { get; }
    public ReadingScreen Reading { get; }
    public PacketScreen Packet { get; }
    public PushScreen Push { get; }
    public WorkScreen Work { get; }
    public PdfDocuments Pdf { get; }
    public CartographyScreen Cartography { get; }
    public ChapterInserter Insertion { get; }
    public StudioKeys Keys { get; }

    public void Attach(Window window)
    {
        Window = window;
        var chrome = StudioChrome.Create();
        Feedback = chrome.CreateFeedback();
        window.Content = new Grid
        {
            Children =
            {
                StudioWorkspace.CreateViewportStack(Surface, chrome.FlashLine, chrome.StatusLine),
                chrome.BusyOverlay,
            },
        };

        Editor.Wire();
        Library.Wire();
        Pages.Wire();
        Reading.Wire();
        Packet.Wire();
        Push.Wire();
        Work.Wire();
        Pdf.Wire();
        Cartography.Wire();
        window.KeyDown += Keys.OnKeyDown;
        window.Opened += async (_, _) => await StartAsync();
        window.Closing += (_, _) => OnClosing();
        window.Closed += (_, _) => Shutdown();
    }

    async Task StartAsync()
    {
        Settings.Load();
        Editor.RestoreView();
        Content.LoadDictionary(Settings.Settings.CustomDictionaryPath);
        try { await Speech.InitializeAsync(); }
        catch (Exception ex) { Feedback.FlashError(ex.Message); }
        await Library.OpenRootAsync(Books.StartupFolder, enterLastBook: true);
    }

    void OnClosing()
    {
        Editor.Autosave();
        Settings.Save();
        if (Session.Workspace is { } workspace)
            Settings.SaveWorkspaceOverlay(workspace.ContentRoot);
    }

    void Shutdown()
    {
        Session.FileWatcher.FileChanged -= Editor.OnExternalFileChanged;
        Session.FileWatcher.Stop();
        Editor.StopAutosave();
        Reading.StopTimer();
        View.StatusRequest++;
        Work.Cancel();
    }
}
