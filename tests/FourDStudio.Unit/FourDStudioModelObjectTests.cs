using FourDStudio;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Cad.Primitives;
using Novolis.Modeling;

namespace FourDStudio.Unit;

public sealed class FourDStudioModelObjectTests
{
    [Test]
    public async Task Linked_sailboat_keeps_selectable_read_only_parts_and_scene_states()
    {
        var path = @"d:\novolis\novolis-governance\schemas\cad\examples\classification-sailboat.cadjson";
        var cottage = @"d:\novolis\novolis-lab\labs\cad\BlueprintCottage\docs\demo-cottage.cadjson";
        await Assert.That(File.Exists(path)).IsTrue();
        await Assert.That(File.Exists(cottage)).IsTrue();

        var session = new SceneSessionService();
        session.ReplaceDocument(SceneDocument.CreateStage("Probe"), path: null);
        var host = new FourDStudioSession(session);
        await Assert.That(host.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = FourDStudioSession.LinkCadAction,
            Path = path,
        }).Ok).IsTrue();
        await Assert.That(host.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = FourDStudioSession.LinkCadAction,
            Path = cottage,
        }).Ok).IsTrue();
        await Assert.That(session.Document.Models).Count().IsEqualTo(2);

        var model = session.Document.Models!.First(item => item.Path.Contains("sailboat", StringComparison.OrdinalIgnoreCase));
        var group = session.Document.Find(model.GroupId)!;
        var hatchMesh = session.Document.Nodes.OfType<MeshNode>().First(node => node.Name == "FOREHATCH");
        session.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = SceneSessionActionIds.Select,
            NodeId = hatchMesh.Id.ToString(),
        });
        await Assert.That(session.Document.SelectionId).IsEqualTo(hatchMesh.Id);

        host.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = SceneSessionActionIds.SetTransform,
            NodeId = hatchMesh.Id.ToString(),
            X = 4,
            Y = 1,
            Z = 2,
            Rx = 0,
            Ry = 90,
            Rz = 0,
        }.With("sx", 2).With("sy", 2).With("sz", 2));
        await Assert.That(group.Transform.Position[0]).IsEqualTo(4);
        await Assert.That(group.Transform.RotationDeg[1]).IsEqualTo(90);
        await Assert.That(group.Transform.Scale[0]).IsEqualTo(2);
        await Assert.That(hatchMesh.Transform.Position[0]).IsNotEqualTo(4);

        var rename = host.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = SceneSessionActionIds.Rename,
            NodeId = hatchMesh.Id.ToString(),
            Name = "Hacked",
        });
        await Assert.That(rename.Ok).IsFalse();
        await Assert.That(session.Document.Find(hatchMesh.Id)!.Name).IsEqualTo("FOREHATCH");

        host.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = SceneSessionActionIds.SetVisible,
            NodeId = hatchMesh.Id.ToString(),
        }.With("visible", "false"));
        await Assert.That(group.Visible).IsFalse();
        await Assert.That(session.Document.IsEffectivelyVisible(hatchMesh)).IsFalse();
        host.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = SceneSessionActionIds.SetVisible,
            NodeId = group.Id.ToString(),
        }.With("visible", "true"));

        var hatch = FourDStudioCommands.DiscoverModelStates(model)
            .First(channel => channel.EntityId == hatchMesh.Id && channel.Kind is CadStateKind.Open or CadStateKind.Slide);
        var closed = hatchMesh.Vertices is { Length: > 2 } verts ? verts.ToArray() : [];
        var written = FourDStudioCommands.SetModelState(session.Document, hatchMesh.Id, hatch.Id, 100f);
        await Assert.That(written).IsGreaterThan(50f);
        await Assert.That(model.States![hatch.Id]).IsGreaterThan(50f);
        var opened = session.Document.Nodes.OfType<MeshNode>().First(node => node.Name == "FOREHATCH");
        await Assert.That(opened.Vertices).IsNotNull();
        await Assert.That(VerticesDiffer(closed, opened.Vertices!)).IsTrue();

        session.Document.Tracks =
        [
            new SceneTrack
            {
                NodeId = model.GroupId,
                Channel = "state",
                StateId = hatch.Id,
                Keys =
                [
                    new SceneKeyframe { Time = 0, Scalar = 0 },
                    new SceneKeyframe { Time = 1, Scalar = 100 },
                ],
            },
        ];
        await Assert.That(FourDStudioCommands.ApplyAnimation(session.Document, 0)).IsTrue();
        await Assert.That(model.States[hatch.Id]).IsEqualTo(0);
        await Assert.That(FourDStudioCommands.ApplyAnimation(session.Document, 1)).IsTrue();
        await Assert.That(model.States[hatch.Id]).IsEqualTo(100);
        await Assert.That(session.Document.Models).Count().IsEqualTo(2);
        await Assert.That(session.Document.Find(model.GroupId)!.Transform.Scale[0]).IsEqualTo(2);
    }

    [Test]
    public async Task Books_model9_opens_against_the_current_iris_pin()
    {
        var path = @"D:\repos\books\assets\ships\waverider\waverider-model9.cadjson";
        await Assert.That(File.Exists(path)).IsTrue();
        var document = CadDocumentFile.Open(path);
        await Assert.That(document.Entities.Count).IsGreaterThan(10);
    }

    [Test]
    public async Task Linked_calypso_is_one_stage_object_with_selectable_hatch_and_lamp_state()
    {
        var path = @"d:\novolis\_calypso-arr002\generated\calypso.cadjson";
        await Assert.That(File.Exists(path)).IsTrue();

        var session = new SceneSessionService();
        session.ReplaceDocument(SceneDocument.CreateStage("Calypso"), path: null);
        var host = new FourDStudioSession(session);
        var linked = host.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = FourDStudioSession.LinkCadAction,
            Path = path,
        });
        await Assert.That(linked.Ok).IsTrue();
        await Assert.That(session.Document.Models).Count().IsEqualTo(1);

        var model = session.Document.Models!.Single();
        var group = session.Document.Find(model.GroupId)!;
        var mesh = session.Document.Nodes.OfType<MeshNode>().First(node => StageFolders.IsUnderModel(session.Document, node));
        session.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = SceneSessionActionIds.Select,
            NodeId = mesh.Id.ToString(),
        });
        await Assert.That(session.Document.SelectionId).IsEqualTo(mesh.Id);

        session.Execute(new Novolis.Agent.Core.AgentCommand
        {
            ActionId = SceneSessionActionIds.SetTransform,
            NodeId = mesh.Id.ToString(),
            X = 12,
            Y = 0,
            Z = -4,
            Ry = 45,
        }.With("sx", 0.5f).With("sy", 0.5f).With("sz", 0.5f));
        await Assert.That(group.Transform.Position[0]).IsEqualTo(12);
        await Assert.That(group.Transform.RotationDeg[1]).IsEqualTo(45);
        await Assert.That(group.Transform.Scale[0]).IsEqualTo(0.5f);
        await Assert.That(mesh.Transform.Position[0]).IsNotEqualTo(12);

        var states = FourDStudioCommands.DiscoverModelStates(model);
        await Assert.That(states.Any(channel => channel.Kind is CadStateKind.Open or CadStateKind.Slide)).IsTrue();
        await Assert.That(states.Any(channel => channel.Kind is CadStateKind.Intensity or CadStateKind.Dim)).IsTrue();
        var hatch = states.First(channel => channel.Kind is CadStateKind.Open or CadStateKind.Slide);
        var written = FourDStudioCommands.SetModelState(session.Document, group.Id, hatch.Id, 100f);
        await Assert.That(written).IsGreaterThan(50f);
        await Assert.That(session.Document.Models).Count().IsEqualTo(1);
        await Assert.That(session.Document.Nodes.Count(node => StageFolders.IsUnderModel(session.Document, node))).IsGreaterThan(10);
    }

    private static bool VerticesDiffer(float[] before, float[] after)
    {
        if (before.Length == 0 || after.Length == 0)
            return after.Length > 0;
        var count = System.Math.Min(before.Length, after.Length);
        for (var i = 0; i < count; i++)
        {
            if (System.Math.Abs(before[i] - after[i]) > 0.0001f)
                return true;
        }

        return before.Length != after.Length;
    }
}
