using BooksWriterStudio.Services;
using BooksWriterStudio.Ui;
using Novolis.Manuscript.Export.Pdf;

namespace BooksWriterStudio;

internal sealed partial class MainWindow
{
    enum StudioPlace { Library, Page, Lookup, Index }

    StudioPlace _place = StudioPlace.Library;
    PreviewLayout _previewLayout = PreviewLayout.Split;
    PreviewRender _previewRender = PreviewRender.Markdown;
    bool _focusMode;
    bool _previewOpen;
    bool _checkOpen;
    ManuscriptPrintSettings _printSettings = new();

    void WirePage()
    {
        _surface.SavePdfRequested += OnSavePdfRequested;
        _surface.PreviewRequested += (_, _) => TogglePreview();
        _surface.CheckRequested += (_, _) => OpenCheck();
        _surface.DismissOverlayRequested += (_, _) => DismissOverlay();
        _surface.ChapterListViewChanged += (_, _) =>
        {
            if (_session.SelectedBook is not null)
                ShowPage();
        };
        _surface.CloseRequested += (_, _) =>
        {
            _readAnythingMode = false;
            _createdPacket = null;
            ShowPage();
        };
        _surface.ChapterChosen += async (_, path) =>
        {
            if (_session.SelectedBook?.Chapters.FirstOrDefault(c => c.FilePath == path) is { } chapter)
                await LoadChapterAsync(chapter, skipSavePrompt: false);
        };
        _surface.InsertChapterRequested += (_, where) => _ = InsertChapterAsync(where.Path, where.Before);
        _surface.LayoutRequested += (_, layout) => OpenPreview(layout, _previewRender);
        _surface.RenderRequested += (_, render) => OpenPreview(_previewLayout, render);
    }

    void OpenPreview(PreviewLayout layout, PreviewRender render)
    {
        _previewLayout = layout;
        _previewRender = render;
        _previewOpen = true;
        _refsOpen = false;
        ShowPage();
    }

    void ShowPage()
    {
        if (!_catalogOpen || _session.SelectedBook is null)
        {
            ShowLibrary();
            return;
        }

        _place = StudioPlace.Page;
        _surface.ActiveMenu = null;
        var chapter = _session.SelectedChapter;
        string markdown = "";
        IReadOnlyList<byte[]> pages = [];
        string? note = null;
        if (_previewOpen)
        {
            var source = _session.EditorText;
            var heading = string.IsNullOrWhiteSpace(_content.Metadata.Title) ? chapter?.Title ?? "Chapter" : _content.Metadata.Title;
            if (_previewRender == PreviewRender.Pdf)
            {
                try
                {
                    var print = ChapterDraft.ForReading(source, _printSettings.IncludePublicDateline);
                    pages = CachedPdf(print, heading);
                }
                catch (Exception ex)
                {
                    note = ex.Message;
                }
            }
            else
            {
                markdown = ChapterDraft.ForReading(source, includeDateline: false);
                if (string.IsNullOrWhiteSpace(_content.Metadata.Title))
                    markdown = $"# {heading}\n\n{markdown}";
            }
        }

        _surface.ShowPage(new PagePresentation
        {
            ChapterLabel = chapter is null ? "Chapter" : chapter.Title,
            Title = string.IsNullOrWhiteSpace(_content.Metadata.Title) ? chapter?.Title ?? "" : _content.Metadata.Title,
            Dateline = ChapterDraft.Dateline(_content.Metadata),
            Dirty = _session.IsDirty,
            ChaptersOpen = !_focusMode,
            ShowPov = _surface.ShowPov,
            ShowLocation = _surface.ShowLocation,
            ShowDate = _surface.ShowDate,
            ShowStatusMeta = _surface.ShowStatusMeta,
            Chapters = _content.ChapterLines(chapter),
            MarginNotes = _checkOpen ? _content.ChapterNotes() : [],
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

    void ToggleFocusMode()
    {
        if (_readAnythingMode)
            return;

        _focusMode = !_focusMode;
        ShowPage();
        _feedback.Flash(_focusMode ? "Focus mode on" : "Focus mode off");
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

    void DismissFlags()
    {
        _checkOpen = false;
        _sendOpen = false;
        _pushOpen = false;
        _pushDone = false;
    }

    void DismissOverlay()
    {
        DismissFlags();
        if (_place == StudioPlace.Page)
            ShowPage();
    }
}
