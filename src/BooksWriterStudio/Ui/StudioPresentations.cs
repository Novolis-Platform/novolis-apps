using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BooksWriterStudio.Services;
using Novolis.Avalonia.GraphicalProfile;

namespace BooksWriterStudio.Ui;

internal sealed record LibraryBookRow(string? SeriesId, string BookId, string Title, string Detail);

internal sealed class LibraryPresentation
{
    public string RepoName { get; init; } = "";
    public string LocalPath { get; init; } = "";
    public string Remote { get; init; } = "No remote";
    public bool HasRepo { get; init; }
    public string? ManuscriptFolder { get; init; }
    public bool AutomaticSrc { get; init; }
    public bool AskForFolder { get; init; }
    public IReadOnlyList<LibraryBookRow> Books { get; init; } = [];
}

internal sealed record ChapterLine(
    string Number,
    string Title,
    string Id,
    bool Active,
    string Pov = "",
    string Location = "",
    string Date = "",
    string Status = "",
    string? SourcePath = null,
    bool CanInsert = false);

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

internal enum PreviewLayout
{
    Full,
    Split,
}

internal enum PreviewRender
{
    Markdown,
    Pdf,
}

internal sealed class PreviewPresentation
{
    public string ChapterLabel { get; init; } = "Chapter";
    public PreviewLayout Layout { get; init; } = PreviewLayout.Full;
    public PreviewRender Render { get; init; } = PreviewRender.Markdown;
    public string Markdown { get; init; } = "";
    public IReadOnlyList<byte[]> PdfPages { get; init; } = [];
    public string? Note { get; init; }
}

internal sealed class LookupPresentation
{
    public string Query { get; init; } = "";
    public string Prose { get; init; } = "";
    public IReadOnlyList<ReferenceHit> Hits { get; init; } = [];
    public string? Reading { get; init; }
    public bool ReadAnything { get; init; }
}

internal sealed class PacketPresentation
{
    public string BookTitle { get; init; } = "";
    public bool ThisChapter { get; init; } = true;
    public bool ChosenChapters { get; init; }
    public bool WholeBook { get; init; }
    public IReadOnlyList<(string Id, string Title, bool On)> Chapters { get; init; } = [];
    public string Reader { get; init; } = "";
    public bool IncludeCover { get; init; } = true;
    public bool Created { get; init; }
    public string? OutputPath { get; init; }
    public IReadOnlyList<byte[]> Pages { get; init; } = [];
}

internal sealed record BookPick(string? SeriesId, string BookId);
