using Avalonia.Platform.Storage;
using BooksWriterStudio.Services;
using BooksWriterStudio.Ui;

namespace BooksWriterStudio;

internal sealed partial class MainWindow
{
    (PreviewPdfLayout Layout, IReadOnlyList<byte[]> Pages)? _chapterPreview;
    (PacketPresentation View, PreviewPdf Pdf)? _createdPacket;

    IReadOnlyList<byte[]> CachedPdf(string print, string title)
    {
        var layout = PreviewPdfLayout.Capture(print, title, _printSettings);
        if (_chapterPreview is { } cached && cached.Layout == layout)
            return cached.Pages;

        var pages = layout.RenderPages();
        _chapterPreview = (layout, pages);
        return pages;
    }

    void WritePreviewPacket(string markdown, string title, string path)
    {
        var reader = string.IsNullOrWhiteSpace(_packetReader) ? null : _packetReader;
        var layout = PreviewPdfLayout.Capture(markdown, title, _printSettings, reader, _printSettings.IncludeCover);
        var pages = layout.RenderPages();
        var file = PreviewPdf.Packet(path, layout.RenderPdf());
        file.SaveLocal(path);
        _createdPacket = (new PacketPresentation
        {
            Created = true,
            BookTitle = title,
            OutputPath = path,
            IncludeCover = layout.IncludeCover,
            Reader = reader ?? "",
            Pages = pages,
        }, file);
    }

    async void OnSavePdfRequested(object? sender, string? packetPath)
    {
        // Capture the action's actual document before yielding to the picker.
        var pdf = packetPath switch
        {
            null when _chapterPreview is { } chapter => PreviewPdf.Chapter(chapter.Layout),
            not null when _createdPacket is { } packet && packet.View.OutputPath == packetPath => packet.Pdf,
            _ => null,
        };
        if (pdf is null)
            return;

        try
        {
            using var destination = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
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
                _feedback.Flash($"Saved {destination!.Name}.");
        }
        catch (Exception ex)
        {
            _feedback.FlashError($"Could not save PDF: {ex.Message}");
        }
    }
}
