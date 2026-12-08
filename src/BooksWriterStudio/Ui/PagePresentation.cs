using BooksWriterStudio.Services;
using Novolis.Work;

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
    public EditorRoom Room { get; init; } = EditorRoom.Draft;
    public PreviewLayout PreviewLayout { get; init; } = PreviewLayout.Split;
    public PreviewRender PreviewRender { get; init; } = PreviewRender.Markdown;
    public string PreviewMarkdown { get; init; } = "";
    public IReadOnlyList<byte[]> PreviewPages { get; init; } = [];
    public string? PreviewNote { get; init; }
    public bool ChartNeighbors { get; init; }
    public JourneyChartModel? Chart { get; init; }
    public IReadOnlyList<ReferenceHit> References { get; init; } = [];
    public string? OpenReferencePath { get; init; }
    public string? ReferenceReading { get; init; }
    public bool CanonHasProblems { get; init; }
    public IndexLens CanonLens { get; init; } = IndexLens.People;
    public IReadOnlyList<StudioIndexRow> CanonRows { get; init; } = [];
    public string? CanonReading { get; init; }
    public double RailWidth { get; init; } = 260;
    public double ToolWidth { get; init; } = 420;
    public bool CanPush { get; init; }
    public bool CheckOpen { get; init; }
    public bool SendOpen { get; init; }
    public bool PushOpen { get; init; }
    public IReadOnlyList<WorkIssue> InProgressChrome { get; init; } = [];
    public IReadOnlyDictionary<string, WorkIssueActivity> IssueActivity { get; init; } =
        new Dictionary<string, WorkIssueActivity>();
    public bool PushDone { get; init; }
    public string PushBook { get; init; } = "";
    public string PushMessage { get; init; } = "";
    public PacketPresentation? Packet { get; init; }
}
