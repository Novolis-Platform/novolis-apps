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
}
