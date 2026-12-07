using BooksWriterStudio.Services;
using BooksWriterStudio.Ui;

namespace BooksWriterStudio.Shell;

internal sealed class PagePresenter
{
    readonly WriterShell _shell;

    public PagePresenter(WriterShell shell) => _shell = shell;

    public void Wire()
    {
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
                await _shell.Editor.LoadAsync(chapter, skipSavePrompt: false);
        };
        _shell.Surface.InsertChapterRequested += (_, where) => _ = _shell.Insertion.InsertAsync(where.Path, where.Before);
        _shell.Surface.LayoutRequested += (_, layout) => OpenPreview(layout, _shell.View.PreviewRender);
        _shell.Surface.RenderRequested += (_, render) => OpenPreview(_shell.View.PreviewLayout, render);
        _shell.Surface.InProgressChromeToggled += (_, _) => Show();
        _shell.Surface.WorkingUnpinRequested += (_, id) =>
        {
            _shell.WorkItems.UnpinWorking(new Novolis.Work.WorkIssueId(id));
            Show();
        };
    }

    public void OpenPreview(PreviewLayout layout, PreviewRender render)
    {
        _shell.View.PreviewLayout = layout;
        _shell.View.PreviewRender = render;
        _shell.View.PreviewOpen = true;
        _shell.View.RefsOpen = false;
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
        string markdown = "";
        IReadOnlyList<byte[]> pages = [];
        string? note = null;
        if (view.PreviewOpen)
            (markdown, pages, note) = Preview(chapter);

        _shell.Surface.CurrentBookForLinks = _shell.Session.SelectedBook;
        _shell.Surface.ShowPage(new PagePresentation
        {
            ChapterLabel = chapter is null ? "Chapter" : chapter.Title,
            Title = string.IsNullOrWhiteSpace(_shell.Content.Metadata.Title) ? chapter?.Title ?? "" : _shell.Content.Metadata.Title,
            Dateline = ChapterReferences.Dateline(_shell.Session, _shell.Content.Metadata, _shell.Content.InfoBox),
            Dirty = _shell.Session.IsDirty,
            ChaptersOpen = !view.FocusMode,
            ShowPov = _shell.Surface.ShowPov,
            ShowLocation = _shell.Surface.ShowLocation,
            ShowDate = _shell.Surface.ShowDate,
            ShowStatusMeta = _shell.Surface.ShowStatusMeta,
            Chapters = _shell.Content.ChapterLines(chapter),
            MarginNotes = view.CheckOpen ? _shell.Content.ChapterNotes() : [],
            PreviewOpen = view.PreviewOpen && !view.FocusMode,
            PreviewLayout = view.PreviewLayout,
            PreviewRender = view.PreviewRender,
            PreviewMarkdown = markdown,
            PreviewPages = pages,
            PreviewNote = note,
            ReferencesOpen = view.RefsOpen && !view.PreviewOpen && !view.FocusMode,
            References = view.RefsOpen
                ? ChapterReferences.Hits(_shell.Session, _shell.Content.Metadata, _shell.Content.InfoBox)
                : [],
            ReferenceReading = view.RefsOpen ? _shell.Reading.OpenReading : null,
            CanPush = view.CanPush,
            CheckOpen = view.CheckOpen,
            SendOpen = view.SendOpen,
            PushOpen = view.PushOpen,
            InProgressChrome = _shell.WorkItems.WorkingChromeIssues,
            IssueActivity = _shell.WorkItems.Activity,
            PushDone = view.PushDone,
            PushBook = _shell.Session.SelectedBook?.Title ?? "",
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

        _shell.View.PreviewOpen = !_shell.View.PreviewOpen;
        if (_shell.View.PreviewOpen)
        {
            _shell.View.RefsOpen = false;
            DismissOverlays();
        }

        Show();
    }

    public void ToggleFocus()
    {
        if (_shell.View.ReadAnything)
            return;
        _shell.View.FocusMode = !_shell.View.FocusMode;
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
