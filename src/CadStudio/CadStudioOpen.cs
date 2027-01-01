namespace CadStudio;

/// <summary>File-open workspace choice: keep Draft 3D and Walkabout, otherwise Plan.</summary>
internal static class CadStudioOpen
{
    internal static StudioWorkspace WorkspaceAfterOpen(StudioWorkspace current, bool walkabout)
    {
        if (current == StudioWorkspace.Simulation)
            return StudioWorkspace.Simulation;
        if (walkabout || current == StudioWorkspace.Draft3D || current == StudioWorkspace.Ship)
            return StudioWorkspace.Draft3D;
        return StudioWorkspace.Draft2D;
    }

    internal static bool CanRestoreLastDocument(string? path) =>
        !string.IsNullOrWhiteSpace(path)
        && File.Exists(path)
        && !CadStudioRecentFiles.IsShipPath(path);
}
