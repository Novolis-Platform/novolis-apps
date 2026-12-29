using Novolis.Cad.Primitives;

namespace CadStudio;

internal static class CadStudioSceneRefresh
{
    public static bool NeedsRebuild(int stamp, int bridgedStamp, bool sceneEmpty) =>
        sceneEmpty || stamp != bridgedStamp;

    public static bool NeedsRebuild(CadDocument document, int bridgedStamp, bool sceneEmpty) =>
        NeedsRebuild(CadDocumentStamp.Compute(document), bridgedStamp, sceneEmpty);
}
