using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BooksWriterStudio.Services;
using Novolis.Avalonia.GraphicalProfile;

namespace BooksWriterStudio.Ui;

internal sealed class PreviewPresentation
{
    public string ChapterLabel { get; init; } = "Chapter";
    public PreviewLayout Layout { get; init; } = PreviewLayout.Full;
    public PreviewRender Render { get; init; } = PreviewRender.Markdown;
    public string Markdown { get; init; } = "";
    public IReadOnlyList<byte[]> PdfPages { get; init; } = [];
    public string? Note { get; init; }
}
