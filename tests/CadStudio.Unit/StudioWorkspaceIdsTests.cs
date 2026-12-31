namespace CadStudio.Unit;

public sealed class StudioWorkspaceIdsTests
{
    [Test]
    public async Task Parse_TreatsPlanDraftModelStageRenderingAndSimulationAsViews()
    {
        await Assert.That(StudioWorkspaceIds.Parse("plan")).IsEqualTo(StudioWorkspace.Draft2D);
        await Assert.That(StudioWorkspaceIds.Parse("draft3d")).IsEqualTo(StudioWorkspace.Draft3D);
        await Assert.That(StudioWorkspaceIds.Parse("model")).IsEqualTo(StudioWorkspace.Model);
        await Assert.That(StudioWorkspaceIds.Parse("stage")).IsEqualTo(StudioWorkspace.Stage);
        await Assert.That(StudioWorkspaceIds.Parse("rendering")).IsEqualTo(StudioWorkspace.Rendering);
        await Assert.That(StudioWorkspaceIds.Parse("render")).IsEqualTo(StudioWorkspace.Rendering);
        await Assert.That(StudioWorkspaceIds.Parse("simulation")).IsEqualTo(StudioWorkspace.Simulation);
        await Assert.That(StudioWorkspaceIds.Parse("walkabout")).IsEqualTo(StudioWorkspace.Walkabout);
        await Assert.That(StudioWorkspaceIds.Parse("ship")).IsEqualTo(StudioWorkspace.Ship);
        await Assert.That(StudioWorkspaceIds.ToDisplay(StudioWorkspace.Ship)).IsEqualTo("Ship");
        await Assert.That(StudioWorkspaceIds.ToDisplay(StudioWorkspace.Rendering)).IsEqualTo("Rendering");
        await Assert.That(StudioWorkspaceIds.ToDisplay(StudioWorkspace.Simulation)).IsEqualTo("Simulation");
        await Assert.That(StudioWorkspaceIds.ToDisplay(StudioWorkspace.Walkabout)).IsEqualTo("Walkabout");
    }
}
