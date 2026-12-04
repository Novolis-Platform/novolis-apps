using System.Text.Json;
using Novolis.Manuscript.Export.Pdf;

namespace BooksWriterStudio.Services;

/// <summary>Value key for the page cache and the exact print inputs used by both painters.</summary>
internal sealed record PreviewPdfLayout(string Markdown, string Title, string SettingsJson, string? Reader, bool IncludeCover)
{
    public static PreviewPdfLayout Capture(
        string markdown, string title, ManuscriptPrintSettings settings, string? reader = null, bool includeCover = false) =>
        new(markdown, title, JsonSerializer.Serialize(settings), reader, includeCover);

    // Print settings are mutable. A serialized snapshot also includes new layout options in cache equality.
    ManuscriptPrintSettings Settings() => JsonSerializer.Deserialize<ManuscriptPrintSettings>(SettingsJson)!;

    public IReadOnlyList<byte[]> RenderPages() =>
        BookPdfWriter.RenderChapterPngs(Markdown, Title, Settings(), Reader, IncludeCover);

    public byte[] RenderPdf()
    {
        var temp = Path.GetTempFileName();
        try
        {
            BookPdfWriter.WriteChapterPdf(Markdown, Title, temp, Settings(), Reader, IncludeCover);
            return File.ReadAllBytes(temp);
        }
        finally
        {
            File.Delete(temp);
        }
    }
}
