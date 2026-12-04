using System.Text;
using System.Text.RegularExpressions;
using BooksWriterStudio.Services;
using Novolis.Manuscript.Export.Pdf;

namespace BooksWriterStudio.Unit;

public sealed class PreviewPdfTests
{
    const string Markdown = "# Harbor\n\nText from an unsaved chapter.";

    [Test]
    public async Task Chapter_save_uses_the_rendered_trim_and_text_pages_not_a_screenshot()
    {
        var settings = new ManuscriptPrintSettings { PageWidthInches = 5, PageHeightInches = 8, IncludeCover = true };
        var layout = PreviewPdfLayout.Capture(Markdown, "Harbor", settings);
        var pages = layout.RenderPages();
        settings.PageWidthInches = 7;
        var path = Path.GetTempFileName();
        try
        {
            PreviewPdf.Chapter(layout).SaveLocal(path);
            var pdf = Encoding.Latin1.GetString(File.ReadAllBytes(path));
            await Assert.That(layout != PreviewPdfLayout.Capture(Markdown, "Harbor", settings)).IsTrue();
            await Assert.That(pages.Count).IsEqualTo(1);
            await Assert.That(pdf.StartsWith("%PDF-", StringComparison.Ordinal)).IsTrue();
            await Assert.That(pdf).Contains("/Font");
            await Assert.That(pdf).DoesNotContain("/Subtype /Image");
            await Assert.That(Regex.IsMatch(pdf, @"/MediaBox\s*\[\s*0\s+0\s+360(?:\.0+)?\s+576(?:\.0+)?\s*\]"))
                .IsTrue();
            await Assert.That(Regex.Matches(pdf, @"/Type\s*/Page\b").Count).IsEqualTo(pages.Count);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task Packet_save_preserves_the_original_watermarked_cover_pdf_and_same_file()
    {
        var root = Directory.CreateTempSubdirectory("preview-packet-");
        try
        {
            var original = Path.Combine(root.FullName, "reader.pdf");
            var copy = Path.Combine(root.FullName, "copy.pdf");
            var layout = PreviewPdfLayout.Capture(Markdown, "Harbor", new(), reader: "Ada", includeCover: true);
            var bytes = layout.RenderPdf();
            await Assert.That(layout.RenderPages().Count > 1).IsTrue();
            File.WriteAllBytes(original, bytes);
            var savedAt = File.GetLastWriteTimeUtc(original);
            var packet = PreviewPdf.Packet(original, bytes);

            packet.SaveLocal(Path.Combine(root.FullName, ".", "reader.pdf"));
            await Assert.That(File.GetLastWriteTimeUtc(original)).IsEqualTo(savedAt);
            await Assert.That(File.ReadAllBytes(original).SequenceEqual(bytes)).IsTrue();
            File.WriteAllBytes(copy, new byte[bytes.Length + 100]);
            packet.SaveLocal(copy);
            await Assert.That(File.ReadAllBytes(copy).SequenceEqual(bytes)).IsTrue();
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Test]
    public async Task Cancel_skips_rendering_and_failed_render_preserves_existing_destination()
    {
        var pdf = PreviewPdf.Chapter(PreviewPdfLayout.Capture("", "Invalid source", new()));
        await Assert.That(await pdf.SaveAsync(null)).IsFalse();

        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "Keep this document");
            await Assert.That(() => pdf.SaveLocal(path)).ThrowsExactly<ArgumentException>();
            await Assert.That(File.ReadAllText(path)).IsEqualTo("Keep this document");
        }
        finally
        {
            File.Delete(path);
        }
    }
}
