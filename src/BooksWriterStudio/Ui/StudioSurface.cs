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
    readonly HashSet<string> _inProgressExpanded = new(StringComparer.OrdinalIgnoreCase);
    IReadOnlyDictionary<string, WorkIssueActivity> _issueActivity =
        new Dictionary<string, WorkIssueActivity>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> _inProgressSeen = new(StringComparer.OrdinalIgnoreCase);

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
    public event EventHandler? CheckRequested;
    public event EventHandler? SendRequested;
    public event EventHandler? IndexRequested;
    public event EventHandler? LibraryRequested;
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
    public event EventHandler? InProgressChromeToggled;
    public event EventHandler? WorkBackRequested;
    public event EventHandler<string>? WorkLinkRequested;
    public event EventHandler<string>? WorkingUnpinRequested;

    public StudioSurface()
    {
        Background = GraphicalProfile.BackgroundBrush;
        _pdf = PdfViewer(packetPath: null);
        _chapters.ChapterChosen += (_, id) => ChapterChosen?.Invoke(this, id);
        _chapters.InsertRequested += (_, where) => InsertChapterRequested?.Invoke(this, where);
        _markdown.ZoomScaleChanged += (_, scale) => SetPreviewZoom(scale);
        _pdf.ZoomChanged += (_, scale) => SetPreviewZoom(scale);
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

    public void UpdateReferences(IReadOnlyList<ReferenceHit> hits, string? reading)
    {
        if (_refsList is null)
            return;
        FillReferences(_refsList, hits, reading);
    }

    public void ShowLibrary(LibraryPresentation model)
    {
        _saveButton = null;
        var stack = new StackPanel { Margin = new Thickness(28, 24), Spacing = 8 };
        if (!model.HasRepo)
        {
            stack.Children.Add(Title("Choose a repo"));
            stack.Children.Add(Muted("Local checkout. The remote shows once the repo is open."));
            stack.Children.Add(Primary("Choose repo", (_, _) => ChooseRepoRequested?.Invoke(this, EventArgs.Empty)));
            Present(stack);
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
            Present(stack);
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

    public void ShowPage(PagePresentation model, Control editor)
    {
        _refsList = null;
        ShowPov = model.ShowPov;
        ShowLocation = model.ShowLocation;
        ShowDate = model.ShowDate;
        ShowStatusMeta = model.ShowStatusMeta;
        _issueActivity = model.IssueActivity;

        var (bar, actions) = Bar(model.ChapterLabel);
        actions.Children.Add(Choice("Preview", model.PreviewOpen, (_, _) => PreviewRequested?.Invoke(this, EventArgs.Empty)));
        actions.Children.Add(Quiet("Speak", (_, _) => SpeakRequested?.Invoke(this, EventArgs.Empty)));
        actions.Children.Add(Choice("References", model.ReferencesOpen, (_, _) => LookupRequested?.Invoke(this, EventArgs.Empty)));
        var save = model.Dirty
            ? Primary("Save", (_, _) => SaveRequested?.Invoke(this, EventArgs.Empty))
            : Quiet("Save", (_, _) => SaveRequested?.Invoke(this, EventArgs.Empty));
        _saveButton = save;
        actions.Children.Add(save);
        var push = Quiet("Push changes", (_, _) => PushRequested?.Invoke(this, EventArgs.Empty));
        push.IsVisible = model.CanPush && !model.Dirty;
        _pushButton = push;
        actions.Children.Add(push);
        var fullPreview = model.PreviewOpen && model.PreviewLayout == PreviewLayout.Full;
        var splitPreview = model.PreviewOpen && model.PreviewLayout == PreviewLayout.Split;
        PruneInProgressExpanded(model.InProgressChrome);
        EnsureWorkingExpanded(model.InProgressChrome);
        var menu = BuildMenu();
        // Working is a docked editor column — never a menu flyout / centered overlay.
        var showWorking = model.InProgressChrome.Count > 0 && !model.ReferencesOpen && !splitPreview && !fullPreview;
        if (Content is not PageFrame frame)
        {
            Detach(_chapters);
            frame = new PageFrame(menu, _chapters);
            Content = frame;
        }
        else
            frame.SetMenu(menu);
        var grid = frame.Begin(bar, model.ChaptersOpen, model.ReferencesOpen, splitPreview, showWorking);
        var column = 1;
        if (model.ChaptersOpen)
        {
            _chapters.Show(
                model.Chapters,
                model.ShowPov,
                model.ShowLocation,
                model.ShowDate,
                model.ShowStatusMeta);
        }

        if (!fullPreview)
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
            Grid.SetColumn(body, column++);
            grid.Children.Add(body);
        }

        if (splitPreview || fullPreview)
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
            var host = new Border
            {
                BorderBrush = GraphicalProfile.BorderBrush,
                BorderThickness = new Thickness(1, 0, 0, 0),
                Child = preview,
            };
            Grid.SetColumn(host, column);
            grid.Children.Add(host);
        }
        else if (model.ReferencesOpen)
        {
            var side = new DockPanel { LastChildFill = true };
            var tools = new StackPanel { Margin = new Thickness(12, 8, 12, 0) };
            tools.Children.Add(Muted("This chapter"));
            Pin(tools, Dock.Top);
            side.Children.Add(tools);
            _refsList = new StackPanel { Margin = new Thickness(12, 4, 12, 12), Spacing = 4 };
            FillReferences(_refsList, model.References, model.ReferenceReading);
            side.Children.Add(new ScrollViewer { Content = _refsList });
            var host = new Border
            {
                BorderBrush = GraphicalProfile.BorderBrush,
                BorderThickness = new Thickness(1, 0, 0, 0),
                Child = side,
            };
            Grid.SetColumn(host, column);
            grid.Children.Add(host);
        }
        else if (showWorking)
        {
            var host = new Border
            {
                BorderBrush = GraphicalProfile.BorderBrush,
                BorderThickness = new Thickness(1, 0, 0, 0),
                Child = WorkingSidePanel(model.InProgressChrome),
            };
            Grid.SetColumn(host, column);
            grid.Children.Add(host);
        }

        frame.ShowOverlay(Overlay(model));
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
        ActiveMenu = "Work";
        var root = new DockPanel { LastChildFill = true };
        Pin(BuildMenu(), Dock.Top);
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
        var (bar, actions) = Bar($"Send {model.BookTitle}");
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
        var theme = Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Light
            ? MarkdownPreviewTheme.GitHubLight
            : MarkdownPreviewTheme.StudioDark;
        _markdown.PreviewTheme = theme;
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
        var view = Quiet("View");
        view.Flyout = new Flyout
        {
            Content = new StackPanel
            {
                Spacing = 6,
                MinWidth = 180,
                Children =
                {
                    Muted("Chapter list"),
                    ViewToggle("Point of view", ShowPov, value => ShowPov = value, editor: false),
                    ViewToggle("Location", ShowLocation, value => ShowLocation = value, editor: false),
                    ViewToggle("Date", ShowDate, value => ShowDate = value, editor: false),
                    ViewToggle("Status", ShowStatusMeta, value => ShowStatusMeta = value, editor: false),
                    Muted("Editor"),
                    ViewToggle("Line numbers", ShowLineNumbers, value => ShowLineNumbers = value, editor: true),
                    ViewToggle("Line highlight", HighlightCurrentLine, value => HighlightCurrentLine = value, editor: true),
                },
            },
        };
        bar.Children.Add(view);
        bar.Children.Add(MenuItem("Check", false, (_, _) => CheckRequested?.Invoke(this, EventArgs.Empty)));
        bar.Children.Add(MenuItem("Index", ActiveMenu == "Index", (_, _) => IndexRequested?.Invoke(this, EventArgs.Empty)));
        bar.Children.Add(MenuItem("Send", false, (_, _) => SendRequested?.Invoke(this, EventArgs.Empty)));
        bar.Children.Add(MenuItem("Work", ActiveMenu == "Work", (_, _) => WorkRequested?.Invoke(this, EventArgs.Empty)));
        bar.Children.Add(MenuItem("Library", ActiveMenu == "Library", (_, _) => LibraryRequested?.Invoke(this, EventArgs.Empty)));
        return new Border
        {
            BorderBrush = GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Background = GraphicalProfile.SurfaceBrush,
            Child = bar,
        };
    }

    Control WorkingSidePanel(IReadOnlyList<WorkIssue> working)
    {
        var root = new DockPanel { LastChildFill = true };
        var header = new DockPanel { Margin = new Thickness(12, 10, 12, 8) };
        header.Children.Add(new TextBlock
        {
            Text = "Working",
            FontWeight = FontWeight.SemiBold,
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = GraphicalProfile.TextBrush,
        });
        Pin(header, Dock.Top);
        root.Children.Add(header);
        var list = new StackPanel { Spacing = 12, Margin = new Thickness(12, 0, 12, 12) };
        foreach (var issue in working)
            list.Children.Add(WorkingSideCard(issue));
        root.Children.Add(new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = list,
        });
        return root;
    }

    Control WorkingSideCard(WorkIssue issue)
    {
        var id = issue.Id.Value;
        var expanded = _inProgressExpanded.Contains(id);
        var card = new Border
        {
            Background = GraphicalProfile.SurfaceBrush,
            BorderBrush = GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 8),
            Child = new StackPanel { Spacing = 8 },
        };
        var stack = (StackPanel)card.Child!;
        var titleRow = new DockPanel();
        var unpin = Quiet("Unpin", (_, _) => WorkingUnpinRequested?.Invoke(this, id));
        Pin(unpin, Dock.Right);
        titleRow.Children.Add(unpin);
        var toggle = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            Cursor = new Cursor(StandardCursorType.Hand),
            Content = new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    new TextBlock
                    {
                        Text = $"#{id}",
                        FontSize = 12,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = GraphicalProfile.TextBrush,
                    },
                    new TextBlock
                    {
                        Text = issue.Title,
                        FontSize = 12,
                        Foreground = GraphicalProfile.TextBrush,
                        Opacity = 0.78,
                        TextWrapping = TextWrapping.Wrap,
                    },
                },
            },
        };
        toggle.Click += (_, _) =>
        {
            ToggleInProgressChrome(id);
            InProgressChromeToggled?.Invoke(this, EventArgs.Empty);
        };
        titleRow.Children.Add(toggle);
        stack.Children.Add(titleRow);
        if (expanded)
        {
            stack.Children.Add(IssueBodyPreview(issue.Body));
            stack.Children.Add(ActivityBlock(_issueActivity.TryGetValue(id, out var activity) ? activity : WorkIssueActivity.None));
        }

        return card;
    }

    Control ActivityBlock(WorkIssueActivity activity)
    {
        var stack = new StackPanel { Spacing = 4, Margin = new Thickness(0, 4, 0, 0) };
        stack.Children.Add(Muted("CI"));
        if (activity.Checks.Count == 0)
            stack.Children.Add(Muted("No associated runs."));
        foreach (var check in activity.Checks)
            stack.Children.Add(ActivityLink($"{check.Name} — {check.Conclusion}", check.Url));
        stack.Children.Add(Muted("Releases"));
        if (activity.Releases.Count == 0)
            stack.Children.Add(Muted("No associated releases."));
        foreach (var release in activity.Releases)
            stack.Children.Add(ActivityLink(release.Title, release.Url));
        return stack;
    }

    Control ActivityLink(string label, string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return Muted(label);
        var button = Quiet(label, (_, _) => OpenExternal(url));
        button.HorizontalAlignment = HorizontalAlignment.Left;
        button.Padding = new Thickness(0, 2);
        return button;
    }

    static void OpenExternal(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
            return;
        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }

    Control IssueBodyPreview(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
            return new TextBlock
            {
                Text = "(No description)",
                Margin = new Thickness(0, 4),
                FontSize = 12,
                Foreground = GraphicalProfile.TextBrush,
                Opacity = 0.62,
            };

        var theme = Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Light
            ? MarkdownPreviewTheme.GitHubLight
            : MarkdownPreviewTheme.StudioDark;
        var rewritten = WorkIssueLinks.Rewrite(markdown, CurrentBookForLinks);
        var source = rewritten.Replace("\r\n", "\n", StringComparison.Ordinal);
        var html = MarkdownPreviewHtml.ToBodyHtml(source, theme);
        var pane = new MarkdownPreviewPane
        {
            PreviewTheme = theme,
            DocumentBodyHtml = html,
            SideMarginFraction = 0,
            MinHeight = 220,
            Margin = new Thickness(0, 2, 0, 0),
        };
        pane.LinkClicked += (_, href) => WorkLinkRequested?.Invoke(this, href);
        return pane;
    }

    /// <summary>Set by the shell before presenting the page so issue links resolve into the open book.</summary>
    public Novolis.Manuscript.BookInfo? CurrentBookForLinks { get; set; }

    void ToggleInProgressChrome(string issueId)
    {
        if (!_inProgressExpanded.Add(issueId))
            _inProgressExpanded.Remove(issueId);
    }

    void PruneInProgressExpanded(IReadOnlyList<WorkIssue> issues)
    {
        var live = issues.Select(issue => issue.Id.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _inProgressExpanded.RemoveWhere(id => !live.Contains(id));
        _inProgressSeen.RemoveWhere(id => !live.Contains(id));
    }

    void EnsureWorkingExpanded(IReadOnlyList<WorkIssue> issues)
    {
        // Expand newly pinned items once so the body (and book links) show beside the editor.
        foreach (var issue in issues)
        {
            var id = issue.Id.Value;
            if (_inProgressSeen.Add(id))
                _inProgressExpanded.Add(id);
        }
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
            return Dialog("Push changes", PushBody(model));
        if (model.SendOpen && model.Packet is not null)
            return Dialog("Send", PacketBody(model.Packet));
        if (model.CheckOpen || model.MarginOpen)
            return Dialog("Check", CheckBody(model));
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

    static Control CheckBody(PagePresentation model)
    {
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(Title(model.ChapterLabel));
        if (model.MarginNotes.Count == 0)
            stack.Children.Add(Muted("Nothing waiting in this chapter."));
        foreach (var note in model.MarginNotes)
            stack.Children.Add(Body(note));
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

    void FillReferences(StackPanel list, IReadOnlyList<ReferenceHit> hits, string? reading)
    {
        list.Children.Clear();
        if (hits.Count == 0)
            list.Children.Add(Muted("This chapter's frontmatter does not point at a reference."));
        foreach (var hit in hits)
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
            list.Children.Add(button);
        }

        if (!string.IsNullOrWhiteSpace(reading))
            list.Children.Add(Body(reading));
        list.Children.Add(Quiet("Read a file outside the library", (_, _) => ReadAnythingRequested?.Invoke(this, EventArgs.Empty)));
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

    static void Pin(Control control, Dock dock) => DockPanel.SetDock(control, dock);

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
