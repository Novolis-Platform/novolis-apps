using BooksWriterStudio.Services;
using BooksWriterStudio.Ui;

namespace BooksWriterStudio.Shell;

internal sealed class PagePresenter
{
    readonly WriterShell _shell;

    public PagePresenter(WriterShell shell) => _shell = shell;

    public void Wire()
    {
        _shell.Surface.ColumnsResized += (_, widths) =>
        {
            if (widths.Rail >= 160)
                _shell.Settings.Settings.NavColumnWidth = widths.Rail;
            if (widths.Tool >= 220)
                _shell.Settings.Settings.ContextColumnWidth = widths.Tool;
            _shell.Settings.Save();
        };
        _shell.Surface.IssueSelectionChanged += (_, _) =>
        {
            if (_shell.Session.SelectedBook is not null)
                Show();
        };
        _shell.Surface.PreviewRequested += (_, _) => TogglePreview();
        _shell.Surface.CheckRequested += (_, _) => OpenCheck();
        _shell.Surface.DismissOverlayRequested += (_, _) => Dismiss();
        _shell.Surface.ChapterListViewChanged += (_, _) =>
        {
            if (_shell.Session.SelectedBook is not null)
                Show();
        };
        _shell.Surface.CloseRequested += (_, _) =>
        {
            if (_shell.View.Place == StudioPlace.Work)
                _shell.Work.LeaveWorkPage();
            _shell.View.ReadAnything = false;
            _shell.Pdf.Clear();
            Show();
        };
        _shell.Surface.ChapterChosen += async (_, path) =>
        {
            if (_shell.Session.SelectedBook?.Chapters.FirstOrDefault(c => c.FilePath == path) is { } chapter)
                await _shell.Editor.LoadAsync(chapter, skipSavePrompt: false, returnToDraft: false);
        };
        _shell.Surface.JourneyFactRequested += (_, text) =>
        {
            _shell.View.JourneyFact = text;
            _shell.Editor.UpdateStatus();
        };
        _shell.Surface.JourneyChapterRequested += async (_, index) =>
        {
            var chapters = _shell.Session.SelectedBook?.Chapters;
            if (chapters is null || index < 0 || index >= chapters.Count)
                return;
            await _shell.Editor.LoadAsync(chapters[index], skipSavePrompt: false, returnToDraft: false);
        };
        _shell.Surface.InsertChapterRequested += (_, where) => _ = _shell.Insertion.InsertAsync(where.Path, where.Before);
        _shell.Surface.LayoutRequested += (_, layout) => OpenPreview(layout, _shell.View.PreviewRender);
        _shell.Surface.RenderRequested += (_, render) => OpenPreview(_shell.View.PreviewLayout, render);
        _shell.Surface.WorkingUnpinRequested += (_, id) =>
        {
            _shell.WorkItems.UnpinWorking(new Novolis.Work.WorkIssueId(id));
            Show();
        };
        _shell.Surface.ThemeRefreshRequested += (_, _) => Show();
    }

    public void OpenPreview(PreviewLayout layout, PreviewRender render)
    {
        _shell.View.PreviewLayout = layout;
        _shell.View.PreviewRender = render;
        _shell.View.Room = EditorRoom.Reader;
        _shell.View.JourneyFact = "";
        Show();
    }

