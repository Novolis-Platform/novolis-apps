using Avalonia.Platform.Storage;
using BooksWriterStudio.Services;
using BooksWriterStudio.Ui;

namespace BooksWriterStudio.Shell;

internal sealed class PdfDocuments
{
    readonly WriterShell _shell;
    (PreviewPdfLayout Layout, IReadOnlyList<byte[]> Pages)? _chapter;

    public PdfDocuments(WriterShell shell) => _shell = shell;

    public (PacketPresentation View, PreviewPdf Pdf)? Created { get; private set; }

    public void Wire() => _shell.Surface.SavePdfRequested += OnSaveRequested;

    public IReadOnlyList<byte[]> Pages(string print, string title)
    {
        var layout = PreviewPdfLayout.Capture(print, title, _shell.View.PrintSettings);
        if (_chapter is { } cached && cached.Layout == layout)
            return cached.Pages;
        var pages = layout.RenderPages();
        _chapter = (layout, pages);
        return pages;
    }

    public void WritePacket(string markdown, string title, string path, string readerName)
    {
        var reader = string.IsNullOrWhiteSpace(readerName) ? null : readerName;
        var settings = _shell.View.PrintSettings;
        var layout = PreviewPdfLayout.Capture(markdown, title, settings, reader, settings.IncludeCover);
        var pages = layout.RenderPages();
        var file = PreviewPdf.Packet(path, layout.RenderPdf());
        file.SaveLocal(path);
        Created = (new PacketPresentation
        {
            Created = true,
            BookTitle = title,
            OutputPath = path,
            IncludeCover = layout.IncludeCover,
            Reader = reader ?? "",
            Pages = pages,
        }, file);
    }

    public void Clear() => Created = null;

    async void OnSaveRequested(object? sender, string? packetPath)
    {
        var pdf = packetPath switch
        {
            null when _chapter is { } chapter => PreviewPdf.Chapter(chapter.Layout),
            not null when Created is { } packet && packet.View.OutputPath == packetPath => packet.Pdf,
            _ => null,
        };
        if (pdf is null)
            return;

        try
        {
            using var destination = await _shell.Window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save PDF",
                SuggestedFileName = pdf.SuggestedName,
                DefaultExtension = "pdf",
                ShowOverwritePrompt = true,
                FileTypeChoices = [new FilePickerFileType("PDF document")
                {
                    Patterns = ["*.pdf"],
                    MimeTypes = ["application/pdf"],
                    AppleUniformTypeIdentifiers = ["com.adobe.pdf"],
                }],
            });
            if (await pdf.SaveAsync(destination))
                _shell.Feedback.Flash($"Saved {destination!.Name}.");
        }
        catch (Exception ex)
        {
            _shell.Feedback.FlashError($"Could not save PDF: {ex.Message}");
        }
    }
}
