using BooksWriterStudio.Ui;
using Novolis.Manuscript.Export.Pdf;

namespace BooksWriterStudio.Shell;

/// <summary>Which studio place and overlay are on screen.</summary>
internal sealed class StudioViewState
{
    public StudioPlace Place { get; set; } = StudioPlace.Library;
    public bool CatalogOpen { get; set; }
    public PreviewLayout PreviewLayout { get; set; } = PreviewLayout.Split;
    public PreviewRender PreviewRender { get; set; } = PreviewRender.Markdown;
    public bool FocusMode { get; set; }
    public EditorRoom Room { get; set; } = EditorRoom.Draft;
    public string JourneyFact { get; set; } = "";
    public bool CheckOpen { get; set; }
    public bool SendOpen { get; set; }
    public bool PushOpen { get; set; }
    public bool PushDone { get; set; }
    public bool CanPush { get; set; }
    public string PushMessage { get; set; } = "";
    public bool WorkOpen { get; set; }
    public bool ChartNeighbors { get; set; }
    public bool ReadAnything { get; set; }
    public ManuscriptPrintSettings PrintSettings { get; set; } = new();
    public int StatusRequest { get; set; }

    public void CloseOverlays()
    {
        CheckOpen = false;
        SendOpen = false;
        PushOpen = false;
        PushDone = false;
        WorkOpen = false;
    }
}
