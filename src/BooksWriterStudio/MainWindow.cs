using System.Reflection;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit;
using BooksWriterStudio.Services;
using BooksWriterStudio.Ui;
using Microsoft.Extensions.DependencyInjection;
using Novolis.Manuscript.Export.Audio;
using Novolis.Avalonia.Speech;
using Novolis.Avalonia.Controls;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Avalonia.Layout;
using Novolis.Avalonia.Markdown;
using Novolis.Avalonia.Manuscript;
using Novolis.Avalonia.Studio;
using Novolis.IO.Git;
using Novolis.IO.Recovery;
using Novolis.Manuscript;
using Novolis.Manuscript.Export.Pdf;

namespace BooksWriterStudio;

internal sealed class MainWindow : Window
{
    const int AutosaveIdleMs = 4000;

    readonly WriterSession _session;
    readonly WriterSettingsStore _settings;
    readonly SpeechPreview _speechPreview;
    readonly SpellService _spell;
    readonly PublishJobQueue _jobs = new();
    readonly GitRepositoryService _git = new();

    readonly ComboBox _seriesCombo = new() { MinWidth = 140, Margin = new Thickness(0, 0, 6, 0), PlaceholderText = "Series" };
    readonly ComboBox _bookCombo = new() { MinWidth = 160, Margin = new Thickness(0, 0, 6, 0), PlaceholderText = "Book" };
    readonly ListBox _chapterList = new();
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
    readonly TabControl _contextTabs = new();
    readonly JobQueuePanel _jobPanel = new();
    readonly MetadataFormPane _metadataPane = new();
    readonly DiagnosticsListPane _diagnosticsPane = new();
    readonly TextBox _diagnosticsSummary = new()
    {
        IsReadOnly = true,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        MinHeight = 100,
        MaxHeight = 220,
        PlaceholderText = "Metrics / slices / ascii summaries appear here.",
    };

    readonly TextBox _searchQuery = new() { PlaceholderText = "Search chapter text…" };
    readonly ListBox _searchResults = new();
    readonly TextBlock _scmStatus = new() { TextWrapping = TextWrapping.Wrap };
    readonly TextBox _printPageWidth = new();
    readonly TextBox _printPageHeight = new();
    readonly TextBox _printBodySize = new();
    readonly CheckBox _printIncludeCover = new() { Content = "Include cover" };
    readonly ComboBox _voiceCombo = new() { MinWidth = 220, IsEditable = true };
    readonly TextBox _voiceRate = new() { PlaceholderText = "-4" };
    readonly TextBox _voicePitch = new() { PlaceholderText = "0" };
    readonly TextBox _voiceVolume = new() { PlaceholderText = "0" };
    readonly ReadAnythingPane _readAnything = new();
    readonly StudioSurface _surface = new();

    StudioFeedback _feedback = null!;
    VoiceSettings _voiceSettings = new();
    ManuscriptPrintSettings _printSettings = new();
    DispatcherTimer? _autosaveTimer;
    bool _focusMode;
    bool _readAnythingMode;
    bool _onLibrary = true;
    StudioPlace _place = StudioPlace.Library;
    bool _previewOpen;
    bool _refsOpen;
    bool _checkOpen;
    bool _sendOpen;
    bool _pushOpen;
    bool _pushDone;
    bool _canPush;
    string _pushMessage = "";
    string _pdfKey = "";
    IReadOnlyList<byte[]> _pdfPages = [];
    DispatcherTimer? _refsTimer;
    PreviewLayout _previewLayout = PreviewLayout.Split;
    PreviewRender _previewRender = PreviewRender.Markdown;
    IndexLens _indexLens = IndexLens.Problems;
    string _packetReader = "";
    bool _packetChosen;
    bool _packetWhole;
    bool _packetCreated;
    string? _packetOutput;
    readonly HashSet<string> _packetChapterIds = new(StringComparer.OrdinalIgnoreCase);
    ManuscriptChapterMetadata _chapterMeta = new();
    string _chapterPreamble = "";
    LibrarySelection.Decision _library;
    bool _suppressEditorSync;
    bool _suppressChapterSelection;
    bool _suppressCatalogSelection;
    bool _handlingExternalChange;

    public MainWindow(
        WriterSession session,
        WriterSettingsStore settings,
        SpeechPreview speechPreview,
        SpellService spell)
    {
        _session = session;
        _settings = settings;
        _speechPreview = speechPreview;
        _spell = spell;

        Title = "Books Writer Studio";
        Width = 1480;
        Height = 920;

        Content = BuildLayout();
        Opened += OnOpened;
        Closing += OnClosing;
        KeyDown += OnKeyDown;

        _editor.TextChanged += OnEditorTextChanged;
        _editor.CaretMoved += (_, _) => ScheduleReferences();
        _refsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _refsTimer.Tick += (_, _) =>
        {
            _refsTimer.Stop();
            if (_refsOpen && _place == StudioPlace.Page)
                _surface.UpdateReferences(LookupHits(PassageQuery()), null);
        };
        _seriesCombo.SelectionChanged += (_, _) => OnSeriesChanged();
        _bookCombo.SelectionChanged += (_, _) => OnBookChanged();
        _chapterList.SelectionChanged += (_, _) => OnChapterSelectionChanged();
        _metadataPane.ApplyRequested += (_, meta) => ApplyMetadata(meta);
        _jobs.Changed += () => Dispatcher.UIThread.Post(RefreshJobPanel);
        _session.FileWatcher.FileChanged += OnExternalFileChanged;

        _voiceCombo.ItemsSource = new[]
        {
            "en-US-AvaMultilingualNeural",
            "en-US-AndrewMultilingualNeural",
            "en-US-BrianMultilingualNeural",
            "en-GB-SoniaNeural",
        };

        _readAnything.CloseRequested += (_, _) => SetReadAnythingMode(false);
        _readAnything.SpeakRequested += (_, _) => OnSpeakReadAnything();
        WireSurface();
    }

    Control BuildLayout()
    {
        var chrome = StudioChrome.Create();
        _feedback = chrome.CreateFeedback();

        var flashStatus = new DockPanel();
        DockPanel.SetDock(chrome.FlashLine, Dock.Bottom);
        DockPanel.SetDock(chrome.StatusLine, Dock.Bottom);
        flashStatus.Children.Add(chrome.FlashLine);
        flashStatus.Children.Add(chrome.StatusLine);

        var root = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(flashStatus, Dock.Bottom);
        root.Children.Add(flashStatus);
        root.Children.Add(_surface);

        var host = new Grid();
        host.Children.Add(root);
        host.Children.Add(chrome.BusyOverlay);
        return host;
    }

    void ApplyEditorView()
    {
        _editor.ShowLineNumbers = _surface.ShowLineNumbers;
        _editor.HighlightCurrentLine = _surface.HighlightCurrentLine;
    }

