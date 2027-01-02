using FourDStudio;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Modeling;

namespace FourDStudio.Unit;

public sealed class FourDStudioTwoModelEvalTests
{
    [Test]
    public async Task Two_linked_models_both_evaluate_meshes()
    {
        var sailboat = @"d:\novolis\novolis-governance\schemas\cad\examples\classification-sailboat.cadjson";
        var cottage = @"d:\novolis\novolis-lab\labs\cad\BlueprintCottage\docs\demo-cottage.cadjson";
        await Assert.That(File.Exists(sailboat)).IsTrue();
        await Assert.That(File.Exists(cottage)).IsTrue();

        var session = new SceneSessionService();
        session.ReplaceDocument(SceneDocument.CreateStage("Probe"), path: null);
        var host = new FourDStudioSession(session);
        await Assert.That(host.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = FourDStudioSession.LinkCadAction,
            Path = sailboat,
        }).Ok).IsTrue();
        await Assert.That(host.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = FourDStudioSession.LinkCadAction,
            Path = cottage,
        }).Ok).IsTrue();

        var first = session.Document.Models![0];
        var second = session.Document.Models[1];
        var evaluated = session.Evaluator.Cache.EvaluatedMeshes;
        await Assert.That(evaluated.Count(mesh => first.EntityIds.Contains(mesh.SourceId))).IsGreaterThan(0);
        await Assert.That(evaluated.Count(mesh => second.EntityIds.Contains(mesh.SourceId))).IsGreaterThan(0);
    }

    [Test]
    public async Task Linked_station_and_worker_bee_keep_independent_hierarchy()
    {
        var station = @"D:\repos\books\assets\stations\hub-station\hub-station.cadjson";
        var bee = @"D:\repos\books\assets\ships\worker-bee\worker-bee-a.cadjson";
        await Assert.That(File.Exists(station)).IsTrue();
        await Assert.That(File.Exists(bee)).IsTrue();

        var session = new SceneSessionService();
        session.ReplaceDocument(SceneDocument.CreateStage("Probe"), path: null);
        var host = new FourDStudioSession(session);
        await Assert.That(host.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = FourDStudioSession.LinkCadAction,
            Path = station,
        }).Ok).IsTrue();
        await Assert.That(host.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = FourDStudioSession.LinkCadAction,
            Path = bee,
        }).Ok).IsTrue();

        var stationModel = session.Document.Models![0];
        var beeModel = session.Document.Models[1];
        await Assert.That(stationModel.EntityIds.Intersect(beeModel.EntityIds)).IsEmpty();

        var pier = session.Document.Nodes.OfType<MeshNode>()
            .First(mesh => mesh.Name.Contains("Cargo pier walking deck", StringComparison.OrdinalIgnoreCase));
        await Assert.That(session.Document.FindModelForNode(pier.Id)?.GroupId).IsEqualTo(stationModel.GroupId);

        var beeHull = session.Document.Nodes.OfType<MeshNode>()
            .First(mesh => mesh.Name.StartsWith("WB-", StringComparison.OrdinalIgnoreCase));
        await Assert.That(session.Document.FindModelForNode(beeHull.Id)?.GroupId).IsEqualTo(beeModel.GroupId);

        var evaluated = session.Evaluator.Cache.EvaluatedMeshes;
        await Assert.That(evaluated.Count(mesh => stationModel.EntityIds.Contains(mesh.SourceId))).IsGreaterThan(4);
        await Assert.That(evaluated.Count(mesh => beeModel.EntityIds.Contains(mesh.SourceId))).IsGreaterThan(0);
    }
}