    public void Show()
    {
        if (!_shell.View.CatalogOpen || _shell.Session.SelectedBook is null)
        {
            _shell.Library.Show();
            return;
        }

        if (_shell.View.Place == StudioPlace.Work)
        {
            _shell.Work.Present();
            return;
        }

        var view = _shell.View;
        view.Place = StudioPlace.Page;
        _shell.Surface.ActiveMenu = null;
        var chapter = _shell.Session.SelectedChapter;
        var room = view.FocusMode ? EditorRoom.Draft : view.Room;
        string markdown = "";
        IReadOnlyList<byte[]> pages = [];
        string? note = null;
        if (room == EditorRoom.Reader)
            (markdown, pages, note) = Preview(chapter);

        var book = _shell.Session.SelectedBook;
        var canon = room == EditorRoom.Canon;
        _shell.Surface.ActiveMenu = canon ? "Canon" : null;
        _shell.Surface.ShowPage(new PagePresentation
        {
            ChapterLabel = chapter is null ? "Chapter" : chapter.Title,
            Title = string.IsNullOrWhiteSpace(_shell.Content.Metadata.Title) ? chapter?.Title ?? "" : _shell.Content.Metadata.Title,
            Dateline = ChapterReferences.Dateline(_shell.Session, _shell.Content.Metadata, _shell.Content.InfoBox),
            Dirty = _shell.Session.IsDirty,
            ChaptersOpen = !view.FocusMode,
            PreviewLayout = view.PreviewLayout,
            ShowPov = _shell.Surface.ShowPov,
            ShowLocation = _shell.Surface.ShowLocation,
            ShowDate = _shell.Surface.ShowDate,
            ShowStatusMeta = _shell.Surface.ShowStatusMeta,
            Chapters = _shell.Content.ChapterLines(chapter),
            MarginNotes = view.CheckOpen ? _shell.Content.ChapterNotes() : [],
            CanonHasProblems = view.CheckOpen && book is not null && IndexCatalog.HasOpenProblems(book),
            Room = room,
            PreviewRender = view.PreviewRender,
            PreviewMarkdown = markdown,
            PreviewPages = pages,
            PreviewNote = note,
            ChartNeighbors = view.ChartNeighbors,
            Chart = room == EditorRoom.Journey || (canon && _shell.Reading.Lens == IndexLens.Chart)
                ? JourneyChartSource.For(_shell.Session, view.ChartNeighbors)
                : null,
            CanonLens = _shell.Reading.Lens,
            CanonRows = canon && book is not null ? _shell.Reading.Rows(book) : [],
            CanonReading = canon ? _shell.Reading.CanonReading : null,
            References = view.FocusMode
                ? []
                : ChapterReferences.Hits(_shell.Session, _shell.Content.Metadata, _shell.Content.InfoBox),
            OpenReferencePath = room == EditorRoom.ChapterPage ? _shell.Reading.OpenPath : null,
            ReferenceReading = room == EditorRoom.ChapterPage ? _shell.Reading.OpenReading : null,
            RailWidth = _shell.Settings.Settings.NavColumnWidth,
            ToolWidth = _shell.Settings.Settings.ContextColumnWidth,
            CanPush = view.CanPush,
            CheckOpen = view.CheckOpen,
            SendOpen = view.SendOpen,
            PushOpen = view.PushOpen,
            InProgressChrome = _shell.WorkItems.WorkingChromeIssues,
            IssueActivity = _shell.WorkItems.Activity,
            PushDone = view.PushDone,
            PushBook = book?.Title ?? "",
            PushMessage = string.IsNullOrWhiteSpace(view.PushMessage) ? _shell.Push.SuggestedMessage() : view.PushMessage,
            Packet = view.SendOpen ? _shell.Packet.Current() : null,
        }, _shell.Editor.Control);
        _shell.Editor.UpdateStatus();
    }

    public void TogglePreview()
    {
        if (_shell.Session.SelectedBook is null)
        {
            _shell.Feedback.FlashWarning("Enter a book first.");
            return;
        }

        _shell.View.Room = _shell.View.Room == EditorRoom.Reader ? EditorRoom.Draft : EditorRoom.Reader;
        _shell.View.JourneyFact = "";
        if (_shell.View.Room == EditorRoom.Reader)
            DismissOverlays();

        Show();
    }

    public void ToggleFocus()
    {
        if (_shell.View.ReadAnything)
            return;
        _shell.View.FocusMode = !_shell.View.FocusMode;
        if (_shell.View.FocusMode)
        {
            _shell.View.Room = EditorRoom.Draft;
            _shell.View.JourneyFact = "";
        }

        Show();
        _shell.Feedback.Flash(_shell.View.FocusMode ? "Focus mode on" : "Focus mode off");
    }

    public void OpenCheck()
    {
        if (_shell.Session.SelectedChapter is null)
        {
            _shell.Feedback.FlashWarning("Enter a book first.");
            return;
        }

        _shell.View.CheckOpen = true;
        _shell.View.SendOpen = false;
        _shell.View.PushOpen = false;
        _shell.Work.Close();
        Show();
    }

    public void DismissOverlays()
    {
        _shell.View.CloseOverlays();
        _shell.Work.Close();
    }

    public void Dismiss()
    {
        DismissOverlays();
        if (_shell.View.Place == StudioPlace.Page)
            Show();
    }

    (string Markdown, IReadOnlyList<byte[]> Pages, string? Note) Preview(Novolis.Manuscript.ChapterInfo? chapter)
    {
        var source = _shell.Session.EditorText;
        var heading = string.IsNullOrWhiteSpace(_shell.Content.Metadata.Title) ? chapter?.Title ?? "Chapter" : _shell.Content.Metadata.Title;
        if (_shell.View.PreviewRender == PreviewRender.Pdf)
        {
            try
            {
                var print = ChapterDraft.ForReading(source, _shell.View.PrintSettings.IncludePublicDateline, ChapterReferences.Open(_shell.Session));
                return ("", _shell.Pdf.Pages(print, heading), null);
            }
            catch (Exception ex)
            {
                return ("", [], ex.Message);
            }
        }

        var markdown = ChapterDraft.ForReading(source, includeDateline: false, ChapterReferences.Open(_shell.Session));
        if (string.IsNullOrWhiteSpace(_shell.Content.Metadata.Title))
            markdown = $"# {heading}\n\n{markdown}";
        return (markdown, [], null);
    }
}