    void WireSurface()
    {
        _surface.SaveRequested += (_, _) => OnSave(null, null!);
        _surface.PreviewRequested += (_, _) => TogglePreview();
        _surface.SpeakRequested += (_, _) => OnSpeakSelection(null, null!);
        _surface.LookupRequested += (_, _) => ToggleReferences();
        _surface.CheckRequested += (_, _) => OpenCheck();
        _surface.SendRequested += (_, _) => OpenSend();
        _surface.PushRequested += (_, _) => OpenPush();
        _surface.PushCommitRequested += (_, _) => _ = CommitAndPushAsync();
        _surface.DismissOverlayRequested += (_, _) => DismissOverlay();
        _surface.ChapterListViewChanged += (_, _) =>
        {
            if (_session.SelectedBook is not null)
                ShowPage();
        };
        _surface.EditorViewChanged += (_, _) => ApplyEditorView();
        ApplyEditorView();
        _surface.IndexRequested += (_, _) => ShowIndex();
        _surface.LibraryRequested += (_, _) => ShowLibrary();
        _surface.CloseRequested += (_, _) =>
        {
            _readAnythingMode = false;
            _packetCreated = false;
            ShowPage();
        };
        _surface.ChapterChosen += (_, id) =>
        {
            var chapter = _session.SelectedBook?.Chapters.FirstOrDefault(c => c.Id == id);
            if (chapter is not null)
                _ = LoadChapterAsync(chapter, skipSavePrompt: false);
        };
        _surface.EnterBookRequested += (_, pick) => _ = EnterBookAsync(pick);
        _surface.NewBookRequested += (_, _) => _ = CreateBookAsync();
        _surface.ChooseRepoRequested += (_, _) => OnOpenFolder(null, null!);
        _surface.ChooseFolderRequested += (_, _) => _ = ChooseManuscriptFolderAsync();
        _surface.LayoutRequested += (_, layout) =>
        {
            _previewLayout = layout;
            _previewOpen = true;
            _refsOpen = false;
            ShowPage();
        };
        _surface.RenderRequested += (_, render) =>
        {
            _previewRender = render;
            _previewOpen = true;
            _refsOpen = false;
            ShowPage();
        };
        _surface.LookupQueryRequested += (_, query) => ShowLookup(query);
        _surface.ReferenceChosen += (_, hit) => ShowLookup(_lookupQuery, ReferenceLookup.Read(hit.FilePath));
        _surface.ReadAnythingRequested += (_, _) => SetReadAnythingMode(true);
        _surface.LensRequested += (_, lens) =>
        {
            _indexLens = lens;
            ShowIndex();
        };
        _surface.IndexRowChosen += (_, row) =>
        {
            if (row.ChapterId is null || _session.SelectedBook is null)
                return;
            var chapter = _session.SelectedBook.Chapters.FirstOrDefault(c => c.Id == row.ChapterId);
            if (chapter is null)
                return;
            _checkOpen = _indexLens == IndexLens.Problems;
            _ = LoadChapterAsync(chapter, skipSavePrompt: false);
        };
        _surface.PacketThisChapterRequested += (_, _) =>
        {
            _packetChosen = false;
            _packetWhole = false;
            ShowPacket();
        };
        _surface.PacketChosenRequested += (_, _) =>
        {
            _packetChosen = true;
            _packetWhole = false;
            if (_packetChapterIds.Count == 0 && _session.SelectedChapter is not null)
                _packetChapterIds.Add(_session.SelectedChapter.Id);
            ShowPacket();
        };
        _surface.PacketWholeBookRequested += (_, _) =>
        {
            _packetWhole = true;
            _packetChosen = false;
            ShowPacket();
        };
        _surface.PacketChapterToggled += (_, id) =>
        {
            if (!_packetChapterIds.Add(id))
                _packetChapterIds.Remove(id);
            ShowPacket();
        };
        _surface.ReaderChanged += (_, name) => _packetReader = name;
        _surface.CreatePacketRequested += (_, _) => CreatePacket();
        _surface.OpenPacketRequested += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(_packetOutput) && File.Exists(_packetOutput))
                ShellOpen(_packetOutput);
        };
    }

    string _lookupQuery = "";

    void BuildContextTabs()
    {
        _contextTabs.Items.Add(new TabItem { Header = "Metadata", Content = _metadataPane });
        _contextTabs.Items.Add(new TabItem { Header = "Search", Content = BuildSearchPanel() });
        _contextTabs.Items.Add(new TabItem { Header = "Structure", Content = BuildStructurePanel() });
        _contextTabs.Items.Add(new TabItem { Header = "Diagnostics", Content = BuildDiagnosticsPanel() });
        _contextTabs.Items.Add(new TabItem { Header = "Publish", Content = BuildPublishPanel() });
        _contextTabs.Items.Add(new TabItem { Header = "SCM", Content = BuildScmPanel() });
    }

    Control BuildSearchPanel()
    {
        var panel = new DockPanel { Margin = new Thickness(8) };
        var searchBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 0, 8) };
        searchBar.Children.Add(_searchQuery);
        searchBar.Children.Add(Button("Search", OnSearch));
        DockPanel.SetDock(searchBar, Dock.Top);
        panel.Children.Add(searchBar);
        panel.Children.Add(_searchResults);
        _searchResults.DoubleTapped += (_, _) =>
        {
            if (_searchResults.SelectedItem is SearchHit hit)
                _ = LoadChapterByPathAsync(hit.FilePath);
        };
        return panel;
    }

    Control BuildDiagnosticsPanel()
    {
        var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var btn in new[]
                 {
                     Button("Run doctor", OnRunDiagnostics),
                     Button("Metrics", OnRunMetrics),
                     Button("Ascii scan", OnRunAsciiScan),
                     Button("Character slices", OnRunCharacterSlices),
                     Button("Editorial", OnRunEditorial),
                 })
        {
            btn.Margin = new Thickness(0, 0, 8, 8);
            actions.Children.Add(btn);
        }

        var summaryHost = new Border
        {
            Margin = new Thickness(0, 0, 0, 8),
            Child = _diagnosticsSummary,
        };

        var panel = new DockPanel { Margin = new Thickness(8) };
        DockPanel.SetDock(actions, Dock.Top);
        DockPanel.SetDock(summaryHost, Dock.Top);
        panel.Children.Add(actions);
        panel.Children.Add(summaryHost);
        panel.Children.Add(_diagnosticsPane);
        return panel;
    }

    Control BuildStructurePanel()
    {
        var panel = new StackPanel { Margin = new Thickness(8), Spacing = 8 };
        panel.Children.Add(new TextBlock
        {
            Text = "Structure surgery runs dry-run first, then asks before applying. Uses Novolis.Manuscript.IO.LegacyChapterSurgery.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.85,
        });
        panel.Children.Add(Button("Insert chapter after current…", OnInsertChapterAfter));
        panel.Children.Add(Button("Sync filenames…", OnSyncFilenames));
        return panel;
    }

    Control BuildPublishPanel()
    {
        // Roomier layout: actions row, settings scroll, jobs fill remaining height.
        var exportRow = new WrapPanel
        {
            Margin = new Thickness(0, 0, 0, 12),
        };
        foreach (var btn in new[]
                 {
                     Button("Book PDF", OnExportBookPdf),
                     Button("Reference PDF", OnExportReferencePdf),
                     Button("Audiobook (MP3 + M4B)", OnGenerateAudiobook),
                 })
        {
            btn.Margin = new Thickness(0, 0, 8, 8);
            btn.MinWidth = 140;
            btn.Padding = new Thickness(12, 8);
            exportRow.Children.Add(btn);
        }

        var printPanel = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(0, 0, 0, 12),
            Children =
            {
                new TextBlock { Text = "Print", FontWeight = FontWeight.SemiBold },
                Labeled("Width (in)", _printPageWidth),
                Labeled("Height (in)", _printPageHeight),
                Labeled("Body size", _printBodySize),
                _printIncludeCover,
                Button("Save print settings", OnSavePrintSettings),
            },
        };

        var voicePanel = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(0, 0, 0, 12),
            Children =
            {
                new TextBlock { Text = "Voice", FontWeight = FontWeight.SemiBold },
                Labeled("Voice", _voiceCombo),
                Labeled("Rate (%)", _voiceRate),
                Labeled("Pitch (Hz)", _voicePitch),
                Labeled("Volume (%)", _voiceVolume),
                Button("Save voice settings", OnSaveVoiceSettings),
            },
        };

        var settingsTabs = new TabControl
        {
            Margin = new Thickness(0, 0, 0, 8),
            MinHeight = 220,
        };
        settingsTabs.Items.Add(new TabItem { Header = "Print", Content = new ScrollViewer { Content = printPanel } });
        settingsTabs.Items.Add(new TabItem { Header = "Voice", Content = new ScrollViewer { Content = voicePanel } });

        var jobsHeader = new TextBlock
        {
            Text = "Jobs",
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(0, 0, 0, 6),
        };

        _jobPanel.MinHeight = 180;
        _jobPanel.VerticalAlignment = VerticalAlignment.Stretch;

        var jobsDock = new DockPanel();
        DockPanel.SetDock(jobsHeader, Dock.Top);
        jobsDock.Children.Add(jobsHeader);
        jobsDock.Children.Add(_jobPanel);

        var root = new DockPanel { Margin = new Thickness(10) };
        DockPanel.SetDock(exportRow, Dock.Top);
        DockPanel.SetDock(settingsTabs, Dock.Top);
        root.Children.Add(exportRow);
        root.Children.Add(settingsTabs);
        root.Children.Add(jobsDock);

        _jobPanel.CancelRequested += row =>
        {
            if (row.Tag is PublishJob job)
                _jobs.Cancel(job);
        };
        _jobPanel.OpenOutputRequested += row =>
        {
            if (row.Tag is PublishJob { OutputPath: { } path } && File.Exists(path))
                ShellOpen(path);
        };
        return root;
    }

    Control BuildScmPanel()
    {
        var panel = new StackPanel { Margin = new Thickness(8), Spacing = 8 };
        panel.Children.Add(_scmStatus);
        panel.Children.Add(Button("Refresh git status", OnRefreshGitStatus));
        panel.Children.Add(Button("Checkpoint commit", OnCheckpoint));
        return panel;
    }

    async void OnOpened(object? sender, EventArgs e)
    {
        _settings.Load();
        ApplyEditorSettings();

        _autosaveTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(AutosaveIdleMs), DispatcherPriority.Background, (_, _) => TryAutosave());
        _autosaveTimer.Start();

        _spell.TryLoad(_settings.Settings.CustomDictionaryPath);

        try
        {
            await WriterSpeechStartup.InitializeAsync(
                Program.ApplicationHost.Services.GetRequiredService<SpeechFront>());
        }
        catch (Exception ex)
        {
            _feedback.FlashError(ex.Message);
        }

        var startup = Program.StartupFolder ?? _settings.Settings.RepoRoot ?? _settings.Settings.ContentRoot ?? Environment.CurrentDirectory;
        await OpenLibraryRootAsync(startup, enterLastBook: true);
        UpdateStatus();
    }

    void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_session.IsDirty)
        {
            _feedback.FlashWarning("Unsaved changes in current chapter.");
        }

        _settings.Save();
        if (_session.Workspace is not null)
            _settings.SaveWorkspaceOverlay(_session.Workspace.ContentRoot);
    }

    void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_readAnythingMode)
            {
                SetReadAnythingMode(false);
                e.Handled = true;
                return;
            }

            if (_checkOpen || _sendOpen || _pushOpen)
            {
                DismissOverlay();
                e.Handled = true;
                return;
            }

            if (_previewOpen || _refsOpen)
            {
                _previewOpen = false;
                _refsOpen = false;
                ShowPage();
                e.Handled = true;
                return;
            }

            if (_place is StudioPlace.Preview or StudioPlace.Lookup or StudioPlace.Index or StudioPlace.Packet)
            {
                ShowPage();
                e.Handled = true;
            }

            return;
        }

        if (e.Key == Key.F11)
        {
            ToggleFocusMode();
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control | KeyModifiers.Shift) && e.Key == Key.R)
        {
            ToggleReferences();
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Key == Key.S)
        {
            OnSave(null!, null!);
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Key == Key.P)
        {
            _ = GoToChapterAsync();
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control | KeyModifiers.Shift) && e.Key == Key.Space)
        {
            if (_readAnythingMode)
                OnSpeakReadAnything();
            else
                OnSpeakSelection(null!, null!);
            e.Handled = true;
        }
    }

    async void OnOpenFolder(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Open books workspace",
            AllowMultiple = false,
        });
        if (folders.Count == 0)
            return;

        var path = folders[0].Path.LocalPath;
        await OpenLibraryRootAsync(path, enterLastBook: false);
    }

    async Task OpenLibraryRootAsync(string path, bool enterLastBook)
    {
        var repo = LibrarySelection.FindRepo(path);
        _settings.Settings.RepoRoot = repo;
        _library = LibrarySelection.Decide(
            repo,
            _settings.Settings.ManuscriptFolder,
            _settings.Settings.ManuscriptFolderIsAutomatic);
        if (_library.ManuscriptFolder is not null)
        {
            _settings.Settings.ManuscriptFolder = _library.ManuscriptFolder;
            _settings.Settings.ManuscriptFolderIsAutomatic = _library.AutomaticSrc;
        }

        _settings.Save();
        if (_library.ManuscriptFolder is null)
        {
            ShowLibrary();
            return;
        }

        var root = LibrarySelection.WorkspaceRoot(repo, _library.ManuscriptFolder);
        if (!ManuscriptWorkspace.TryOpen(root, out var workspace) || workspace is null)
        {
            ShowLibrary();
            return;
        }

        await OpenWorkspaceAsync(workspace.ContentRoot, restoreSelection: enterLastBook);
    }

    async Task TryOpenPathAsync(string path, bool restoreSelection)
    {
        if (!ManuscriptWorkspace.TryOpen(path, out var workspace) || workspace is null)
        {
            _feedback.FlashError("Not a books workspace (expected manuscript.yaml or legacy content/series|books).");
            return;
        }

        await OpenWorkspaceAsync(workspace.ContentRoot, restoreSelection);
    }

    async Task OpenWorkspaceAsync(string contentRoot, bool restoreSelection)
    {
        if (_session.IsDirty)
            await SaveCurrentIfNeededAsync();

        if (!ManuscriptWorkspace.TryOpen(contentRoot, out var workspace) || workspace is null)
            return;

        _session.OpenWorkspace(workspace);
        _settings.Settings.ContentRoot = workspace.ContentRoot;
        _settings.LoadWorkspaceOverlay(workspace.ContentRoot);
        _settings.Save();

        LoadVoiceAndPrintSettings();
        BindCatalogCombos(restoreSelection);
        RefreshChapterList();
        RefreshScmStatus();

        var bookKnown = restoreSelection && _session.SelectedBook is not null;
        if (bookKnown && _session.SelectedChapter is not null)
        {
            var preferred = _session.SelectedBook!.Chapters.FirstOrDefault(c =>
                c.Id.Equals(_settings.Settings.LastChapterId, StringComparison.OrdinalIgnoreCase));
            _onLibrary = false;
            await LoadChapterAsync(preferred ?? _session.SelectedChapter, skipSavePrompt: true);
        }
        else
        {
            ShowLibrary();
        }
    }

    void BindCatalogCombos(bool restoreSelection)
    {
        _suppressCatalogSelection = true;
        try
        {
            // Titles only — drive session from computed indices (Avalonia may not
            // apply SelectedIndex synchronously right after ItemsSource assignment).
            var seriesTitles = new List<string> { "(standalone books)" };
            seriesTitles.AddRange(_session.Series.Select(s => string.IsNullOrWhiteSpace(s.Title) ? s.Id : s.Title));
            _seriesCombo.ItemsSource = seriesTitles;

            var seriesIndex = 0;
            if (restoreSelection && !string.IsNullOrWhiteSpace(_settings.Settings.LastSeriesId))
            {
                var idx = _session.Series.ToList().FindIndex(s =>
                    s.Id.Equals(_settings.Settings.LastSeriesId, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0)
                    seriesIndex = idx + 1;
            }

            ApplySeriesSelectionByIndex(
                seriesIndex,
                restoreSelection ? _settings.Settings.LastBookId : null,
                selectFallback: false);
            SelectComboItem(_seriesCombo, seriesTitles, seriesIndex);
        }
        finally
        {
            _suppressCatalogSelection = false;
        }
    }

    void BindBookCombo(string? restoreBookId, bool selectFallback)
    {
        var outer = _suppressCatalogSelection;
        _suppressCatalogSelection = true;
        try
        {
            var books = GetBooksForCurrentSeries();
            var bookTitles = books
                .Select(b => string.IsNullOrWhiteSpace(b.Title) ? b.Id : b.Title)
                .ToList();
            _bookCombo.ItemsSource = bookTitles;

            var bookIndex = -1;
            if (!string.IsNullOrWhiteSpace(restoreBookId))
            {
                bookIndex = books.FindIndex(b =>
                    b.Id.Equals(restoreBookId, StringComparison.OrdinalIgnoreCase));
            }

            if (bookIndex < 0 && selectFallback && books.Count > 0)
                bookIndex = 0;

            ApplyBookSelectionByIndex(bookIndex, persist: bookIndex >= 0 && (selectFallback || restoreBookId is not null));
            SelectComboItem(_bookCombo, bookTitles, bookIndex);
        }
        finally
        {
            _suppressCatalogSelection = outer;
        }
    }

    static void SelectComboItem(ComboBox combo, IReadOnlyList<string> items, int index)
    {
        if (index < 0 || index >= items.Count)
        {
            combo.SelectedIndex = -1;
            combo.SelectedItem = null;
            return;
        }

        // Prefer SelectedItem so the display text sticks even when SelectedIndex lags.
        combo.SelectedItem = items[index];
        if (combo.SelectedIndex != index)
            combo.SelectedIndex = index;
    }

    List<BookInfo> GetBooksForCurrentSeries()
    {
        if (_session.SelectedSeries is not null)
            return _session.SelectedSeries.Books.ToList();
        return _session.StandaloneBooks.ToList();
    }

    void ApplySeriesSelectionByIndex(int index, string? restoreBookId, bool selectFallback = true)
    {
        if (index <= 0)
        {
            _session.SelectSeries(null);
            if (selectFallback)
                _settings.Settings.LastSeriesId = null;
        }
        else
        {
            var seriesIdx = index - 1;
            if (seriesIdx < 0 || seriesIdx >= _session.Series.Count)
            {
                _session.SelectSeries(null);
                if (selectFallback)
                    _settings.Settings.LastSeriesId = null;
            }
            else
            {
                var series = _session.Series[seriesIdx];
                _session.SelectSeries(series);
                _settings.Settings.LastSeriesId = series.Id;
            }
        }

        BindBookCombo(restoreBookId, selectFallback);
    }

    void ApplyBookSelectionByIndex(int index, bool persist)
    {
        var books = GetBooksForCurrentSeries();
        if (index < 0 || index >= books.Count)
        {
            _session.SelectBook(null);
            if (persist)
                _settings.Settings.LastBookId = null;
            return;
        }

        var book = books[index];
        if (_session.SelectedSeries is null)
            _session.SelectStandaloneBook(book);
        else
            _session.SelectBook(book);

        if (persist)
            _settings.Settings.LastBookId = book.Id;
    }

    void OnSeriesChanged()
    {
        if (_suppressCatalogSelection)
            return;
        if (_seriesCombo.SelectedIndex < 0)
            return;

        ApplySeriesSelectionByIndex(_seriesCombo.SelectedIndex, restoreBookId: null);
        RefreshChapterList();
        _ = SelectFirstChapterAsync();
    }

    void OnBookChanged()
    {
        if (_suppressCatalogSelection)
            return;
        if (_bookCombo.SelectedIndex < 0)
            return;

        ApplyBookSelectionByIndex(_bookCombo.SelectedIndex, persist: true);
        _settings.Settings.LastSeriesId = _session.SelectedSeries?.Id;
        RefreshChapterList();
        _ = SelectFirstChapterAsync();
    }

    async Task SelectFirstChapterAsync()
    {
        if (_session.SelectedChapter is null)
        {
            _editor.Text = string.Empty;
            UpdateStatus();
            return;
        }

        await LoadChapterAsync(_session.SelectedChapter, skipSavePrompt: false);
    }

    async void OnChapterSelectionChanged()
    {
        if (_suppressChapterSelection)
            return;
        if (_chapterList.SelectedItem is not ListBoxItem { Tag: MarkedListRow row }
            || row.Tag is not ChapterInfo chapter)
            return;

        await LoadChapterAsync(chapter, skipSavePrompt: false);
    }

    async Task LoadChapterAsync(ChapterInfo chapter, bool skipSavePrompt)
    {
        if (!skipSavePrompt && _session.IsDirty)
        {
            if (!await SaveCurrentIfNeededAsync())
                return;
        }

        _session.SelectChapter(chapter);
        _settings.Settings.LastChapterId = chapter.Id;
        _session.FileWatcher.Stop();

        var diskText = File.ReadAllText(chapter.FilePath);
        var (meta, body) = ChapterDraft.Open(diskText);
        var preamble = ChapterDraft.Preamble(diskText);
        var recovery = _session.RecoveryStore?.GetLatest(chapter.FilePath);
        if (recovery is not null
            && !string.Equals(recovery.Content, body, StringComparison.Ordinal)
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
                var restored = ChapterDraft.Open(recovery.Content);
                meta = restored.Meta;
                body = restored.Body;
                var recovered = ChapterDraft.Preamble(recovery.Content);
                if (recovered.Length > 0)
                    preamble = recovered;
            }
            else if (choice == "discard")
            {
                _session.RecoveryStore?.Clear(chapter.FilePath);
            }
        }

        _chapterMeta = meta;
        _chapterPreamble = preamble;
        _suppressEditorSync = true;
        _session.LoadChapterText(body);
        _editor.Text = body;
        _suppressEditorSync = false;

        _session.FileWatcher.Watch(chapter.FilePath);
        _onLibrary = false;
        ShowPage();
        RefreshPushAvailability();
        _editor.FocusEditor();
    }

    async Task LoadChapterByPathAsync(string filePath)
    {
        var book = _session.SelectedBook;
        var chapter = book?.Chapters.FirstOrDefault(c =>
            c.FilePath.Equals(filePath, StringComparison.OrdinalIgnoreCase));
        if (chapter is null)
            return;

        SelectChapterInList(chapter);
        await LoadChapterAsync(chapter, skipSavePrompt: false);
    }

    void SelectChapterInList(ChapterInfo chapter)
    {
        _suppressChapterSelection = true;
        try
        {
            foreach (var item in _chapterList.Items)
            {
                if (item is ListBoxItem { Tag: MarkedListRow row } && row.Tag is ChapterInfo c && c.Id == chapter.Id)
                {
                    _chapterList.SelectedItem = item;
                    break;
                }
            }
        }
        finally
        {
            _suppressChapterSelection = false;
        }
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

        if (choice == "cancel")
            return false;
        if (choice == "discard")
            return true;

        OnSave(null!, null!);
        return true;
    }

    void OnEditorTextChanged(object? sender, EventArgs e)
    {
        if (_suppressEditorSync)
            return;

        _session.EditorText = _editor.Text ?? string.Empty;
        _session.MarkDirty();
        RefreshChapterList();
        UpdateStatus();
        RestartAutosaveTimer();
    }

    void RestartAutosaveTimer()
    {
        _autosaveTimer?.Stop();
        _autosaveTimer?.Start();
    }

    void TryAutosave()
    {
        if (!_session.IsDirty || _session.SelectedChapter is null || _session.RecoveryStore is null)
            return;

        _session.RecoveryStore.WriteSnapshot(_session.SelectedChapter.FilePath, _session.EditorText);
    }

    void OnSave(object? sender, RoutedEventArgs e)
    {
        if (_session.SelectedChapter is null)
        {
            _feedback.FlashWarning("No chapter selected.");
            return;
        }

        try
        {
            var full = _chapterPreamble + (_editor.Text ?? string.Empty);
            File.WriteAllText(_session.SelectedChapter.FilePath, full);
            _session.LoadChapterText(_editor.Text ?? string.Empty);
            _session.RecoveryStore?.Clear(_session.SelectedChapter.FilePath);
            UpdateStatus();
            RefreshPushAvailability();
            _feedback.Flash("Saved.");
        }
        catch (Exception ex)
        {
            _feedback.FlashError(ex.Message);
        }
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
                    _suppressEditorSync = true;
                    var text = File.ReadAllText(path);
                    var opened = ChapterDraft.Open(text);
                    _chapterMeta = opened.Meta;
                    _chapterPreamble = ChapterDraft.Preamble(text);
                    _session.LoadChapterText(opened.Body);
                    _editor.Text = opened.Body;
                    _suppressEditorSync = false;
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

    void LoadMetadataFromEditor()
    {
        var (meta, _, _) = ManuscriptMetadata.Parse(_editor.Text ?? string.Empty);
        _metadataPane.Load(meta);
    }

    void ApplyMetadata(ManuscriptChapterMetadata meta)
    {
        _chapterMeta = meta;
        _session.MarkDirty();
        ShowPage();
        _feedback.Flash("Metadata applied.");
    }

    void OnSearch(object? sender, RoutedEventArgs e)
    {
        _searchResults.Items.Clear();
        var query = _searchQuery.Text?.Trim();
        if (string.IsNullOrWhiteSpace(query) || _session.SelectedBook is null)
            return;

        var hits = new List<SearchHit>();
        foreach (var chapter in _session.SelectedBook.Chapters)
        {
            var text = File.ReadAllText(chapter.FilePath);
            if (text.Contains(query, StringComparison.OrdinalIgnoreCase))
                hits.Add(new SearchHit(chapter.Title, chapter.FilePath, CountOccurrences(text, query)));
        }

        foreach (var hit in hits.OrderByDescending(h => h.Occurrences))
        {
            _searchResults.Items.Add(new ListBoxItem
            {
                Content = $"{hit.Title} ({hit.Occurrences})",
                Tag = hit,
            });
        }

        _feedback.Flash(hits.Count == 0 ? "No matches." : $"{hits.Count} chapter(s) matched.");
    }

    void OnRunDiagnostics(object? sender, RoutedEventArgs e)
    {
        if (_session.SelectedBook is null)
        {
            _feedback.FlashWarning("Select a book first.");
            return;
        }

        var findings = ContinuityDiagnostics.RunDoctorAndDebt(_session.SelectedBook);
        _diagnosticsPane.SetFindings(findings);
        _diagnosticsSummary.Text = $"{findings.Count} doctor / metadata-debt finding(s).";
        _feedback.Flash($"{findings.Count} finding(s).");
    }

    void OnRunMetrics(object? sender, RoutedEventArgs e)
    {
        if (_session.SelectedBook is null || _session.Workspace is null)
        {
            _feedback.FlashWarning("Select a book first.");
            return;
        }

        try
        {
            var dto = ContinuityDiagnostics.ComputeMetrics(_session.Workspace.ContentRoot, _session.SelectedBook);
            _diagnosticsSummary.Text = ContinuityDiagnostics.FormatMetrics(dto);
            _diagnosticsPane.SetFindings([]);
            _feedback.Flash($"Metrics: {dto.TotalWords:N0} words, {dto.TotalTodos} todos.");
        }
        catch (Exception ex)
        {
            _feedback.FlashError(ex.Message);
        }
    }

    void OnRunAsciiScan(object? sender, RoutedEventArgs e)
    {
        if (_session.SelectedBook is null)
        {
            _feedback.FlashWarning("Select a book first.");
            return;
        }

        try
        {
            var findings = ContinuityDiagnostics.ScanAscii(_session.SelectedBook);
            _diagnosticsPane.SetFindings(findings);
            _diagnosticsSummary.Text = findings.Count == 0
                ? "Ascii scan: no non-ASCII issues in chapters."
                : $"Ascii scan: {findings.Count} issue(s) (read-only; normalize via CLI).";
            _feedback.Flash(_diagnosticsSummary.Text);
        }
        catch (Exception ex)
        {
            _feedback.FlashError(ex.Message);
        }
    }

    async void OnRunCharacterSlices(object? sender, RoutedEventArgs e)
    {
        if (_session.SelectedBook is null)
        {
            _feedback.FlashWarning("Select a book first.");
            return;
        }

        try
        {
            var filter = await PromptDialog.AskAsync(
                this,
                "Character filter",
                "Optional character name filter (blank = all):",
                string.Empty);
            var md = ContinuityDiagnostics.CharacterSlicesMarkdown(
                _session.SelectedBook,
                string.IsNullOrWhiteSpace(filter) ? null : filter);
            _diagnosticsSummary.Text = md.Length > 8000 ? md[..8000] + "\n…" : md;
            _diagnosticsPane.SetFindings([]);
            _feedback.Flash("Character slices ready.");
        }
        catch (Exception ex)
        {
            _feedback.FlashError(ex.Message);
        }
    }

    void OnRunEditorial(object? sender, RoutedEventArgs e)
    {
        if (_session.SelectedBook is null)
        {
            _feedback.FlashWarning("Select a book first.");
            return;
        }

        try
        {
            var findings = ContinuityDiagnostics.RunEditorial(_session.SelectedBook);
            _diagnosticsPane.SetFindings(findings);
            _diagnosticsSummary.Text = $"{findings.Count} editorial finding(s).";
            _feedback.Flash(_diagnosticsSummary.Text);
        }
        catch (Exception ex)
        {
            _feedback.FlashError(ex.Message);
        }
    }

    async void OnInsertChapterAfter(object? sender, RoutedEventArgs e)
    {
        if (_session.SelectedBook is null || _session.SelectedChapter is null)
        {
            _feedback.FlashWarning("Select a chapter first.");
            return;
        }

        if (_session.IsDirty && !await SaveCurrentIfNeededAsync())
            return;

        var title = await PromptDialog.AskAsync(this, "Insert after", "New chapter title:", "Untitled");
        if (title is null)
            return;

        try
        {
            var dir = StructureSurgeryActions.ResolveChaptersDir(_session.SelectedBook);
            var afterKey = _session.SelectedChapter.SortKey;
            var dry = StructureSurgeryActions.InsertAfterDryRun(dir, afterKey, title);
            var choice = await ChoiceDialog.ShowAsync(
                this,
                "Insert after (dry run)",
                "Apply this chapter insert?",
                StructureSurgeryActions.FormatPlan(dry),
                [
                    new ChoiceOption("apply", "Apply", IsDefault: true),
                    new ChoiceOption("cancel", "Cancel", IsCancel: true),
                ]);
            if (choice != "apply")
                return;

            var applied = StructureSurgeryActions.InsertAfterApply(dir, afterKey, title);
            RefreshCatalogAfterSurgery(applied.Message);
        }
        catch (Exception ex)
        {
            _feedback.FlashError(ex.Message);
        }
    }

    async void OnSyncFilenames(object? sender, RoutedEventArgs e)
    {
        if (_session.SelectedBook is null)
        {
            _feedback.FlashWarning("Select a book first.");
            return;
        }

        if (_session.IsDirty && !await SaveCurrentIfNeededAsync())
            return;

        try
        {
            var dir = StructureSurgeryActions.ResolveChaptersDir(_session.SelectedBook);
            var dry = StructureSurgeryActions.SyncFilenamesDryRun(dir);
            var choice = await ChoiceDialog.ShowAsync(
                this,
                "Sync filenames (dry run)",
                "Apply filename sync?",
                StructureSurgeryActions.FormatPlan(dry),
                [
                    new ChoiceOption("apply", "Apply", IsDefault: true),
                    new ChoiceOption("cancel", "Cancel", IsCancel: true),
                ]);
            if (choice != "apply")
                return;

            var applied = StructureSurgeryActions.SyncFilenamesApply(dir);
            RefreshCatalogAfterSurgery(applied.Message);
        }
        catch (Exception ex)
        {
            _feedback.FlashError(ex.Message);
        }
    }

    void RefreshCatalogAfterSurgery(string message)
    {
        if (_session.Workspace is null)
            return;

        var chapterId = _session.SelectedChapter?.Id;
        _session.OpenWorkspace(_session.Workspace);
        BindCatalogCombos(restoreSelection: true);
        RefreshChapterList();
        if (chapterId is not null && _session.SelectedBook is not null)
        {
            var chapter = _session.SelectedBook.Chapters.FirstOrDefault(c => c.Id == chapterId);
            if (chapter is not null)
            {
                SelectChapterInList(chapter);
                _ = LoadChapterAsync(chapter, skipSavePrompt: true);
            }
        }

        _feedback.Flash(message);
    }

    void OnExportBookPdf(object? sender, RoutedEventArgs e)
    {
        if (_session.SelectedBook is null)
        {
            _feedback.FlashWarning("Select a book first.");
            return;
        }

        var book = _session.SelectedBook;
        var outDir = Path.Combine(_session.WriterRoot, "out");
        Directory.CreateDirectory(outDir);
        var output = Path.Combine(outDir, $"{book.Id}.pdf");

        _jobs.Enqueue("Export book PDF", async (job, ct) =>
        {
            job.Detail = output;
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                var document = BookDocument.Open(book.DirectoryPath);
                BookPdfWriter.Write(document, outDir, book.Id, BookPdfOutput.Combine, _printSettings);
            }, ct).ConfigureAwait(false);
            job.OutputPath = output;
            job.Log = $"Wrote {output}";
        });
        RefreshJobPanel();
        _feedback.Flash("PDF export queued.");
    }

    void OnExportReferencePdf(object? sender, RoutedEventArgs e)
    {
        var refs = _session.SelectedBook?.References ?? _session.SelectedSeries?.References ?? [];
        if (refs.Count == 0)
        {
            _feedback.FlashWarning("No reference sets found.");
            return;
        }

        var refSet = refs[0];
        var outDir = Path.Combine(_session.WriterRoot, "out");
        Directory.CreateDirectory(outDir);
        var output = Path.Combine(outDir, $"{refSet.Id}-references.pdf");

        _jobs.Enqueue("Export reference PDF", async (job, ct) =>
        {
            job.Detail = output;
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                ManuscriptBookPdfExporter.ExportReferenceSet(refSet, output, _printSettings);
            }, ct).ConfigureAwait(false);
            job.OutputPath = output;
            job.Log = $"Wrote {output}";
        });
        RefreshJobPanel();
        _feedback.Flash("Reference PDF export queued.");
    }

    async void OnGenerateAudiobook(object? sender, RoutedEventArgs e)
    {
        if (_session.SelectedBook is null)
        {
            _feedback.FlashWarning("Select a book first.");
            return;
        }

        var book = _session.SelectedBook;
        var outDir = Path.Combine(_session.WriterRoot, "out", "audio", book.Id);
        var chapters = book.Chapters
            .Select(c => new AudiobookChapterInput(c.Id, c.Title, c.FilePath))
            .ToList();

        var front = Program.ApplicationHost.Services.GetRequiredService<SpeechFront>();
        try
        {
            await WriterSpeechStartup.InitializeAsync(front);
        }
        catch (Exception ex)
        {
            _feedback.FlashError(ex.Message);
            return;
        }

        if (!front.Capabilities.CanCreateMp3)
        {
            _feedback.FlashError(
                "Azure Speech is not configured. Add your own Speech endpoint and credentials first.");
            return;
        }

        var synthesizer = Program.ApplicationHost.Services.GetRequiredService<ISynthesizer>();
        var pipeline = new AudiobookPipeline(synthesizer);
        var options = new AudiobookOptions
        {
            OutputDirectory = outDir,
            AssembleMode = AudiobookAssembleMode.Both,
            ParallelJobs = 2,
        };

        _jobs.Enqueue("Generate audiobook", async (job, ct) =>
        {
            job.Detail = outDir;
            job.Progress = 0;
            job.ProgressLabel = $"0/{chapters.Count} chapters";
            job.StepProgress.Clear();
            foreach (var chapter in chapters)
            {
                job.StepProgress.Add(new PublishJobStepProgress
                {
                    Label = chapter.Title,
                    Progress = 0,
                    StatusLabel = "pending",
                });
            }

            _jobs.NotifyProgress(force: true);

            var progress = new Progress<AudiobookProgress>(snapshot =>
            {
                void Apply()
                {
                    job.Progress = snapshot.OverallFraction;
                    job.ProgressLabel = snapshot.Message;
                    job.Detail = $"{outDir} · {snapshot.Message}";
                    job.Log = BuildAudiobookLog(snapshot);

                    for (var i = 0; i < snapshot.Chapters.Count && i < job.StepProgress.Count; i++)
                    {
                        var src = snapshot.Chapters[i];
                        var dst = job.StepProgress[i];
                        dst.Progress = src.Fraction;
                        dst.StatusLabel = src.StatusLabel;
                    }

                    _jobs.NotifyProgress();
                }

                if (Dispatcher.UIThread.CheckAccess())
                    Apply();
                else
                    Dispatcher.UIThread.Post(Apply);
            });

            var result = await pipeline.GenerateAsync(book.Id, chapters, _voiceSettings, options, progress, ct)
                .ConfigureAwait(false);
            job.OutputPath = result.ConcatenatedMp3Path ?? result.M4bPath ?? outDir;
            job.Progress = 1;
            job.ProgressLabel = $"Done — {result.Manifest.Chapters.Count} chapters";
            job.Detail = outDir;
            job.Log = $"Chapters: {result.Manifest.Chapters.Count}; manifest: {result.ManifestPath}";
            _jobs.NotifyProgress(force: true);
        });
        RefreshJobPanel();
        _feedback.Flash("Audiobook generation queued.");
    }

    static string BuildAudiobookLog(AudiobookProgress snapshot)
    {
        var lines = new List<string>
        {
            snapshot.Message,
            $"Overall: {snapshot.OverallFraction:P0} · phase: {snapshot.Phase}",
        };
        foreach (var chapter in snapshot.Chapters)
            lines.Add($"{chapter.Title}: {chapter.StatusLabel} ({chapter.Fraction:P0})");
        return string.Join(Environment.NewLine, lines);
    }

    void OnRefreshGitStatus(object? sender, RoutedEventArgs e) => RefreshScmStatus();

    void OnCheckpoint(object? sender, RoutedEventArgs e)
    {
        if (_session.Workspace is null)
            return;

        try
        {
            var result = _git.Checkpoint(_session.Workspace.ContentRoot, $"Books Writer checkpoint {DateTime.Now:yyyy-MM-dd HH:mm}");
            if (result.Ok)
            {
                _feedback.Flash("Checkpoint committed.");
                RefreshScmStatus();
            }
            else
            {
                _feedback.FlashError(result.Message);
            }
        }
        catch (Exception ex)
        {
            _feedback.FlashError(ex.Message);
        }
    }

    void RefreshScmStatus()
    {
        if (_session.Workspace is null)
        {
            _scmStatus.Text = "No workspace open.";
            return;
        }

        try
        {
            var status = _git.GetStatus(_session.Workspace.ContentRoot);
            _scmStatus.Text =
                $"Branch: {status.Branch}\n" +
                $"Dirty: {status.Dirty} ({status.DirtyFiles.Count} files)\n" +
                $"Ahead/behind: {status.Ahead}/{status.Behind}\n" +
                $"Last: {status.LastCommitSha} {status.LastCommitMessage}";
        }
        catch (Exception ex)
        {
            _scmStatus.Text = $"Git unavailable: {ex.Message}";
        }
    }

    void LoadVoiceAndPrintSettings()
    {
        _printSettings = ManuscriptPrintSettings.Load(_session.PrintSettingsPath);
        _printPageWidth.Text = _printSettings.PageWidthInches.ToString("0.##");
        _printPageHeight.Text = _printSettings.PageHeightInches.ToString("0.##");
        _printBodySize.Text = _printSettings.BodyFontSize.ToString("0.##");
        _printIncludeCover.IsChecked = _printSettings.IncludeCover;

        _voiceSettings = File.Exists(_session.VoiceMapPath)
            ? VoiceMapStore.Load(_session.VoiceMapPath)
            : new VoiceSettings();

        ApplyVoiceSettingsToUi(_voiceSettings);
    }

    void ApplyVoiceSettingsToUi(VoiceSettings settings)
    {
        _voiceCombo.SelectedItem = settings.Voice;
        _voiceRate.Text = settings.RatePercent.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _voicePitch.Text = settings.PitchHertz.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _voiceVolume.Text = settings.VolumePercent.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    void OnSavePrintSettings(object? sender, RoutedEventArgs e)
    {
        if (float.TryParse(_printPageWidth.Text, out var w))
            _printSettings.PageWidthInches = w;
        if (float.TryParse(_printPageHeight.Text, out var h))
            _printSettings.PageHeightInches = h;
        if (float.TryParse(_printBodySize.Text, out var body))
            _printSettings.BodyFontSize = body;
        _printSettings.IncludeCover = _printIncludeCover.IsChecked == true;
        _printSettings.Save(_session.PrintSettingsPath);
        _feedback.Flash("Print settings saved.");
    }

    void OnSaveVoiceSettings(object? sender, RoutedEventArgs e)
    {
        var voice = _voiceCombo.SelectedItem is string selectedVoice &&
                    !string.IsNullOrWhiteSpace(selectedVoice)
            ? selectedVoice
            : _voiceSettings.Voice;

        if (!int.TryParse(_voiceRate.Text, out var rate))
            rate = _voiceSettings.RatePercent;
        if (!int.TryParse(_voicePitch.Text, out var pitch))
            pitch = _voiceSettings.PitchHertz;
        if (!int.TryParse(_voiceVolume.Text, out var volume))
            volume = _voiceSettings.VolumePercent;

        _voiceSettings = new VoiceSettings
        {
            Voice = voice,
            RatePercent = rate,
            PitchHertz = pitch,
            VolumePercent = volume,
            SceneBreakMs = _voiceSettings.SceneBreakMs,
            PauseMs = _voiceSettings.PauseMs,
            MaxChunkChars = _voiceSettings.MaxChunkChars,
            Pronunciation = _voiceSettings.Pronunciation,
        };
        VoiceMapStore.Save(_session.VoiceMapPath, _voiceSettings);
        _feedback.Flash("Voice settings saved.");
    }

    async void OnSpeakSelection(object? sender, RoutedEventArgs e)
    {
        if (_readAnythingMode)
        {
            OnSpeakReadAnything();
            return;
        }

        var selection = EditorSelectionHelper.GetSelectedText(_editor);
        if (string.IsNullOrWhiteSpace(selection))
        {
            _feedback.FlashWarning("Select text to speak.");
            return;
        }

        try
        {
            await _speechPreview.PreviewAsync(selection, _voiceSettings);
            _feedback.Flash("Speaking selection…");
        }
        catch (Exception ex)
        {
            _feedback.FlashError(ex.Message);
        }
    }

    async void OnSpeakReadAnything()
    {
        if (!_readAnything.HasDocument)
        {
            _feedback.FlashWarning("Paste or open text to speak.");
            return;
        }

        try
        {
            await _speechPreview.PreviewAsync(_readAnything.DocumentText, _voiceSettings);
            _feedback.Flash("Speaking read-anything document…");
        }
        catch (Exception ex)
        {
            _feedback.FlashError(ex.Message);
        }
    }

    void OnToggleReadAnything(object? sender, RoutedEventArgs e) =>
        SetReadAnythingMode(!_readAnythingMode);

    void SetReadAnythingMode(bool enabled)
    {
        _readAnythingMode = enabled;
        if (enabled)
            ShowLookup(_lookupQuery, readAnything: true);
        else
            ShowLookup(_lookupQuery);
    }

    void ToggleFocusMode()
    {
        if (_readAnythingMode)
            return;

        _focusMode = !_focusMode;
        ShowPage();
        _feedback.Flash(_focusMode ? "Focus mode on" : "Focus mode off");
    }

    void OnStopSpeech(object? sender, RoutedEventArgs e)
    {
        _speechPreview.Stop();
        _feedback.Flash("Speech stopped.");
    }

    void OnCheckSpelling(object? sender, RoutedEventArgs e)
    {
        if (!_spell.IsAvailable)
        {
            _feedback.FlashWarning("No Hunspell dictionary found (place en_US.aff/dic under Dictionaries).");
            return;
        }

        var text = EditorSelectionHelper.GetSelectedText(_editor);
        if (string.IsNullOrWhiteSpace(text))
            text = _editor.Text ?? string.Empty;

        var misses = _spell.FindMisspellings(text);
        if (misses.Count == 0)
            _feedback.Flash("No misspellings found.");
        else
            _feedback.FlashWarning($"{misses.Count} misspelling(s): {string.Join(", ", misses.Take(12))}{(misses.Count > 12 ? "…" : "")}");
    }

    async Task GoToChapterAsync()
    {
        if (_session.SelectedBook is null)
            return;

        var picks = _session.SelectedBook.Chapters
            .Select(c => $"{c.Id} — {c.Title}")
            .ToList();
        var chosen = await FilteredPickerDialog<string>.ShowAsync(this, "Go To Chapter", picks, s => s);
        if (chosen is null)
            return;

        var id = chosen.Split('—', 2)[0].Trim();
        var chapter = _session.SelectedBook.Chapters.FirstOrDefault(c => c.Id == id);
        if (chapter is null)
            return;

        SelectChapterInList(chapter);
        await LoadChapterAsync(chapter, skipSavePrompt: false);
    }

    void OnRefreshCatalog(object? sender, RoutedEventArgs e)
    {
        if (_session.Workspace is null)
            return;

        _session.OpenWorkspace(_session.Workspace);
        BindCatalogCombos(restoreSelection: true);
        RefreshChapterList();
        _feedback.Flash("Catalog refreshed.");
    }

    void RefreshChapterList()
    {
        var book = _session.SelectedBook;
        _suppressChapterSelection = true;
        try
        {
            _chapterList.SelectedItem = null;
            _chapterList.Items.Clear();
            if (book is null)
                return;

            var rows = book.Chapters.Select((ch, i) =>
            {
                var words = ManuscriptMetadata.CountWords(File.Exists(ch.FilePath)
                    ? (_session.SelectedChapter?.FilePath == ch.FilePath ? _session.EditorText : File.ReadAllText(ch.FilePath))
                    : string.Empty);
                var dirty = _session.IsChapterDirty(ch.FilePath) ? "*" : null;
                return new MarkedListRow(dirty, (i + 1).ToString(), ch.Title, words.ToString(), ch);
            }).ToList();

            foreach (var row in rows)
            {
                _chapterList.Items.Add(new ListBoxItem
                {
                    Content = MarkedListBox.CreateItem(row),
                    Tag = row,
                });
            }

            if (_session.SelectedChapter is not null)
            {
                foreach (var item in _chapterList.Items)
                {
                    if (item is ListBoxItem { Tag: MarkedListRow row } && row.Tag is ChapterInfo c
                        && c.Id == _session.SelectedChapter.Id)
                    {
                        _chapterList.SelectedItem = item;
                        break;
                    }
                }
            }
        }
        finally
        {
            _suppressChapterSelection = false;
        }
    }

    void UpdateChapterListMarkers()
    {
        foreach (var raw in _chapterList.Items)
        {
            if (raw is not ListBoxItem item || item.Tag is not MarkedListRow row || row.Tag is not ChapterInfo ch)
                continue;

            var dirty = _session.IsChapterDirty(ch.FilePath) ? "*" : null;
            var words = ManuscriptMetadata.CountWords(
                _session.SelectedChapter?.FilePath == ch.FilePath
                    ? _session.EditorText
                    : File.Exists(ch.FilePath) ? File.ReadAllText(ch.FilePath) : string.Empty);
            var updated = new MarkedListRow(dirty, row.Leading, ch.Title, words.ToString(), ch);
            item.Tag = updated;
            item.Content = MarkedListBox.CreateItem(updated);
        }
    }

    void RefreshJobPanel()
    {
        var rows = _jobs.Jobs.Select(job => new JobQueueRow
        {
            Title = job.Title,
            StatusLabel = job.Status.ToString(),
            Detail = job.Detail,
            LogTail = job.Log ?? job.Detail,
            CanCancel = job.Status is PublishJobStatus.Queued or PublishJobStatus.Running,
            CanOpenOutput = job.Status == PublishJobStatus.Succeeded && !string.IsNullOrWhiteSpace(job.OutputPath),
            Progress = job.Progress,
            ProgressLabel = job.ProgressLabel,
            StepProgress = job.StepProgress.Count == 0
                ? null
                : job.StepProgress.Select(c => new JobStepProgress
                {
                    Label = c.Label,
                    Progress = c.Progress,
                    StatusLabel = c.StatusLabel,
                }).Cast<IJobStepProgress>().ToList(),
            Tag = job,
        }).Cast<IJobQueueRow>().ToList();

        _jobPanel.SetJobs(rows);
    }

    void UpdateStatus()
    {
        var chapterWords = ManuscriptMetadata.CountWords(_session.EditorText);
        var bookWords = _session.SelectedBook?.Chapters.Sum(ch =>
        {
            if (_session.SelectedChapter?.FilePath == ch.FilePath)
                return ManuscriptMetadata.CountWords(_session.EditorText);
            return File.Exists(ch.FilePath)
                ? ManuscriptMetadata.CountWords(File.ReadAllText(ch.FilePath))
                : 0;
        }) ?? 0;

        var chapterLabel = _session.SelectedChapter?.Title ?? "Chapter";
        var text = $"{chapterLabel} · {chapterWords} words · book {bookWords} words";
        if (_session.IsDirty)
            text += " · unsaved";
        else if (_canPush)
            text += " · not pushed";
        _feedback.SetStatus(text);
        _surface.UpdatePageStatus(_session.IsDirty, _canPush);
    }

    void ShowLibrary()
    {
        _onLibrary = true;
        _place = StudioPlace.Library;
        _surface.ActiveMenu = "Library";
        _feedback.SetStatus(string.Empty);
        var books = new List<LibraryBookRow>();
        foreach (var series in _session.Series)
        {
            foreach (var book in series.Books)
                books.Add(new LibraryBookRow(series.Id, book.Id, book.Title, $"{series.Title} · {book.Chapters.Count} chapters"));
        }

        foreach (var book in _session.StandaloneBooks)
            books.Add(new LibraryBookRow(null, book.Id, book.Title, $"{book.Chapters.Count} chapters"));

        _surface.ShowLibrary(new LibraryPresentation
        {
            HasRepo = !string.IsNullOrWhiteSpace(_library.RepoRoot),
            RepoName = string.IsNullOrWhiteSpace(_library.RepoName) ? "Repo" : _library.RepoName,
            LocalPath = _library.RepoRoot,
            Remote = string.IsNullOrWhiteSpace(_library.Remote) ? "No remote" : _library.Remote,
            ManuscriptFolder = _library.ManuscriptFolder,
            AutomaticSrc = _library.AutomaticSrc,
            AskForFolder = _library.AskedBecauseSrcMissing && _library.ManuscriptFolder is null,
            Books = books,
        });
    }

    void ShowPage()
    {
        if (_onLibrary && _session.SelectedBook is null)
        {
            ShowLibrary();
            return;
        }

        _onLibrary = false;
        _place = StudioPlace.Page;
        _surface.ActiveMenu = null;
        var chapter = _session.SelectedChapter;
        var notes = ChapterNotes();
        string markdown = "";
        IReadOnlyList<byte[]> pages = [];
        string? note = null;
        if (_previewOpen)
        {
            var prose = _editor.Text ?? string.Empty;
            var heading = string.IsNullOrWhiteSpace(_chapterMeta.Title) ? chapter?.Title ?? "Chapter" : _chapterMeta.Title;
            markdown = string.IsNullOrWhiteSpace(heading) ? prose : $"# {heading}\n\n{prose}";
            if (_previewRender == PreviewRender.Pdf)
            {
                try
                {
                    var print = ChapterDraft.ForReading(ChapterDraft.Compose(prose, _chapterMeta));
                    pages = CachedPdf(print, heading);
                }
                catch (Exception ex)
                {
                    note = ex.Message;
                }
            }
        }

        _surface.ShowPage(new PagePresentation
        {
            ChapterLabel = chapter is null ? "Chapter" : chapter.Title,
            Title = string.IsNullOrWhiteSpace(_chapterMeta.Title) ? chapter?.Title ?? "" : _chapterMeta.Title,
            Dateline = ChapterDraft.Dateline(_chapterMeta),
            Dirty = _session.IsDirty,
            ChaptersOpen = !_focusMode,
            ShowPov = _surface.ShowPov,
            ShowLocation = _surface.ShowLocation,
            ShowDate = _surface.ShowDate,
            ShowStatusMeta = _surface.ShowStatusMeta,
            Chapters = ChapterLines(chapter),
            MarginNotes = notes,
            PreviewOpen = _previewOpen && !_focusMode,
            PreviewLayout = _previewLayout,
            PreviewRender = _previewRender,
            PreviewMarkdown = markdown,
            PreviewPages = pages,
            PreviewNote = note,
            ReferencesOpen = _refsOpen && !_previewOpen && !_focusMode,
            References = _refsOpen ? LookupHits(PassageQuery()) : [],
            CanPush = _canPush,
            CheckOpen = _checkOpen,
            SendOpen = _sendOpen,
            PushOpen = _pushOpen,
            PushDone = _pushDone,
            PushBook = _session.SelectedBook?.Title ?? "",
            PushMessage = string.IsNullOrWhiteSpace(_pushMessage)
                ? SuggestedCommitMessage()
                : _pushMessage,
            Packet = _sendOpen ? CurrentPacket() : null,
        }, _editor);
        UpdateStatus();
    }

    void TogglePreview()
    {
        if (_session.SelectedBook is null)
        {
            _feedback.FlashWarning("Enter a book first.");
            return;
        }

        _previewOpen = !_previewOpen;
        if (_previewOpen)
        {
            _refsOpen = false;
            DismissFlags();
        }

        ShowPage();
    }

    void ToggleReferences()
    {
        if (_session.SelectedBook is null)
        {
            _feedback.FlashWarning("Enter a book first.");
            return;
        }

        _refsOpen = !_refsOpen;
        if (_refsOpen)
        {
            _previewOpen = false;
            DismissFlags();
        }

        ShowPage();
    }

    void OpenCheck()
    {
        if (_session.SelectedChapter is null)
        {
            _feedback.FlashWarning("Enter a book first.");
            return;
        }

        _checkOpen = true;
        _sendOpen = false;
        _pushOpen = false;
        ShowPage();
    }

    void OpenSend() => ShowPacket();

    void OpenPush()
    {
        if (!_canPush || _session.IsDirty || _session.SelectedBook is null)
            return;
        _pushMessage = SuggestedCommitMessage();
        _pushDone = false;
        _pushOpen = true;
        _checkOpen = false;
        _sendOpen = false;
        ShowPage();
    }

    void DismissOverlay()
    {
        DismissFlags();
        if (_place == StudioPlace.Page)
            ShowPage();
    }

    void DismissFlags()
    {
        _checkOpen = false;
        _sendOpen = false;
        _pushOpen = false;
        _pushDone = false;
    }

    void ScheduleReferences()
    {
        if (!_refsOpen || _place != StudioPlace.Page)
            return;
        _refsTimer?.Stop();
        _refsTimer?.Start();
    }

    IReadOnlyList<ReferenceHit> LookupHits(string query) =>
        string.IsNullOrWhiteSpace(query) ? [] : ReferenceLookup.Search(_session.SelectedBook, query);

    string PassageQuery()
    {
        var selected = _editor.SelectedText.Trim();
        if (selected.Length > 0)
        {
            var token = selected.Split([' ', '\n', '\r', '\t', '“', '”', '"'], StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(token) && token.Length >= 4)
                return token;
        }

        var word = WordAt(_editor.Text ?? string.Empty, _editor.CaretOffset);
        if (word.Length >= 4)
            return word;
        return _chapterMeta.Location?.Trim() ?? string.Empty;
    }

    static string WordAt(string text, int offset)
    {
        if (text.Length == 0)
            return string.Empty;
        offset = Math.Clamp(offset, 0, text.Length);
        var start = Math.Min(offset, text.Length - 1);
        while (start > 0 && char.IsLetterOrDigit(text[start - 1]))
            start--;
        var end = start;
        while (end < text.Length && char.IsLetterOrDigit(text[end]))
            end++;
        return text[start..end];
    }

    List<string> ChapterNotes()
    {
        var notes = new List<string>();
        var body = _editor.Text ?? string.Empty;
        var lineNo = 0;
        foreach (var line in body.Replace("\r\n", "\n").Split('\n'))
        {
            lineNo++;
            if (line.Contains("TK", StringComparison.Ordinal) || line.Contains("TODO", StringComparison.Ordinal))
                notes.Add($"Line {lineNo}: TK");
        }

        foreach (var word in _spell.FindMisspellings(body).Take(6))
            notes.Add($"Unfamiliar word · {word}");
        return notes;
    }

    List<ChapterLine> ChapterLines(ChapterInfo? current)
    {
        var rows = new List<ChapterLine>();
        var chapters = _session.SelectedBook?.Chapters ?? [];
        var number = 1;
        foreach (var chapter in chapters)
        {
            var meta = chapter.Id == current?.Id
                ? _chapterMeta
                : MetaFor(chapter);
            var when = string.Join(" · ", new[] { meta.Date, meta.Time }.Where(part => !string.IsNullOrWhiteSpace(part)));
            if (string.IsNullOrWhiteSpace(when))
                when = "No date";
            rows.Add(new ChapterLine(
                number.ToString("00"),
                string.IsNullOrWhiteSpace(meta.Title) ? chapter.Title : meta.Title,
                chapter.Id,
                current is not null && chapter.Id == current.Id,
                meta.Pov ?? "",
                meta.Location ?? "",
                when,
                meta.Status ?? ""));
            number++;
        }

        return rows;
    }

    static ManuscriptChapterMetadata MetaFor(ChapterInfo chapter)
    {
        if (!File.Exists(chapter.FilePath))
            return new ManuscriptChapterMetadata();
        try
        {
            return ChapterDraft.Open(File.ReadAllText(chapter.FilePath)).Meta;
        }
        catch
        {
            return new ManuscriptChapterMetadata();
        }
    }

    IReadOnlyList<byte[]> CachedPdf(string print, string title)
    {
        var key = title + "\n" + print;
        if (key == _pdfKey)
            return _pdfPages;
        _pdfPages = BookPdfWriter.RenderChapterPngs(print, title, _printSettings, readerWatermark: null, includeCover: false);
        _pdfKey = key;
        return _pdfPages;
    }

    string SuggestedCommitMessage()
    {
        var book = _session.SelectedBook?.Title ?? "Book";
        var chapter = _session.SelectedChapter?.Title;
        return string.IsNullOrWhiteSpace(chapter) ? book : $"{book}: {chapter}";
    }

    PacketPresentation? CurrentPacket()
    {
        var book = _session.SelectedBook;
        if (book is null)
            return null;
        IReadOnlyList<byte[]> pages = [];
        if (_packetCreated && !string.IsNullOrWhiteSpace(_packetOutput) && File.Exists(_packetOutput))
        {
            try
            {
                pages = BookPdfWriter.RenderChapterPngs(
                    PacketMarkdown(book),
                    book.Title,
                    _printSettings,
                    string.IsNullOrWhiteSpace(_packetReader) ? null : _packetReader,
                    includeCover: false);
            }
            catch (Exception ex)
            {
                _feedback.FlashError(ex.Message);
            }
        }

        return new PacketPresentation
        {
            BookTitle = book.Title,
            ThisChapter = !_packetChosen && !_packetWhole,
            ChosenChapters = _packetChosen,
            WholeBook = _packetWhole,
            Chapters = book.Chapters.Select(ch => (ch.Id, ch.Title, _packetChapterIds.Contains(ch.Id))).ToList(),
            Reader = _packetReader,
            IncludeCover = _printSettings.IncludeCover,
            Created = _packetCreated,
            OutputPath = _packetOutput,
            Pages = pages,
        };
    }

    void RefreshPushAvailability()
    {
        var repo = _library.RepoRoot;
        var book = _session.SelectedBook;
        if (_session.IsDirty || book is null || string.IsNullOrWhiteSpace(repo) || !Directory.Exists(repo))
        {
            _canPush = false;
            return;
        }

        var bookDir = book.DirectoryPath;
        _ = Task.Run(() =>
        {
            var can = false;
            try
            {
                var status = _git.GetStatus(repo, lite: true);
                var relative = Path.GetRelativePath(repo, bookDir).Replace('\\', '/');
                can = status.DirtyFiles.Any(line => BookPath(line, relative));
            }
            catch
            {
                can = false;
            }

            Dispatcher.UIThread.Post(() =>
            {
                if (_canPush == can)
                    return;
                _canPush = can;
                if (_place == StudioPlace.Page && !_pushOpen)
                    ShowPage();
            });
        });
    }

    static bool BookPath(string porcelain, string relative)
    {
        if (porcelain.Length < 4 || string.IsNullOrWhiteSpace(relative) || relative == ".")
            return false;
        var path = porcelain[3..].Trim();
        if (path.Length >= 2 && path[0] == '"' && path[^1] == '"')
            path = path[1..^1];
        var arrow = path.LastIndexOf(" -> ", StringComparison.Ordinal);
        if (arrow >= 0)
            path = path[(arrow + 4)..];
        path = path.Replace('\\', '/');
        relative = relative.Trim('/');
        return path.Equals(relative, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(relative + "/", StringComparison.OrdinalIgnoreCase);
    }

    async Task CommitAndPushAsync()
    {
        var book = _session.SelectedBook;
        var repo = _library.RepoRoot;
        var message = string.IsNullOrWhiteSpace(_surface.PushDraft) ? _pushMessage : _surface.PushDraft.Trim();
        if (book is null || string.IsNullOrWhiteSpace(repo))
            return;
        if (string.IsNullOrWhiteSpace(message))
        {
            _feedback.FlashWarning("A commit message is required.");
            return;
        }

        if (_session.IsDirty)
        {
            _feedback.FlashWarning("Save the chapter before pushing.");
            return;
        }

        _pushMessage = message;
        _feedback.SetBusy("Pushing…");
        try
        {
            var result = await Task.Run(() => _git.Checkpoint(
                repo,
                message,
                new CheckpointOptions { Pathspecs = [book.DirectoryPath], Push = true })).ConfigureAwait(true);
            _feedback.ClearBusy();
            if (!result.Ok)
            {
                _feedback.FlashError(result.Message);
                return;
            }

            _canPush = false;
            _pushDone = true;
            _pushOpen = true;
            ShowPage();
            _feedback.Flash("Committed and pushed.");
        }
        catch (Exception ex)
        {
            _feedback.ClearBusy();
            _feedback.FlashError(ex.Message);
        }
    }

    void ShowLookup(string query, string? reading = null, bool readAnything = false)
    {
        _lookupQuery = query;
        _place = StudioPlace.Lookup;
        var hits = string.IsNullOrWhiteSpace(query)
            ? []
            : ReferenceLookup.Search(_session.SelectedBook, query);
        var prose = _editor.Text ?? string.Empty;
        if (prose.Length > 280)
            prose = prose[..280];
        _surface.ShowLookup(new LookupPresentation
        {
            Query = query,
            Prose = prose,
            Hits = hits,
            Reading = reading,
            ReadAnything = readAnything,
        }, readAnything ? _readAnything : null);
    }

    void ShowIndex()
    {
        if (_session.SelectedBook is null)
        {
            _feedback.FlashWarning("Enter a book first.");
            return;
        }

        var rows = IndexCatalog.Build(_session.SelectedBook, _indexLens);
        _place = StudioPlace.Index;
        _surface.ActiveMenu = "Index";
        DismissFlags();
        _surface.ShowIndex(_session.SelectedBook.Title, _indexLens, rows);
    }

    void ShowPacket()
    {
        if (_session.SelectedBook is null)
        {
            _feedback.FlashWarning("Enter a book first.");
            return;
        }

        _sendOpen = true;
        _checkOpen = false;
        _pushOpen = false;
        ShowPage();
    }

    void CreatePacket()
    {
        var book = _session.SelectedBook;
        if (book is null)
            return;

        try
        {
            var markdown = PacketMarkdown(book);
            var dir = Path.Combine(_session.WriterRoot, "out");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"{book.Id}-packet.pdf");
            BookPdfWriter.WriteChapterPdf(
                markdown,
                book.Title,
                path,
                _printSettings,
                string.IsNullOrWhiteSpace(_packetReader) ? null : _packetReader,
                _printSettings.IncludeCover);
            _packetOutput = path;
            _packetCreated = true;
            ShowPacket();
            _feedback.Flash("PDF written.");
        }
        catch (Exception ex)
        {
            _feedback.FlashError(ex.Message);
        }
    }

    string PacketMarkdown(BookInfo book)
    {
        IEnumerable<ChapterInfo> chapters = book.Chapters;
        if (!_packetWhole)
        {
            if (_packetChosen)
                chapters = book.Chapters.Where(ch => _packetChapterIds.Contains(ch.Id));
            else if (_session.SelectedChapter is not null)
                chapters = [ _session.SelectedChapter ];
        }

        var builder = new StringBuilder();
        foreach (var chapter in chapters)
        {
            if (_session.SelectedChapter is not null
                && chapter.Id == _session.SelectedChapter.Id)
                builder.AppendLine(ChapterDraft.Compose(_editor.Text ?? string.Empty, _chapterMeta));
            else if (File.Exists(chapter.FilePath))
                builder.AppendLine(File.ReadAllText(chapter.FilePath));
            builder.AppendLine();
        }

        var markdown = builder.ToString().Trim();
        return markdown.Length == 0 ? "# Empty\n" : markdown;
    }

    async Task EnterBookAsync(BookPick pick)
    {
        BookInfo? book = null;
        if (pick.SeriesId is null)
        {
            book = _session.StandaloneBooks.FirstOrDefault(b => b.Id == pick.BookId);
            if (book is null)
                return;
            _session.SelectStandaloneBook(book);
        }
        else
        {
            var series = _session.Series.FirstOrDefault(s => s.Id == pick.SeriesId);
            book = series?.Books.FirstOrDefault(b => b.Id == pick.BookId);
            if (series is null || book is null)
                return;
            _session.SelectSeries(series);
            _session.SelectBook(book);
        }

        _settings.Settings.LastSeriesId = pick.SeriesId;
        _settings.Settings.LastBookId = book.Id;
        _settings.Save();
        _onLibrary = false;
        var chapter = book.Chapters.FirstOrDefault(c =>
                c.Id.Equals(_settings.Settings.LastChapterId, StringComparison.OrdinalIgnoreCase))
            ?? book.Chapters.FirstOrDefault();
        if (chapter is null)
        {
            _editor.Text = string.Empty;
            ShowPage();
            return;
        }

        await LoadChapterAsync(chapter, skipSavePrompt: true);
    }

    async Task CreateBookAsync()
    {
        if (_library.ManuscriptFolder is null)
        {
            _feedback.FlashWarning("Choose the manuscript folder first.");
            return;
        }

        var title = await PromptDialog.AskAsync(this, "New book", "Book title");
        if (string.IsNullOrWhiteSpace(title))
            return;

        LibrarySelection.CreateBook(_library.RepoRoot, _library.ManuscriptFolder, title);
        await OpenLibraryRootAsync(_library.RepoRoot, enterLastBook: false);
        _feedback.Flash("Book created.");
    }

    async Task ChooseManuscriptFolderAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Manuscript folder",
            AllowMultiple = false,
        });
        if (folders.Count == 0)
            return;

        _settings.Settings.ManuscriptFolder = folders[0].Path.LocalPath;
        _settings.Settings.ManuscriptFolderIsAutomatic = false;
        _settings.Save();
        await OpenLibraryRootAsync(_settings.Settings.RepoRoot ?? folders[0].Path.LocalPath, enterLastBook: false);
    }

    void ApplyEditorSettings()
    {
        _editor.BaseFontSize = _settings.Settings.EditorFontSize;
        _editor.ZoomScale = _settings.Settings.EditorZoom;
    }

    static Button Button(string label, EventHandler<RoutedEventArgs> click, string? tooltip = null)
    {
        var btn = new Button { Content = label };
        if (tooltip is not null)
            ToolTip.SetTip(btn, tooltip);
        btn.Click += click;
        return btn;
    }

    static Control Labeled(string label, Control input)
    {
        return new StackPanel
        {
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = label, Opacity = 0.75, FontSize = 11 },
                input,
            },
        };
    }

    static int CountOccurrences(string text, string query)
    {
        var count = 0;
        var idx = 0;
        while ((idx = text.IndexOf(query, idx, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            count++;
            idx += query.Length;
        }

        return count;
    }

    static void ShellOpen(string path)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true,
            });
        }
        catch
        {
            // Ignore shell open failures.
        }
    }

    sealed record SearchHit(string Title, string FilePath, int Occurrences);

    enum StudioPlace
    {
        Library,
        Page,
        Preview,
        Lookup,
        Index,
        Packet,
    }
}
