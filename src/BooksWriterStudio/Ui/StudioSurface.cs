using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using BooksWriterStudio.Services;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Avalonia.Markdown;
using Novolis.Avalonia.StarMap;
using Novolis.Avalonia.Work;
using Novolis.Work;

namespace BooksWriterStudio.Ui;

/// <summary>One place at a time: library, page, preview, lookup, index, packet.</summary>
internal sealed class StudioSurface : UserControl
{
    readonly MarkdownPreviewPane _markdown = new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch,
    };
    readonly ChapterRail _chapters = new();
    readonly PdfPreview _pdf;

    Button? _saveButton;
    Button? _pushButton;
    TextBlock? _zoomReadout;
    StackPanel? _refsList;
    string _pushDraft = "";
    double _previewZoom = MarkdownZoom.Default;
    bool _syncZoom;
    IReadOnlyDictionary<string, WorkIssueActivity> _issueActivity =
        new Dictionary<string, WorkIssueActivity>(StringComparer.OrdinalIgnoreCase);

    public bool ShowPov { get; private set; } = true;
    public bool ShowLocation { get; private set; } = true;
    public bool ShowDate { get; private set; } = true;
    public bool ShowStatusMeta { get; private set; }
    public bool ShowLineNumbers { get; private set; }
    public bool HighlightCurrentLine { get; private set; }
    public string? ActiveMenu { get; set; }
    public string PushDraft => _pushDraft;
    public WorkBoard Board { get; } = new();
    public WorkCommitBar CommitBar { get; } = new();

    public void RestoreEditorView(bool showLineNumbers, bool highlightCurrentLine)
    {
        ShowLineNumbers = showLineNumbers;
        HighlightCurrentLine = highlightCurrentLine;
    }

    public event EventHandler? SaveRequested;
    // Null selects the visible chapter; packet viewers supply their original output path.
    public event EventHandler<string?>? SavePdfRequested;
    public event EventHandler? PreviewRequested;
    public event EventHandler? SpeakRequested;
    public event EventHandler? LookupRequested;
    public event EventHandler? ChartRequested;
    public event EventHandler? ChartNeighborsRequested;
    public event EventHandler? CheckRequested;
    public event EventHandler? SendRequested;
    public event EventHandler? IndexRequested;
    public event EventHandler? LibraryRequested;
    public event EventHandler? CartographyRequested;
    public event EventHandler? CloseRequested;
    public event EventHandler<string>? ChapterChosen;
    public event EventHandler<(string Path, bool Before)>? InsertChapterRequested;
    public event EventHandler<BookPick>? EnterBookRequested;
    public event EventHandler? NewBookRequested;
    public event EventHandler? ChooseRepoRequested;
    public event EventHandler? ChooseFolderRequested;
    public event EventHandler<PreviewLayout>? LayoutRequested;
    public event EventHandler<PreviewRender>? RenderRequested;
    public event EventHandler<string>? LookupQueryRequested;
    public event EventHandler<ReferenceHit>? ReferenceChosen;
    public event EventHandler? ReadAnythingRequested;
    public event EventHandler<IndexLens>? LensRequested;
    public event EventHandler<StudioIndexRow>? IndexRowChosen;
    public event EventHandler? PacketThisChapterRequested;
    public event EventHandler? PacketChosenRequested;
    public event EventHandler? PacketWholeBookRequested;
    public event EventHandler<string>? PacketChapterToggled;
    public event EventHandler<string>? ReaderChanged;
    public event EventHandler? CreatePacketRequested;
    public event EventHandler? OpenPacketRequested;
    public event EventHandler? PushRequested;
    public event EventHandler? PushCommitRequested;
    public event EventHandler? WorkRequested;
    public event EventHandler? DismissOverlayRequested;
    public event EventHandler? ChapterListViewChanged;
    public event EventHandler? EditorViewChanged;
    public event EventHandler? WorkBackRequested;
    public event EventHandler<string>? WorkingUnpinRequested;
    public event EventHandler<string>? JourneyFactRequested;
    public event EventHandler<int>? JourneyChapterRequested;
    public event EventHandler? CanonProblemsRequested;
    public event EventHandler<ColumnWidths>? ColumnsResized;
    public event EventHandler? IssueSelectionChanged;
    public event EventHandler<DateSkewRequest>? DatesSkewed;
    public event EventHandler? ThemeRefreshRequested;

    string? _openIssueId;
    double _issueHeight = 200;

    public StudioSurface()
    {
        GraphicalProfileBinding.Bind(this, BackgroundProperty, GraphicalProfile.BackgroundResourceKey);
        _pdf = PdfViewer(packetPath: null);
        _chapters.ChapterChosen += (_, id) => ChapterChosen?.Invoke(this, id);
        _chapters.InsertRequested += (_, where) => InsertChapterRequested?.Invoke(this, where);
        _chapters.ColumnsButton.Flyout = new Flyout { Content = ColumnsMenu() };
        _markdown.ZoomScaleChanged += (_, scale) => SetPreviewZoom(scale);
        _pdf.ZoomChanged += (_, scale) => SetPreviewZoom(scale);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (Application.Current is { } app)
            app.ActualThemeVariantChanged += OnThemeVariantChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (Application.Current is { } app)
            app.ActualThemeVariantChanged -= OnThemeVariantChanged;
        base.OnDetachedFromVisualTree(e);
    }

    void OnThemeVariantChanged(object? sender, EventArgs e)
    {
        _chapters.RefreshTheme();
        ThemeRefreshRequested?.Invoke(this, EventArgs.Empty);
    }

    public void UpdatePageStatus(bool dirty, bool canPush)
    {
        if (_saveButton is not null)
        {
            _saveButton.Background = dirty ? GraphicalProfile.ActionBrush : Brushes.Transparent;
            Paint(_saveButton, dirty ? GraphicalProfile.OnActionBrush : GraphicalProfile.TextBrush);
        }

        if (_pushButton is not null)
            _pushButton.IsVisible = canPush && !dirty;
    }

    public void UpdateReferences(IReadOnlyList<ReferenceHit> hits, string? openPath)
    {
        if (_refsList is null)
            return;
        FillReferences(_refsList, hits, openPath);
    }

    public void ShowLibrary(LibraryPresentation model)
    {
        _saveButton = null;
        var stack = new StackPanel { Margin = new Thickness(28, 24), Spacing = 8 };
        stack.Children.Add(Title("Independent tools"));
        stack.Children.Add(Muted("Workspaces that do not read or modify the books repository."));
        stack.Children.Add(Primary("Cartography", (_, _) => CartographyRequested?.Invoke(this, EventArgs.Empty)));
        stack.Children.Add(new Border { Height = 8 });
        if (!model.HasRepo)
        {
            stack.Children.Add(Title("Choose a repo"));
            stack.Children.Add(Muted("Local checkout. The remote shows once the repo is open."));
            stack.Children.Add(Primary("Choose repo", (_, _) => ChooseRepoRequested?.Invoke(this, EventArgs.Empty)));
            Present(new ScrollViewer { Content = stack });
            return;
        }

        stack.Children.Add(Muted("Repo"));
        stack.Children.Add(Title(model.RepoName));
        stack.Children.Add(Body($"Local · {model.LocalPath}"));
        stack.Children.Add(Muted($"Remote · {model.Remote}"));
        stack.Children.Add(new Border { Height = 8 });
        stack.Children.Add(Muted("Manuscripts"));
        if (model.AskForFolder && model.ManuscriptFolder is null)
        {
            stack.Children.Add(Title("Where are the manuscripts?"));
            stack.Children.Add(Muted("src is not in this repo."));
            stack.Children.Add(Primary("Choose folder", (_, _) => ChooseFolderRequested?.Invoke(this, EventArgs.Empty)));
            Present(new ScrollViewer { Content = stack });
            return;
        }

        stack.Children.Add(Body(model.ManuscriptFolder ?? ""));
        stack.Children.Add(Muted(model.AutomaticSrc
            ? "Chosen because src is in the repo · Change folder"
            : "Change folder"));
        var change = Quiet("Change folder");
        change.Click += (_, _) => ChooseFolderRequested?.Invoke(this, EventArgs.Empty);
        stack.Children.Add(change);

        foreach (var book in model.Books)
        {
            stack.Children.Add(new TextBlock
            {
                Text = book.Title,
                Foreground = GraphicalProfile.TextBrush,
                FontSize = 14,
                Margin = new Thickness(0, 8, 0, 0),
            });
            stack.Children.Add(Muted(book.Detail));
            var enter = Primary($"Enter {book.Title}", (_, _) =>
                EnterBookRequested?.Invoke(this, new BookPick(book.SeriesId, book.BookId)));
            stack.Children.Add(enter);
        }

        stack.Children.Add(Quiet("New book", (_, _) => NewBookRequested?.Invoke(this, EventArgs.Empty)));
        Present(new ScrollViewer { Content = stack });
        _saveButton = null;
    }

    public void ShowCartography(CartographyWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        _saveButton = null;
        Present(workspace);
    }

    public void ShowPage(PagePresentation model, Control editor)
    {
        _refsList = null;
        ShowPov = model.ShowPov;
        ShowLocation = model.ShowLocation;
        ShowDate = model.ShowDate;
        ShowStatusMeta = model.ShowStatusMeta;
        _issueActivity = model.IssueActivity;

        var (bar, actions) = Bar(model.ChapterLabel);
        actions.Children.Add(Choice("Reader view", model.Room == EditorRoom.Reader, (_, _) => PreviewRequested?.Invoke(this, EventArgs.Empty)));
        actions.Children.Add(Choice("Journey", model.Room == EditorRoom.Journey, (_, _) => ChartRequested?.Invoke(this, EventArgs.Empty)));
        actions.Children.Add(Choice("Chapter pages", model.Room == EditorRoom.ChapterPage, (_, _) => LookupRequested?.Invoke(this, EventArgs.Empty)));
        actions.Children.Add(Quiet("Read aloud", (_, _) => SpeakRequested?.Invoke(this, EventArgs.Empty)));
        var save = model.Dirty
            ? Primary("Save", (_, _) => SaveRequested?.Invoke(this, EventArgs.Empty))
            : Quiet("Save", (_, _) => SaveRequested?.Invoke(this, EventArgs.Empty));
        _saveButton = save;
        actions.Children.Add(save);
        var push = Quiet("Commit", (_, _) => PushRequested?.Invoke(this, EventArgs.Empty));
        push.IsVisible = model.CanPush && !model.Dirty;
        _pushButton = push;
        actions.Children.Add(push);
        var menu = BuildMenu();
        if (Content is not PageFrame frame)
        {
            Detach(_chapters);
            frame = new PageFrame(menu, _chapters);
            frame.ColumnsResized += (_, widths) => ColumnsResized?.Invoke(this, widths);
            Content = frame;
        }
        else
            frame.SetMenu(menu);
        var fullReader = model.Room == EditorRoom.Reader && model.PreviewLayout == PreviewLayout.Full;
        var draftOpen = !fullReader;
        var tool = model.Room switch
        {
            EditorRoom.Reader => PageFrame.ToolWidth.Half,
            EditorRoom.Journey => PageFrame.ToolWidth.Half,
            EditorRoom.Canon => PageFrame.ToolWidth.Half,
            EditorRoom.ChapterPage when !string.IsNullOrWhiteSpace(model.ReferenceReading) => PageFrame.ToolWidth.Half,
            EditorRoom.ChapterPage => PageFrame.ToolWidth.Names,
            _ => PageFrame.ToolWidth.None,
        };
        var slots = frame.Begin(bar, model.ChaptersOpen, draftOpen, tool != PageFrame.ToolWidth.None, model.RailWidth, model.ToolWidth);
        if (model.ChaptersOpen)
        {
            _chapters.Show(
                model.Chapters,
                model.ShowPov,
                model.ShowLocation,
                model.ShowDate,
                model.ShowStatusMeta);
        }

        Detach(editor);
        if (draftOpen)
        {
            var draft = DraftColumn(model, editor);
            Grid.SetColumn(draft, slots.Draft);
            frame.Columns.Children.Add(draft);
        }

        if (tool != PageFrame.ToolWidth.None)
        {
            var host = new Border
            {
                BorderBrush = GraphicalProfile.BorderBrush,
                BorderThickness = new Thickness(1, 0, 0, 0),
                Child = Beside(model),
            };
            Grid.SetColumn(host, slots.Tool);
            frame.Columns.Children.Add(host);
        }

        frame.ShowOverlay(Overlay(model));
    }

    Control Beside(PagePresentation model)
    {
        if (model.Room == EditorRoom.Reader)
            return ReaderRoom(model);
        if (model.Room == EditorRoom.Canon)
            return CanonRoom(model);
        if (model.Room == EditorRoom.Journey)
            return model.Chart is { } chart
                ? JourneyRoom(chart, model.ChartNeighbors)
                : new TextBlock
                {
                    Text = "No journey yet.",
                    Margin = new Thickness(16),
                    Foreground = GraphicalProfile.TextBrush,
                };
        return ChapterPagesColumn(model);
    }

    Control DraftColumn(PagePresentation model, Control editor)
    {
        var draft = DraftRoom(model, editor);
        if (model.InProgressChrome.Count == 0)
            return draft;
        var open = model.InProgressChrome.FirstOrDefault(issue => issue.Id.Value == _openIssueId);
        if (open is null)
        {
            _openIssueId = null;
            var dock = new DockPanel { LastChildFill = true };
            var titles = IssueTitles(model);
            Pin(titles, Dock.Bottom);
            dock.Children.Add(titles);
            dock.Children.Add(draft);
            return dock;
        }

        var grid = new Grid
        {
            RowDefinitions = new RowDefinitions($"*,6,{Math.Clamp(_issueHeight, 96, 520)}"),
        };
        grid.RowDefinitions[2].MinHeight = 96;
        grid.RowDefinitions[2].MaxHeight = 520;
        Grid.SetRow(draft, 0);
        var split = new GridSplitter
        {
            Height = 6,
            ResizeDirection = GridResizeDirection.Rows,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Background = GraphicalProfile.BorderBrush,
        };
        split.PointerReleased += (_, _) =>
        {
            if (grid.RowDefinitions[2].Height.IsAbsolute)
                _issueHeight = grid.RowDefinitions[2].Height.Value;
        };
        Grid.SetRow(split, 1);
        var issue = IssueStrip(model, open);
        Grid.SetRow(issue, 2);
        grid.Children.Add(draft);
        grid.Children.Add(split);
        grid.Children.Add(issue);
        return grid;
    }

    Control IssueTitles(PagePresentation model)
    {
        var titles = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 4) };
        foreach (var issue in model.InProgressChrome)
        {
            var id = issue.Id.Value;
            var label = "#" + id + " " + issue.Title;
            titles.Children.Add(Choice(label, id == _openIssueId, (_, _) => SelectIssue(id)));
        }

        return new Border
        {
            BorderBrush = GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Background = GraphicalProfile.SurfaceBrush,
            Child = titles,
        };
    }

    Control IssueStrip(PagePresentation model, WorkIssue open)
    {
        var root = new DockPanel { LastChildFill = true };
        var titles = IssueTitles(model);
        Pin(titles, Dock.Top);
        root.Children.Add(titles);
        var unpin = Quiet("Unpin", (_, _) => WorkingUnpinRequested?.Invoke(this, open.Id.Value));
        unpin.HorizontalAlignment = HorizontalAlignment.Left;
        unpin.Margin = new Thickness(8, 0, 8, 4);
        Pin(unpin, Dock.Bottom);
        root.Children.Add(unpin);
        var activity = _issueActivity.TryGetValue(open.Id.Value, out var found) ? found : WorkIssueActivity.None;
        var preview = new MarkdownPreviewPane
        {
            SideMarginFraction = 0,
            Markdown = IssueMarkdown(open, activity),
        };
        preview.LinkClicked += (_, link) => OpenLink(link);
        root.Children.Add(preview);
        return root;
    }

    static string IssueMarkdown(WorkIssue open, WorkIssueActivity activity)
    {
        var text = string.IsNullOrWhiteSpace(open.Body)
            ? "No instructions on this issue."
            : open.Body.Replace("\r\n", "\n", StringComparison.Ordinal);
        var links = new List<string>();
        foreach (var check in activity.Checks)
            links.Add(LinkLine($"{check.Name} — {check.Conclusion}", check.Url));
        foreach (var release in activity.Releases)
            links.Add(LinkLine(release.Title, release.Url));
        if (links.Count == 0)
            return text;
        return text + "\n\n" + string.Join("\n", links);
    }

    static string LinkLine(string label, string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return label;
        var safe = label.Replace("[", "", StringComparison.Ordinal).Replace("]", "", StringComparison.Ordinal);
        return $"[{safe}]({url})";
    }

    static void OpenLink(string link)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
            return;
        Process.Start(new ProcessStartInfo(uri.AbsoluteUri)
        {
            UseShellExecute = true,
            CreateNoWindow = true,
        });
    }

    void SelectIssue(string id)
    {
        _openIssueId = string.Equals(_openIssueId, id, StringComparison.Ordinal) ? null : id;
        IssueSelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    Control DraftRoom(PagePresentation model, Control editor)
    {
        var body = new DockPanel { LastChildFill = true, Margin = new Thickness(16, 12) };
        var title = new TextBlock
        {
            Text = model.Title,
            FontSize = 16,
            Foreground = GraphicalProfile.TextBrush,
        };
        Pin(title, Dock.Top);
        body.Children.Add(title);
        var dateline = new TextBlock
        {
            Text = model.Dateline,
            Foreground = GraphicalProfile.TextBrush,
            Opacity = 0.62,
            FontSize = 12,
            Margin = new Thickness(0, 2, 0, 10),
        };
        Pin(dateline, Dock.Top);
        body.Children.Add(dateline);
        Adopt(editor, body);
        return body;
    }

    Control ReaderRoom(PagePresentation model)
    {
        var preview = new DockPanel { LastChildFill = true };
        var tools = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(8, 6),
        };
        tools.Children.Add(Choice("Split", model.PreviewLayout == PreviewLayout.Split, (_, _) => LayoutRequested?.Invoke(this, PreviewLayout.Split)));
        tools.Children.Add(Choice("Full", model.PreviewLayout == PreviewLayout.Full, (_, _) => LayoutRequested?.Invoke(this, PreviewLayout.Full)));
        tools.Children.Add(Choice("Markdown", model.PreviewRender == PreviewRender.Markdown, (_, _) => RenderRequested?.Invoke(this, PreviewRender.Markdown)));
        tools.Children.Add(Choice("PDF", model.PreviewRender == PreviewRender.Pdf, (_, _) => RenderRequested?.Invoke(this, PreviewRender.Pdf)));
        tools.Children.Add(ZoomTools());
        Pin(tools, Dock.Top);
        preview.Children.Add(tools);
        preview.Children.Add(model.PreviewRender == PreviewRender.Pdf
            ? LivePdf(model.PreviewPages, model.PreviewNote)
            : MarkdownView(model.PreviewMarkdown));
        return preview;
    }

    Control ChapterPageRoom(string? reading)
    {
        if (string.IsNullOrWhiteSpace(reading))
            return new TextBlock
            {
                Text = "Choose a chapter page.",
                Margin = new Thickness(16),
                Foreground = GraphicalProfile.TextBrush,
            };
        return MarkdownView(reading);
    }

    Control ChapterPagesColumn(PagePresentation model)
    {
        var root = new DockPanel { LastChildFill = true };
        var names = new StackPanel { Margin = new Thickness(12, 8, 12, 8), Spacing = 8 };
        names.Children.Add(Muted("Chapter pages"));
        _refsList = new StackPanel { Spacing = 2 };
        FillReferences(_refsList, model.References, model.OpenReferencePath);
        names.Children.Add(_refsList);
        var list = new ScrollViewer
        {
            Content = names,
            MaxHeight = string.IsNullOrWhiteSpace(model.ReferenceReading) ? double.PositiveInfinity : 220,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };
        Pin(list, Dock.Top);
        root.Children.Add(list);
        if (!string.IsNullOrWhiteSpace(model.ReferenceReading))
            root.Children.Add(ChapterPageRoom(model.ReferenceReading));
        return root;
    }

    Control ColumnsMenu()
    {
        var menu = new StackPanel { Spacing = 6, MinWidth = 180 };
        menu.Children.Add(Muted("Chapter list"));
        menu.Children.Add(ViewToggle("Point of view", ShowPov, value => ShowPov = value, editor: false));
        menu.Children.Add(ViewToggle("Place", ShowLocation, value => ShowLocation = value, editor: false));
        menu.Children.Add(ViewToggle("Date", ShowDate, value => ShowDate = value, editor: false));
        menu.Children.Add(ViewToggle("Status", ShowStatusMeta, value => ShowStatusMeta = value, editor: false));
        menu.Children.Add(Muted("Draft"));
        menu.Children.Add(ViewToggle("Line numbers", ShowLineNumbers, value => ShowLineNumbers = value, editor: true));
        menu.Children.Add(ViewToggle("Current line", HighlightCurrentLine, value => HighlightCurrentLine = value, editor: true));
        return menu;
    }

    public void ShowPreview(PreviewPresentation model, Control? source)
    {
        _saveButton = null;
        var root = new DockPanel { LastChildFill = true };
        var (bar, actions) = Bar(model.ChapterLabel);
        actions.Children.Add(Choice("Full", model.Layout == PreviewLayout.Full, (_, _) => LayoutRequested?.Invoke(this, PreviewLayout.Full)));
        actions.Children.Add(Choice("Split", model.Layout == PreviewLayout.Split, (_, _) => LayoutRequested?.Invoke(this, PreviewLayout.Split)));
        actions.Children.Add(Choice("Markdown", model.Render == PreviewRender.Markdown, (_, _) => RenderRequested?.Invoke(this, PreviewRender.Markdown)));
        actions.Children.Add(Choice("PDF", model.Render == PreviewRender.Pdf, (_, _) => RenderRequested?.Invoke(this, PreviewRender.Pdf)));
        actions.Children.Add(ZoomTools());
        actions.Children.Add(Quiet("Close", (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty)));
        Pin(bar, Dock.Top);
        root.Children.Add(bar);

        Control render = model.Render == PreviewRender.Pdf
            ? LivePdf(model.PdfPages, model.Note)
            : MarkdownView(model.Markdown);

        if (model.Layout == PreviewLayout.Split && source is not null)
        {
            var split = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
            var left = new Border
            {
                BorderBrush = GraphicalProfile.BorderBrush,
                BorderThickness = new Thickness(0, 0, 1, 0),
                Child = new DockPanel(),
            };
            Adopt(source, (DockPanel)left.Child);
            Grid.SetColumn(left, 0);
            Grid.SetColumn(render, 1);
            split.Children.Add(left);
            split.Children.Add(render);
            root.Children.Add(split);
        }
        else
        {
            root.Children.Add(render);
        }

        Present(root);
    }

    public void ShowLookup(LookupPresentation model, Control? readAnything)
    {
        _saveButton = null;
        var root = new Grid { ColumnDefinitions = new ColumnDefinitions("*,320") };
        var prose = new StackPanel { Margin = new Thickness(20, 16) };
        prose.Children.Add(Body(model.Prose));
        prose.Children.Add(Muted("Caret stays in this sentence."));
        root.Children.Add(prose);

        var side = new StackPanel
        {
            Margin = new Thickness(12),
            Spacing = 8,
            Background = GraphicalProfile.SurfaceBrush,
        };
        var query = new TextBox { Text = model.Query, PlaceholderText = "Search references" };
        query.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
                LookupQueryRequested?.Invoke(this, query.Text ?? string.Empty);
        };
        side.Children.Add(query);
        side.Children.Add(Quiet("Search", (_, _) => LookupQueryRequested?.Invoke(this, query.Text ?? string.Empty)));
        if (model.Hits.Count == 0)
            side.Children.Add(Muted("No matching reference yet."));
        foreach (var hit in model.Hits)
        {
            var button = new Button
            {
                Background = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Content = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = hit.Title, Foreground = GraphicalProfile.TextBrush },
                        new TextBlock { Text = hit.SetTitle, Foreground = GraphicalProfile.MutedBrush, FontSize = 11 },
                        new TextBlock { Text = hit.Excerpt, Foreground = GraphicalProfile.TextBrush, TextWrapping = TextWrapping.Wrap, FontSize = 12 },
                    },
                },
            };
            var chosen = hit;
            button.Click += (_, _) => ReferenceChosen?.Invoke(this, chosen);
            side.Children.Add(button);
        }

        if (!string.IsNullOrWhiteSpace(model.Reading))
            side.Children.Add(Body(model.Reading));
        side.Children.Add(Quiet("Read a file outside the library", (_, _) => ReadAnythingRequested?.Invoke(this, EventArgs.Empty)));
        if (model.ReadAnything && readAnything is not null)
        {
            Adopt(readAnything, side);
        }

        var host = new Border
        {
            BorderBrush = GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(1, 0, 0, 0),
            Child = new ScrollViewer { Content = side },
        };
        Grid.SetColumn(host, 1);
        root.Children.Add(host);
        Present(root);
    }

    public void ShowWork(IReadOnlyList<WorkIssue> inProgressChrome)
    {
        _ = inProgressChrome;
        _saveButton = null;
        ActiveMenu = "Issues";
        var root = new DockPanel { LastChildFill = true };
        var back = new Border
        {
            BorderBrush = GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Background = GraphicalProfile.SurfaceBrush,
            Child = Quiet("Back to writing", (_, _) => WorkBackRequested?.Invoke(this, EventArgs.Empty)),
        };
        Pin(back, Dock.Top);
        Detach(Board);
        Board.VerticalAlignment = VerticalAlignment.Stretch;
        Board.HorizontalAlignment = HorizontalAlignment.Stretch;
        root.Children.Add(Board);
        Present(root);
    }

    public void ShowIndex(string bookTitle, IndexLens lens, IReadOnlyList<StudioIndexRow> rows)
    {
        _saveButton = null;
        ActiveMenu = "Canon";
        var root = new DockPanel { LastChildFill = true };
        var (bar, actions) = Bar(bookTitle);
        actions.Children.Add(Choice("Problems", lens == IndexLens.Problems, (_, _) => LensRequested?.Invoke(this, IndexLens.Problems)));
        actions.Children.Add(Choice("People", lens == IndexLens.People, (_, _) => LensRequested?.Invoke(this, IndexLens.People)));
        actions.Children.Add(Choice("Places", lens == IndexLens.Places, (_, _) => LensRequested?.Invoke(this, IndexLens.Places)));
        actions.Children.Add(Choice("Time", lens == IndexLens.Time, (_, _) => LensRequested?.Invoke(this, IndexLens.Time)));
        actions.Children.Add(Quiet("Close", (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty)));
        Pin(bar, Dock.Top);
        root.Children.Add(bar);
        var list = new StackPanel();
        foreach (var row in rows)
        {
            var button = new Button
            {
                Background = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Content = new StackPanel
                {
                    Margin = new Thickness(12, 8),
                    Children =
                    {
                        new TextBlock { Text = row.Title, Foreground = GraphicalProfile.TextBrush, FontSize = 14 },
                        new TextBlock { Text = row.Detail, Foreground = GraphicalProfile.MutedBrush, FontSize = 12, TextWrapping = TextWrapping.Wrap },
                    },
                },
            };
            var chosen = row;
            button.Click += (_, _) => IndexRowChosen?.Invoke(this, chosen);
            list.Children.Add(button);
        }

        root.Children.Add(new ScrollViewer { Content = list });
        Present(root);
    }

    public void ShowPacket(PacketPresentation model)
    {
        _saveButton = null;
        var root = new DockPanel { LastChildFill = true };
        var (bar, actions) = Bar($"Export {model.BookTitle}");
        actions.Children.Add(Quiet("Close", (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty)));
        Pin(bar, Dock.Top);
        root.Children.Add(bar);

        if (model.Created)
        {
            var done = new StackPanel { Margin = new Thickness(16), Spacing = 8 };
            done.Children.Add(Title(string.IsNullOrWhiteSpace(model.Reader) ? model.BookTitle : model.Reader));
            done.Children.Add(Muted(model.OutputPath ?? "PDF written"));
            done.Children.Add(Quiet("Open", (_, _) => OpenPacketRequested?.Invoke(this, EventArgs.Empty)));
            done.Children.Add(PacketPdf(model));
            root.Children.Add(new ScrollViewer { Content = done });
            Present(root);
            return;
        }

        var stack = new StackPanel { Margin = new Thickness(16), Spacing = 8 };
        stack.Children.Add(Choice("This chapter", model.ThisChapter, (_, _) => PacketThisChapterRequested?.Invoke(this, EventArgs.Empty)));
        stack.Children.Add(Choice("Chosen chapters", model.ChosenChapters, (_, _) => PacketChosenRequested?.Invoke(this, EventArgs.Empty)));
        stack.Children.Add(Choice("Whole book", model.WholeBook, (_, _) => PacketWholeBookRequested?.Invoke(this, EventArgs.Empty)));
        if (model.ChosenChapters)
        {
            foreach (var chapter in model.Chapters)
            {
                var toggle = new CheckBox
                {
                    Content = chapter.Title,
                    IsChecked = chapter.On,
                    Foreground = GraphicalProfile.TextBrush,
                };
                var id = chapter.Id;
                toggle.IsCheckedChanged += (_, _) => PacketChapterToggled?.Invoke(this, id);
                stack.Children.Add(toggle);
            }
        }

        stack.Children.Add(Muted("Reader"));
        var reader = new TextBox { Text = model.Reader, PlaceholderText = "Reader name" };
        reader.TextChanged += (_, _) => ReaderChanged?.Invoke(this, reader.Text ?? string.Empty);
        stack.Children.Add(reader);
        stack.Children.Add(Muted(model.IncludeCover
            ? "Cover on · public dateline on · author notes omitted"
            : "Cover off · public dateline on · author notes omitted"));
        stack.Children.Add(Muted("Trade paperback · More page setup stays with the saved print settings"));
        stack.Children.Add(Primary("Create PDF", (_, _) => CreatePacketRequested?.Invoke(this, EventArgs.Empty)));
        root.Children.Add(new ScrollViewer { Content = stack });
        Present(root);
    }

    Control MarkdownView(string markdown)
    {
        var theme = MarkdownPreviewThemeResolver.FromApplication();
        var source = markdown.Replace("\r\n", "\n", StringComparison.Ordinal);
        var html = MarkdownPreviewHtml.ToBodyHtml(source, theme)
            .Replace("<hr>", "<div style=\"height:2.4em\"></div>", StringComparison.Ordinal)
            .Replace("<hr/>", "<div style=\"height:2.4em\"></div>", StringComparison.Ordinal)
            .Replace("<hr />", "<div style=\"height:2.4em\"></div>", StringComparison.Ordinal);
        _markdown.DocumentBodyHtml = html;
        if (_markdown.Parent is Panel panel)
            panel.Children.Remove(_markdown);
        else if (_markdown.Parent is Decorator decorator && decorator.Child == _markdown)
            decorator.Child = null;
        return _markdown;
    }

    Control LivePdf(IReadOnlyList<byte[]> pages, string? note)
    {
        _pdf.Show(pages, note, canSave: pages.Count > 0);
        Detach(_pdf);
        return _pdf;
    }

    PdfPreview PdfViewer(string? packetPath) =>
        new(Quiet("Save PDF", (_, _) => SavePdfRequested?.Invoke(this, packetPath)));

    Control PacketPdf(PacketPresentation packet)
    {
        var preview = PdfViewer(packet.OutputPath);
        preview.Show(packet.Pages, null, canSave: !string.IsNullOrWhiteSpace(packet.OutputPath));
        return preview;
    }

    StackPanel ZoomTools()
    {
        var tools = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            Margin = new Thickness(8, 0, 0, 0),
        };
        tools.Children.Add(Quiet("−", (_, _) => NudgePreview(-1)));
        _zoomReadout = new TextBlock
        {
            Text = Percent(_previewZoom),
            Width = 48,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = GraphicalProfile.TextBrush,
            FontFamily = GraphicalProfile.BodyFont,
        };
        tools.Children.Add(_zoomReadout);
        tools.Children.Add(Quiet("+", (_, _) => NudgePreview(1)));
        return tools;
    }

    void NudgePreview(int direction) =>
        SetPreviewZoom(MarkdownZoom.ApplyWheelDelta(_previewZoom, direction));

    void SetPreviewZoom(double scale)
    {
        if (_syncZoom)
            return;
        var next = Math.Clamp(scale, MarkdownZoom.Minimum, MarkdownZoom.Maximum);
        _syncZoom = true;
        _previewZoom = next;
        if (Math.Abs(_pdf.Zoom - next) > 0.0001)
            _pdf.Zoom = next;
        if (Math.Abs(_markdown.ZoomScale - next) > 0.0001)
            _markdown.ZoomScale = next;
        if (_zoomReadout is not null)
            _zoomReadout.Text = Percent(next);
        _syncZoom = false;
    }

    static string Percent(double zoom) => $"{Math.Round(zoom * 100):0}%";

    static void Detach(Control child)
    {
        switch (child.Parent)
        {
            case Panel panel:
                panel.Children.Remove(child);
                break;
            case Decorator decorator when decorator.Child == child:
                decorator.Child = null;
                break;
            case ContentControl content when content.Content == child:
                content.Content = null;
                break;
        }
    }

    void Present(Control body, Control? overlay = null)
    {
        var shell = new DockPanel { LastChildFill = true };
        var menu = BuildMenu();
        Pin(menu, Dock.Top);
        shell.Children.Add(menu);
        shell.Children.Add(body);
        if (overlay is null)
        {
            Content = shell;
            return;
        }

        var host = new Grid();
        host.Children.Add(shell);
        host.Children.Add(overlay);
        Content = host;
    }

    Control BuildMenu()
    {
        var bar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Margin = new Thickness(8, 4),
            VerticalAlignment = VerticalAlignment.Top,
        };
        bar.Children.Add(MenuItem("Margin notes", false, (_, _) => CheckRequested?.Invoke(this, EventArgs.Empty)));
        bar.Children.Add(MenuItem("Canon", ActiveMenu == "Canon", (_, _) => IndexRequested?.Invoke(this, EventArgs.Empty)));
        bar.Children.Add(MenuItem("Export", false, (_, _) => SendRequested?.Invoke(this, EventArgs.Empty)));
        bar.Children.Add(MenuItem("Issues", ActiveMenu == "Issues", (_, _) => WorkRequested?.Invoke(this, EventArgs.Empty)));
        bar.Children.Add(MenuItem("Cartography", ActiveMenu == "Cartography", (_, _) => CartographyRequested?.Invoke(this, EventArgs.Empty)));
        bar.Children.Add(MenuItem("Books", ActiveMenu == "Books", (_, _) => LibraryRequested?.Invoke(this, EventArgs.Empty)));
        return new Border
        {
            BorderBrush = GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Background = GraphicalProfile.SurfaceBrush,
            Child = bar,
        };
    }

    CheckBox ViewToggle(string label, bool on, Action<bool> set, bool editor)
    {
        var box = new CheckBox
        {
            Content = label,
            IsChecked = on,
            Foreground = GraphicalProfile.TextBrush,
        };
        box.IsCheckedChanged += (_, _) =>
        {
            set(box.IsChecked == true);
            if (editor)
                EditorViewChanged?.Invoke(this, EventArgs.Empty);
            else
                ChapterListViewChanged?.Invoke(this, EventArgs.Empty);
        };
        return box;
    }

    static Button MenuItem(string label, bool active, EventHandler<Avalonia.Interactivity.RoutedEventArgs> click)
    {
        var button = Quiet(label, click);
        if (active)
        {
            button.BorderBrush = GraphicalProfile.BorderBrush;
            button.BorderThickness = new Thickness(0, 0, 0, 1);
        }

        return button;
    }

    Control? Overlay(PagePresentation model)
    {
        if (model.PushOpen)
            return Dialog("Commit", PushBody(model));
        if (model.SendOpen && model.Packet is not null)
            return Dialog("Export", PacketBody(model.Packet));
        if (model.CheckOpen || model.MarginOpen)
            return Dialog("Margin notes", CheckBody(model));
        return null;
    }

    Control PushBody(PagePresentation model)
    {
        _pushDraft = model.PushMessage;
        Detach(CommitBar);
        if (model.PushDone)
        {
            return new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    Title(model.PushBook),
                    Muted("Committed and pushed to origin."),
                },
            };
        }

        var message = new TextBox { Text = model.PushMessage, MinWidth = 360 };
        message.TextChanged += (_, _) => _pushDraft = message.Text ?? string.Empty;
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(Muted("Book"));
        stack.Children.Add(Title(model.PushBook));
        stack.Children.Add(Muted("Commit message"));
        stack.Children.Add(message);
        stack.Children.Add(CommitBar);
        stack.Children.Add(Muted("One commit for this book, then push to origin."));
        stack.Children.Add(Primary("Commit and push", (_, _) => PushCommitRequested?.Invoke(this, EventArgs.Empty)));
        return stack;
    }

    Control CheckBody(PagePresentation model)
    {
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(Title(model.ChapterLabel));
        if (model.MarginNotes.Count == 0)
            stack.Children.Add(Muted("Nothing waiting in this chapter."));
        foreach (var note in model.MarginNotes)
            stack.Children.Add(Body(note));
        if (model.CanonHasProblems)
            stack.Children.Add(Quiet("Canon, Problems", (_, _) => CanonProblemsRequested?.Invoke(this, EventArgs.Empty)));
        return stack;
    }

    Control PacketBody(PacketPresentation model)
    {
        if (model.Created)
        {
            var done = new StackPanel { Spacing = 8 };
            done.Children.Add(Title(string.IsNullOrWhiteSpace(model.Reader) ? model.BookTitle : model.Reader));
            done.Children.Add(Muted(model.OutputPath ?? "PDF written"));
            done.Children.Add(Quiet("Open", (_, _) => OpenPacketRequested?.Invoke(this, EventArgs.Empty)));
            done.Children.Add(PacketPdf(model));
            return done;
        }

        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(Choice("This chapter", model.ThisChapter, (_, _) => PacketThisChapterRequested?.Invoke(this, EventArgs.Empty)));
        stack.Children.Add(Choice("Chosen chapters", model.ChosenChapters, (_, _) => PacketChosenRequested?.Invoke(this, EventArgs.Empty)));
        stack.Children.Add(Choice("Whole book", model.WholeBook, (_, _) => PacketWholeBookRequested?.Invoke(this, EventArgs.Empty)));
        if (model.ChosenChapters)
        {
            foreach (var chapter in model.Chapters)
            {
                var toggle = new CheckBox
                {
                    Content = chapter.Title,
                    IsChecked = chapter.On,
                    Foreground = GraphicalProfile.TextBrush,
                };
                var id = chapter.Id;
                toggle.IsCheckedChanged += (_, _) => PacketChapterToggled?.Invoke(this, id);
                stack.Children.Add(toggle);
            }
        }

        stack.Children.Add(Muted("Reader"));
        var reader = new TextBox { Text = model.Reader, PlaceholderText = "Reader name" };
        reader.TextChanged += (_, _) => ReaderChanged?.Invoke(this, reader.Text ?? string.Empty);
        stack.Children.Add(reader);
        stack.Children.Add(Muted(model.IncludeCover
            ? "Cover on · public dateline on · author notes omitted"
            : "Cover off · public dateline on · author notes omitted"));
        stack.Children.Add(Primary("Create PDF", (_, _) => CreatePacketRequested?.Invoke(this, EventArgs.Empty)));
        return stack;
    }

    Control Dialog(string title, Control body, double maxWidth = 560, double maxHeight = 640)
    {
        var panel = new StackPanel { Spacing = 10 };
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        bar.Children.Add(Title(title));
        var close = Quiet("Close", (_, _) => DismissOverlayRequested?.Invoke(this, EventArgs.Empty));
        Grid.SetColumn(close, 1);
        bar.Children.Add(close);
        panel.Children.Add(bar);
        panel.Children.Add(body);
        var card = new Border
        {
            Background = GraphicalProfile.SurfaceBrush,
            BorderBrush = GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16),
            MaxWidth = maxWidth,
            MaxHeight = maxHeight,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 64, 0, 0),
            Child = new ScrollViewer { Content = panel },
        };
        var scrim = new Grid();
        var dim = new Border { Background = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)) };
        dim.PointerPressed += (_, e) =>
        {
            DismissOverlayRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
        };
        scrim.Children.Add(dim);
        scrim.Children.Add(card);
        return scrim;
    }

    void FillReferences(StackPanel list, IReadOnlyList<ReferenceHit> hits, string? openPath)
    {
        list.Children.Clear();
        if (hits.Count == 0)
            list.Children.Add(Muted("No pages on this chapter."));
        foreach (var hit in hits)
        {
            var open = !string.IsNullOrWhiteSpace(openPath)
                && string.Equals(hit.FilePath, openPath, StringComparison.OrdinalIgnoreCase);
            var button = new Button
            {
                Background = open ? GraphicalProfile.RaisedBrush : Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Content = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = hit.Title, Foreground = GraphicalProfile.TextBrush, TextWrapping = TextWrapping.Wrap },
                        new TextBlock
                        {
                            Text = string.IsNullOrWhiteSpace(hit.Excerpt) ? hit.SetTitle : hit.SetTitle + " · " + hit.Excerpt,
                            Foreground = GraphicalProfile.MutedBrush,
                            FontSize = 11,
                        },
                    },
                },
            };
            var chosen = hit;
            button.Click += (_, _) => ReferenceChosen?.Invoke(this, chosen);
            list.Children.Add(button);
        }
    }

    static (Grid Bar, StackPanel Actions) Bar(string label)
    {
        var bar = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(10, 8),
            Background = GraphicalProfile.SurfaceBrush,
        };
        bar.Children.Add(new TextBlock
        {
            Text = label,
            Foreground = GraphicalProfile.TextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 12, 0),
        });
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
        };
        Grid.SetColumn(actions, 1);
        bar.Children.Add(actions);
        return (bar, actions);
    }

    Control DateSkew(string chapterId, int suggestedDays)
    {
        var stack = new StackPanel { Spacing = 6 };
        if (suggestedDays > 0)
        {
            var number = suggestedDays.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var word = suggestedDays == 1 ? "day" : "days";
            var keep = Sentence("Keep this date. Move earlier chapters back " + number + " " + word + ".");
            keep.Background = GraphicalProfile.RaisedBrush;
            keep.Click += (_, _) => DatesSkewed?.Invoke(this, new DateSkewRequest(chapterId, -suggestedDays, BeforeChapter: true));
            var shift = Sentence("Move this chapter and later dates forward " + number + " " + word + ".");
            shift.Click += (_, _) => DatesSkewed?.Invoke(this, new DateSkewRequest(chapterId, suggestedDays, BeforeChapter: false));
            stack.Children.Add(keep);
            stack.Children.Add(shift);
        }

        stack.Children.Add(Nudge(chapterId, suggestedDays > 0));
        return stack;
    }

    Control Nudge(string chapterId, bool besideRepair)
    {
        var before = besideRepair;
        var count = new TextBox
        {
            Text = "1",
            Width = 48,
            MinHeight = 28,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        var earlierChapters = Scope("Chapters before this");
        var thisChapter = Scope("This chapter and after");
        var caption = new TextBlock
        {
            Foreground = GraphicalProfile.MutedBrush,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
        };
        void ShowScope()
        {
            earlierChapters.Background = before ? GraphicalProfile.RaisedBrush : Brushes.Transparent;
            thisChapter.Background = before ? Brushes.Transparent : GraphicalProfile.RaisedBrush;
            caption.Text = before
                ? "Only chapters before this one change. This date stays."
                : "This chapter and every later date change, including a birthday.";
        }

        earlierChapters.Click += (_, _) =>
        {
            before = true;
            ShowScope();
        };
        thisChapter.Click += (_, _) =>
        {
            before = false;
            ShowScope();
        };
        ShowScope();

        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock
        {
            Text = besideRepair ? "Nudge by hand" : "Move",
            Foreground = GraphicalProfile.TextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        });
        row.Children.Add(count);
        row.Children.Add(earlierChapters);
        row.Children.Add(thisChapter);
        row.Children.Add(Quiet("Earlier", (_, _) => Skew(chapterId, count, forward: false, before)));
        row.Children.Add(Quiet("Later", (_, _) => Skew(chapterId, count, forward: true, before)));

        return new StackPanel
        {
            Spacing = 4,
            Children = { row, caption },
        };
    }

    static Button Scope(string label)
    {
        var button = Labeled(label, Brushes.Transparent, GraphicalProfile.TextBrush);
        button.BorderBrush = GraphicalProfile.BorderBrush;
        button.BorderThickness = new Thickness(1);
        return button;
    }

    static Button Sentence(string label)
    {
        return new Button
        {
            Background = Brushes.Transparent,
            BorderBrush = GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(8, 6),
            Content = new TextBlock
            {
                Text = label,
                TextWrapping = TextWrapping.Wrap,
                Foreground = GraphicalProfile.TextBrush,
                FontFamily = GraphicalProfile.BodyFont,
            },
        };
    }

    void Skew(string chapterId, TextBox count, bool forward, bool before)
    {
        if (!int.TryParse(count.Text?.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var days) || days == 0)
            return;
        var magnitude = Math.Abs(days);
        DatesSkewed?.Invoke(this, new DateSkewRequest(chapterId, forward ? magnitude : -magnitude, before));
    }

    static void Pin(Control control, Dock dock) => DockPanel.SetDock(control, dock);

    Control CanonRoom(PagePresentation model)
    {
        var room = new DockPanel { LastChildFill = true };
        var tools = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(12, 8, 12, 0),
        };
        tools.Children.Add(Choice("People", model.CanonLens == IndexLens.People, (_, _) => LensRequested?.Invoke(this, IndexLens.People)));
        tools.Children.Add(Choice("Places", model.CanonLens == IndexLens.Places, (_, _) => LensRequested?.Invoke(this, IndexLens.Places)));
        tools.Children.Add(Choice("Time", model.CanonLens == IndexLens.Time, (_, _) => LensRequested?.Invoke(this, IndexLens.Time)));
        tools.Children.Add(Choice("Chart", model.CanonLens == IndexLens.Chart, (_, _) => LensRequested?.Invoke(this, IndexLens.Chart)));
        tools.Children.Add(Choice("Problems", model.CanonLens == IndexLens.Problems, (_, _) => LensRequested?.Invoke(this, IndexLens.Problems)));
        Pin(tools, Dock.Top);
        room.Children.Add(tools);

        if (model.CanonLens == IndexLens.Chart)
        {
            room.Children.Add(model.Chart is { } chart ? ChartPage(chart, model.ChartNeighbors) : Body("No journey yet."));
            return room;
        }

        var list = new StackPanel();
        foreach (var row in model.CanonRows)
        {
            if (!string.IsNullOrWhiteSpace(row.PagePath))
            {
                var button = new Button
                {
                    Background = Brushes.Transparent,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Content = new StackPanel
                    {
                        Margin = new Thickness(12, 8),
                        Children =
                        {
                            new TextBlock { Text = row.Title, Foreground = GraphicalProfile.TextBrush, FontSize = 14, TextWrapping = TextWrapping.Wrap },
                            new TextBlock { Text = row.Detail, Foreground = GraphicalProfile.MutedBrush, FontSize = 12, TextWrapping = TextWrapping.Wrap },
                        },
                    },
                };
                var chosen = row;
                button.Click += (_, _) => IndexRowChosen?.Invoke(this, chosen);
                list.Children.Add(button);
                continue;
            }

            var block = new StackPanel { Margin = new Thickness(12, 8), Spacing = 4 };
            block.Children.Add(new TextBlock { Text = row.Title, Foreground = GraphicalProfile.TextBrush, FontSize = 14, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrWhiteSpace(row.Detail))
                block.Children.Add(new TextBlock { Text = row.Detail, Foreground = GraphicalProfile.MutedBrush, FontSize = 12, TextWrapping = TextWrapping.Wrap });
            if (row.Skewable && row.ChapterId is { } chapterId)
                block.Children.Add(DateSkew(chapterId, row.SkewDays));

            list.Children.Add(block);
        }

        if (string.IsNullOrWhiteSpace(model.CanonReading))
        {
            room.Children.Add(new ScrollViewer { Content = list });
            return room;
        }

        var names = new ScrollViewer { Content = list, MaxHeight = 220 };
        Pin(names, Dock.Top);
        room.Children.Add(names);
        room.Children.Add(new ScrollViewer
        {
            Content = new TextBlock
            {
                Text = model.CanonReading,
                Foreground = GraphicalProfile.TextBrush,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13,
                Margin = new Thickness(12),
            },
        });
        return room;
    }

    Control ChartPage(JourneyChartModel chart, bool neighbors)
    {
        var page = new DockPanel { LastChildFill = true };
        var hops = new StackPanel { Margin = new Thickness(12, 8, 12, 12), Spacing = 6 };
        if (chart.Legs.Count == 0)
            hops.Children.Add(Muted("No hops through this chapter."));
        foreach (var leg in chart.Legs)
        {
            var when = string.IsNullOrWhiteSpace(leg.Date) ? leg.ChapterTitle : leg.Date + " · " + leg.ChapterTitle;
            hops.Children.Add(new TextBlock
            {
                Text = when,
                Foreground = GraphicalProfile.TextBrush,
                FontSize = 13,
            });
            hops.Children.Add(Muted(leg.FromName + " → " + leg.ToName));
        }

        var list = new ScrollViewer { Content = hops, MaxHeight = 220 };
        Pin(list, Dock.Bottom);
        page.Children.Add(list);
        page.Children.Add(JourneyRoom(chart, neighbors));
        return page;
    }

    Control JourneyRoom(JourneyChartModel chart, bool neighbors)
    {
        var map = new StarMapControl { ShowLabels = true };
        map.ShipBrush = Brushes.Transparent;
        map.ShipRingPen = new Pen(new SolidColorBrush(Color.Parse("#ff6b35")), 2.2);
        map.SetMap(MapPoints(chart), Legs(chart));
        if (chart.HereId is not null)
            map.SetShipMarker(chart.HereX, chart.HereY);
        map.StarSelected += id => JourneyFactRequested?.Invoke(this, chart.AboutStar(id));
        map.EdgeSelected += id =>
        {
            JourneyFactRequested?.Invoke(this, chart.AboutLeg(id));
            foreach (var leg in chart.Legs)
            {
                if (!string.Equals(leg.Id, id, StringComparison.Ordinal))
                    continue;
                JourneyChapterRequested?.Invoke(this, leg.ChapterIndex);
                break;
            }
        };
        FitOnce(map);

        var room = new DockPanel { LastChildFill = true };
        var tools = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(12, 8, 12, 0),
        };
        tools.Children.Add(Choice("Neighbors", neighbors, (_, _) => ChartNeighborsRequested?.Invoke(this, EventArgs.Empty)));
        if (HereName(chart) is { } here)
        {
            tools.Children.Add(new TextBlock
            {
                Text = here + " · here",
                Foreground = GraphicalProfile.TextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0),
            });
        }

        Pin(tools, Dock.Top);
        room.Children.Add(tools);
        room.Children.Add(map);
        return room;
    }

    static void FitOnce(StarMapControl map)
    {
        var fitted = false;
        map.SizeChanged += (_, _) =>
        {
            if (fitted || map.Bounds.Width <= 1)
                return;
            fitted = true;
            map.FitToPoints();
        };
    }

    static StarMapPoint[] MapPoints(JourneyChartModel chart) =>
        chart.Points.Select(point => new StarMapPoint
        {
            Id = point.Id,
            Label = point.Referenced ? MapLabel(point.Label) : point.CatalogName,
            X = point.X,
            Y = point.Y,
            Radius = point.Referenced ? 4.2 : 3.2,
        }).ToArray();

    static string? HereName(JourneyChartModel chart)
    {
        if (chart.HereId is null)
            return null;
        foreach (var point in chart.Points)
        {
            if (!string.Equals(point.Id, chart.HereId, StringComparison.Ordinal))
                continue;
            var name = MapLabel(point.Label);
            return string.IsNullOrWhiteSpace(name) ? point.CatalogName : name;
        }

        return null;
    }

    static string? MapLabel(string? label)
    {
        if (string.IsNullOrWhiteSpace(label))
            return null;
        var split = label.IndexOf(" · ", StringComparison.Ordinal);
        return split < 0 ? label : label[(split + 3)..];
    }

    static StarMapEdge[] Legs(JourneyChartModel chart) =>
        chart.Legs.Select(leg => new StarMapEdge
        {
            Id = leg.Id,
            FromId = leg.FromId,
            ToId = leg.ToId,
            Lane = leg.Lane,
            Width = 4,
            FromColor = Color.FromRgb(leg.From.R, leg.From.G, leg.From.B),
            ToColor = Color.FromRgb(leg.To.R, leg.To.G, leg.To.B),
        }).ToArray();

    static void Adopt(Control child, Panel parent)
    {
        Detach(child);
        parent.Children.Add(child);
    }

    static TextBlock Title(string text) => new()
    {
        Text = text,
        FontSize = 18,
        Foreground = GraphicalProfile.TextBrush,
    };

    static TextBlock Body(string text) => new()
    {
        Text = text,
        Foreground = GraphicalProfile.TextBrush,
        TextWrapping = TextWrapping.Wrap,
        FontSize = 13,
    };

    static TextBlock Muted(string text) => new()
    {
        Text = text,
        Foreground = GraphicalProfile.TextBrush,
        Opacity = 0.62,
        TextWrapping = TextWrapping.Wrap,
        FontSize = 12,
    };

    static Button Primary(string label, EventHandler<Avalonia.Interactivity.RoutedEventArgs> click)
    {
        var button = Labeled(label, GraphicalProfile.ActionBrush, GraphicalProfile.OnActionBrush);
        button.Padding = new Thickness(12, 6);
        button.HorizontalAlignment = HorizontalAlignment.Left;
        button.Click += click;
        return button;
    }

    static Button Quiet(string label, EventHandler<Avalonia.Interactivity.RoutedEventArgs>? click = null)
    {
        var button = Labeled(label, Brushes.Transparent, GraphicalProfile.TextBrush);
        if (click is not null)
            button.Click += click;
        return button;
    }

    static Button Choice(string label, bool active, EventHandler<Avalonia.Interactivity.RoutedEventArgs> click)
    {
        var button = Labeled(label, active ? GraphicalProfile.RaisedBrush : Brushes.Transparent, GraphicalProfile.TextBrush);
        button.BorderBrush = GraphicalProfile.BorderBrush;
        button.BorderThickness = new Thickness(0, 0, 0, active ? 1 : 0);
        button.Click += click;
        return button;
    }

    static Button Labeled(string label, IBrush background, IBrush foreground)
    {
        var button = new Button
        {
            Background = background,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(8, 4),
            Content = new TextBlock
            {
                Text = label,
                Foreground = foreground,
                FontFamily = GraphicalProfile.BodyFont,
            },
        };
        return button;
    }

    static void Paint(Button button, IBrush foreground)
    {
        button.Foreground = foreground;
        if (button.Content is TextBlock text)
            text.Foreground = foreground;
    }
}
