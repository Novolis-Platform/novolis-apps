using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BooksWriterStudio.Services;
using Novolis.Avalonia.GraphicalProfile;

namespace BooksWriterStudio.Ui;

internal sealed class PagePresentation
{
    public string ChapterLabel { get; init; } = "Chapter";
    public string Title { get; init; } = "";
    public string Dateline { get; init; } = "";
    public bool Dirty { get; init; }
    public bool ChaptersOpen { get; init; }
    public bool MarginOpen { get; init; }
    public string Status { get; init; } = "";
    public IReadOnlyList<ChapterLine> Chapters { get; init; } = [];
    public IReadOnlyList<string> MarginNotes { get; init; } = [];
    public bool ShowPov { get; init; } = true;
    public bool ShowLocation { get; init; } = true;
    public bool ShowDate { get; init; } = true;
    public bool ShowStatusMeta { get; init; }
    public bool PreviewOpen { get; init; }
    public PreviewLayout PreviewLayout { get; init; } = PreviewLayout.Split;
    public PreviewRender PreviewRender { get; init; } = PreviewRender.Markdown;
    public string PreviewMarkdown { get; init; } = "";
    public IReadOnlyList<byte[]> PreviewPages { get; init; } = [];
    public string? PreviewNote { get; init; }
    public bool ReferencesOpen { get; init; }
    public IReadOnlyList<ReferenceHit> References { get; init; } = [];
    public string? ReferenceReading { get; init; }
    public bool CanPush { get; init; }
    public bool CheckOpen { get; init; }
    public bool SendOpen { get; init; }
    public bool PushOpen { get; init; }
    public bool WorkOpen { get; init; }
    public bool PushDone { get; init; }
    public string PushBook { get; init; } = "";
    public string PushMessage { get; init; } = "";
    public PacketPresentation? Packet { get; init; }
}
