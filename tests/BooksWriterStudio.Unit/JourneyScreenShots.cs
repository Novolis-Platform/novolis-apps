using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using BooksWriterStudio.Services;
using BooksWriterStudio.Ui;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Avalonia.Markdown;
using Novolis.Avalonia.Studio;
using Novolis.Manuscript;
using Novolis.Manuscript.Export.Pdf;

namespace BooksWriterStudio.Unit;

/// <summary>Headless frames for each writer-studio place, in light and dark.</summary>
[NotInParallel]
public sealed class JourneyScreenShots
{
    const int Width = 1280;
    const int Height = 800;

    [Test]
    public async Task Each_place_writes_a_light_and_dark_frame()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                CaptureAll();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        if (OperatingSystem.IsWindows())
            thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null)
            throw error;
        await Task.CompletedTask;
    }

    static void CaptureAll()
    {
        AppBuilder.Configure<ShotApp>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();

        var outputRoot = Directory.Exists(@"d:\novolis\.tmp") ? @"d:\novolis\.tmp" : Path.GetTempPath();
        var outDir = Path.Combine(outputRoot, "books-writer-studio-shots");
        if (Directory.Exists(outDir))
            Directory.Delete(outDir, recursive: true);
        Directory.CreateDirectory(outDir);

        var withSrc = WriteRepo(includeSrc: true);
        var missingSrc = WriteRepo(includeSrc: false);
        var book = LoadBook(withSrc);
        var chapter = book.Chapters[0];
        var opened = ChapterDraft.Open(File.ReadAllText(chapter.FilePath));
        var prose = ChapterDraft.ForReading(opened.Source, includeDateline: false);
        var print = ChapterDraft.ForReading(opened.Source);
        var pages = BookPdfWriter.RenderChapterPngs(
            print,
            book.Title,
            new ManuscriptPrintSettings(),
            readerWatermark: null,
            includeCover: false);
        var sent = BookPdfWriter.RenderChapterPngs(
            print,
            book.Title,
            new ManuscriptPrintSettings(),
            readerWatermark: "Ada",
            includeCover: true);
        if (pages.Count == 0 || sent.Count == 0)
            throw new InvalidOperationException("Chapter PDF raster produced no pages.");
        PdfViewerChecks.Verify(pages, sent);
        ChapterMenuChecks.Verify();
        WorkBoardChecks.Verify();

        var editor = new MarkdownSourceEditor
        {
            HighlightingProfile = MarkdownSourceHighlightingProfile.BookAuthoring,
            ShowLineNumbers = false,
            HighlightCurrentLine = false,
            BorderThickness = new Thickness(0),
            Text = opened.Source,
        };
        var hits = ReferenceLookup.Search(book, "quay");
        var readingText = hits.Count == 0 ? string.Empty : ReferenceLookup.Read(hits[0].FilePath);

        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            var id = theme == ThemeVariant.Dark ? "dark" : "light";
            Shoot(outDir, $"library-src-{id}", theme, () => Library(withSrc, books: true));
            Shoot(outDir, $"library-missing-src-{id}", theme, () => Library(missingSrc, books: false));
            Shoot(outDir, $"cartography-{id}", theme, () => new CartographyWorkspace(CartographyProject.CreateGeneratedCatalog()));
            Shoot(outDir, $"cartography-sol-sector-{id}", theme, SolSectorCartography);
            Shoot(outDir, $"cartography-outer-slice-{id}", theme, OuterCartography);
            Shoot(outDir, $"page-drafting-{id}", theme, () => Page(book, opened, editor, chapters: false, margin: false, dirty: true));
            Shoot(outDir, $"page-chapters-{id}", theme, () => Page(book, opened, editor, chapters: true, margin: false, dirty: false));
            Shoot(outDir, $"page-margin-{id}", theme, () => Page(book, opened, editor, chapters: false, margin: true, dirty: false));
            Shoot(outDir, $"preview-full-markdown-{id}", theme, () => Preview(book.Title, PreviewLayout.Full, PreviewRender.Markdown, prose, pages, null));
            Shoot(outDir, $"preview-full-pdf-{id}", theme, () => Preview(book.Title, PreviewLayout.Full, PreviewRender.Pdf, prose, pages, null));
            Shoot(outDir, $"preview-split-markdown-{id}", theme, () => Preview(book.Title, PreviewLayout.Split, PreviewRender.Markdown, prose, pages, editor));
            Shoot(outDir, $"preview-split-pdf-{id}", theme, () => Preview(book.Title, PreviewLayout.Split, PreviewRender.Pdf, prose, pages, editor));
            Shoot(outDir, $"lookup-{id}", theme, () => Lookup(prose, hits, readingText));
            Shoot(outDir, $"index-problems-{id}", theme, () => Index(book, IndexLens.Problems));
            Shoot(outDir, $"index-people-{id}", theme, () => Index(book, IndexLens.People));
            Shoot(outDir, $"index-places-{id}", theme, () => Index(book, IndexLens.Places));
            Shoot(outDir, $"index-time-{id}", theme, () => Index(book, IndexLens.Time));
            Shoot(outDir, $"packet-before-{id}", theme, () => Packet(book, created: false, pages: []));
            Shoot(outDir, $"packet-after-{id}", theme, () => Packet(book, created: true, sent));
            Shoot(outDir, $"app-library-{id}", theme, () => AppWindow(Library(withSrc, books: true), ""));
            Shoot(outDir, $"app-page-{id}", theme, () => AppWindow(
                Page(book, opened, editor, chapters: true, margin: false, dirty: true),
                "Harbor light · 32 words · book 48 words · unsaved"));
            Shoot(outDir, $"app-preview-{id}", theme, () => AppWindow(
                Preview(book.Title, PreviewLayout.Split, PreviewRender.Pdf, prose, pages, editor),
                "Harbor light · 32 words · book 48 words"));
        }

        var frames = Directory.GetFiles(outDir, "*.png");
        if (frames.Length != 44)
            throw new InvalidOperationException($"Expected 44 frames, wrote {frames.Length}.");
        foreach (var frame in frames)
        {
            var length = new FileInfo(frame).Length;
            if (length < 1000)
                throw new InvalidOperationException($"{Path.GetFileName(frame)} is empty ({length} bytes).");
        }
    }

    static Control AppWindow(Control place, string status)
    {
        var chrome = StudioChrome.Create();
        chrome.StatusLine.Text = status;
        var flashStatus = new DockPanel();
        DockPanel.SetDock(chrome.FlashLine, Dock.Bottom);
        DockPanel.SetDock(chrome.StatusLine, Dock.Bottom);
        flashStatus.Children.Add(chrome.FlashLine);
        flashStatus.Children.Add(chrome.StatusLine);

        var root = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(flashStatus, Dock.Bottom);
        root.Children.Add(flashStatus);
        root.Children.Add(place);
        return root;
    }

    static Control Library(string repo, bool books)
    {
        var decision = LibrarySelection.Decide(repo, savedFolder: null, savedIsAutomatic: false);
        var rows = new List<LibraryBookRow>();
        if (books && ManuscriptWorkspace.TryOpen(repo, out var workspace) && workspace is not null)
        {
            foreach (var book in workspace.Catalog.LoadStandaloneBooks(workspace.ContentRoot))
                rows.Add(new LibraryBookRow(null, book.Id, book.Title, $"{book.Chapters.Count} chapters"));
        }

        var surface = new StudioSurface();
        surface.ShowLibrary(new LibraryPresentation
        {
            HasRepo = true,
            RepoName = decision.RepoName,
            LocalPath = decision.RepoRoot,
            Remote = string.IsNullOrWhiteSpace(decision.Remote) ? "No remote" : decision.Remote,
            ManuscriptFolder = decision.ManuscriptFolder,
            AutomaticSrc = decision.AutomaticSrc,
            AskForFolder = decision.AskedBecauseSrcMissing && decision.ManuscriptFolder is null,
            Books = rows,
        });
        return surface;
    }

    static Control OuterCartography()
    {
        var source = CartographyProject.CreateGeneratedCatalog();
        var sourceAnchor = source.Anchor ?? throw new InvalidOperationException("Generated catalog needs an anchor.");
        const double radius = 20_500;
        const double degrees = 43.2;
        var angle = degrees * Math.PI / 180;
        var project = new CartographyProject
        {
            Title = "AZ12-R20 code-generated outer slice",
            AnchorId = "0",
        };
        foreach (var star in source.Stars)
        {
            var local = CartographyProjectionMath.Project(
                star,
                sourceAnchor,
                CartographyProjection.LocalPlane);
            var point = ToGalactocentric(radius, angle, local.X, local.Y);
            project.AddStar(new CartographyStar(
                star.Id,
                string.Equals(star.Id, sourceAnchor.Id, StringComparison.OrdinalIgnoreCase)
                    ? "Outer slice anchor"
                    : star.Name,
                point.X,
                point.Y,
                star.Z,
                star.Kind));
        }

        return new CartographyWorkspace(project);

        static (double X, double Y) ToGalactocentric(
            double radius,
            double angle,
            double coreward,
            double spinward)
        {
            var localRadius = radius - coreward;
            var cos = Math.Cos(angle);
            var sin = Math.Sin(angle);
            return (
                (localRadius * cos) - (spinward * sin),
                (localRadius * sin) + (spinward * cos));
        }
    }

    static Control SolSectorCartography()
    {
        var workspace = new CartographyWorkspace(CartographyProject.CreateGeneratedCatalog());
        workspace.ShowSolSector();
        return workspace;
    }

    static Control Page(
        BookInfo book,
        (ManuscriptChapterMetadata Meta, string Source) opened,
        MarkdownSourceEditor editor,
        bool chapters,
        bool margin,
        bool dirty)
    {
        var notes = new List<string>();
        if (margin)
            notes.Add("Line 7: TK");
        var number = 1;
        var rows = book.Chapters.Select(ch =>
        {
            var label = number.ToString("00");
            number++;
            var meta = ch.Id == book.Chapters[0].Id
                ? opened.Meta
                : ChapterDraft.Open(File.ReadAllText(ch.FilePath)).Meta;
            var when = string.Join(" · ", new[] { meta.Date, meta.Time }.Where(part => !string.IsNullOrWhiteSpace(part)));
            if (string.IsNullOrWhiteSpace(when))
                when = "No date";
            return new ChapterLine(
                label,
                string.IsNullOrWhiteSpace(meta.Title) ? ch.Title : meta.Title!,
                ch.Id,
                ch.Id == book.Chapters[0].Id,
                meta.Pov ?? "",
                meta.Location ?? "",
                when,
                meta.Status ?? "");
        }).ToList();
        var surface = new StudioSurface();
        surface.ShowPage(new PagePresentation
        {
            ChapterLabel = book.Chapters[0].Title,
            Title = opened.Meta.Title ?? book.Title,
            Dateline = ChapterDraft.Dateline(opened.Meta),
            Dirty = dirty,
            ChaptersOpen = chapters,
            MarginOpen = margin,
            Status = $"{book.Chapters[0].Title} · drafting",
            Chapters = rows,
            MarginNotes = notes,
        }, editor);
        return surface;
    }

    static Control Preview(
        string title,
        PreviewLayout layout,
        PreviewRender render,
        string markdown,
        IReadOnlyList<byte[]> pages,
        MarkdownSourceEditor? editor)
    {
        var surface = new StudioSurface();
        surface.ShowPreview(new PreviewPresentation
        {
            ChapterLabel = title,
            Layout = layout,
            Render = render,
            Markdown = markdown,
            PdfPages = pages,
        }, layout == PreviewLayout.Split ? editor : null);
        return surface;
    }

    static Control Lookup(string prose, IReadOnlyList<ReferenceHit> hits, string reading)
    {
        var surface = new StudioSurface();
        surface.ShowLookup(new LookupPresentation
        {
            Query = "quay",
            Prose = prose.Length > 280 ? prose[..280] : prose,
            Hits = hits,
            Reading = reading,
        }, readAnything: null);
        return surface;
    }

    static Control Index(BookInfo book, IndexLens lens)
    {
        var surface = new StudioSurface();
        surface.ShowIndex(book.Title, lens, IndexCatalog.Build(book, lens));
        return surface;
    }

    static Control Packet(BookInfo book, bool created, IReadOnlyList<byte[]> pages)
    {
        var surface = new StudioSurface();
        surface.ShowPacket(new PacketPresentation
        {
            BookTitle = book.Title,
            ThisChapter = true,
            Chapters = book.Chapters.Select(ch => (ch.Id, ch.Title, ch.Id == book.Chapters[0].Id)).ToList(),
            Reader = "Ada",
            IncludeCover = true,
            Created = created,
            OutputPath = created ? Path.Combine(book.DirectoryPath, "out", "harbor-packet.pdf") : null,
            Pages = pages,
        });
        return surface;
    }

    static void Shoot(string outDir, string name, ThemeVariant theme, Func<Control> build)
    {
        Application.Current!.RequestedThemeVariant = theme;
        Dispatcher.UIThread.RunJobs();
        var window = new Window
        {
            Width = Width,
            Height = Height,
            Background = GraphicalProfile.BackgroundBrush,
            Content = build(),
            Title = name,
        };
        window.Show();
        Pump(180);
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame()
            ?? throw new InvalidOperationException($"No frame for {name}");
        frame.Save(Path.Combine(outDir, name + ".png"), PngBitmapEncoderOptions.Default);
        window.Close();
    }

    static void Pump(int settleMs)
    {
        var until = Environment.TickCount64 + settleMs;
        while (Environment.TickCount64 < until)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(16);
        }
    }

    static BookInfo LoadBook(string repo)
    {
        if (!ManuscriptWorkspace.TryOpen(repo, out var workspace) || workspace is null)
            throw new InvalidOperationException("Fixture repo did not open.");
        var book = workspace.Catalog.LoadStandaloneBooks(workspace.ContentRoot).FirstOrDefault();
        return book ?? throw new InvalidOperationException("Fixture book was not found.");
    }

    static string WriteRepo(bool includeSrc)
    {
        var name = includeSrc ? "harbor-repo" : "empty-repo";
        var root = Path.Combine(Path.GetTempPath(), "books-writer-studio-fixture", name);
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
        Directory.CreateDirectory(Path.Combine(root, ".git"));
        File.WriteAllText(
            Path.Combine(root, "manuscript.yaml"),
            "protocol: novolis.manuscript\nversion: 1\n");
        if (!includeSrc)
            return root;

        var book = Path.Combine(root, "src", "Fiction", "local", "harbor");
        Directory.CreateDirectory(Path.Combine(book, "Chapters"));
        Directory.CreateDirectory(Path.Combine(book, "References", "ships"));
        File.WriteAllText(Path.Combine(book, "book.yaml"), "title: \"Harbor\"\n");
        File.WriteAllText(Path.Combine(book, "Chapters", "01.md"), ChapterOne());
        File.WriteAllText(Path.Combine(book, "Chapters", "02.md"), ChapterTwo());
        File.WriteAllText(
            Path.Combine(book, "References", "ships", "eelgate.md"),
            "# Eelgate\n\nA ring station above the quay.\n");
        return root;
    }

    static string ChapterOne() =>
        """
        ---
        # Kept visible in the editor, not printed
        tags: [harbor]
        ---
        # Harbor light

        > [!date] 2140.4
        > [!time] evening
        > [!system] Eelgate
        > [!location] The quay
        > [!pov] Mara
        > [!characters] Mara, Ivo
        > [!notes] author note stays out of the packet
        > [!status] draft

        The quay held the last light.

        "We leave with the tide," Mara said.

        ---

        The next scene starts after the break. TK finish the berth.
        """;

    static string ChapterTwo() =>
        """
        # Earlier berth

        > [!date] 2140.1
        > [!time] morning
        > [!system] Eelgate
        > [!location] The quay
        > [!pov] Ivo

        Ivo counted the lines before anyone else woke.
        """;

    sealed class ShotApp : Application
    {
        public override void Initialize()
        {
            Styles.Add(new Avalonia.Themes.Fluent.FluentTheme());
            Styles.Add(new Avalonia.Markup.Xaml.Styling.StyleInclude(new Uri("avares://AvaloniaEdit"))
            {
                Source = new Uri("avares://AvaloniaEdit/Themes/Fluent/AvaloniaEdit.xaml"),
            });
            GraphicalProfile.Install(this);
        }
    }
}
