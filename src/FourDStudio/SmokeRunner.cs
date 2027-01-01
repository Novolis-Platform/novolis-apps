using System.Text.Json;
using Novolis.Cad.Primitives;
using Novolis.Modeling;

namespace FourDStudio;

public static class SmokeRunner
{
    public static int Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "novolis-fourd-smoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var cadPath = Path.Combine(root, "part.cadjson");
            var cad = new CadDocument { Name = "SmokePart" };
            cad.Entities.Add(new CadEntity
            {
                Kind = "box",
                Name = "Mass",
                Center = [0, 0.5f, 0],
                HalfExtents = [0.5f, 0.5f, 0.5f],
                Material = "Steel",
                Coating = "Cabin-white",
            });
            cad.Entities.Add(new CadEntity
            {
                Kind = "camera",
                Name = "CadCamera",
                Center = [3, 2, 4],
            });
            cad.Entities.Add(new CadEntity
            {
                Kind = "opening",
                Name = "HATCH",
                OpeningType = "hatch",
                Height = 0.8f,
                Thickness = 0.04f,
                Tags = ["opening", "hatch", "closed"],
                Footprint = [[-0.3f, 1f, -0.2f], [0.3f, 1f, -0.2f], [0.3f, 1f, 0.2f], [-0.3f, 1f, 0.2f]],
            });
            File.WriteAllText(cadPath, JsonSerializer.Serialize(cad, CadJson.Options));

            var otherPath = Path.Combine(root, "bee.cadjson");
            var bee = new CadDocument { Name = "Bee" };
            bee.Entities.Add(new CadEntity
            {
                Kind = "box",
                Name = "Body",
                Center = [2, 0.4f, 0],
                HalfExtents = [0.3f, 0.3f, 0.3f],
            });
            File.WriteAllText(otherPath, JsonSerializer.Serialize(bee, CadJson.Options));

            var stage = SceneDocument.CreateStage("Smoke");
            if (stage.Nodes.OfType<CameraNode>().Any(camera => camera.Name == "CadCamera"))
                throw new InvalidOperationException("Empty stage imported a CAD camera.");
            if (stage.Nodes.OfType<GroupNode>().All(group => group.Name != StageFolders.Models))
                throw new InvalidOperationException("Stage is missing the Models list.");

            stage = FourDStudioCommands.LinkCad(stage, cadPath);
            stage = FourDStudioCommands.LinkCad(stage, otherPath);
            if (stage.Models is not { Count: 2 })
                throw new InvalidOperationException("Stage did not keep both models.");
            if (stage.Nodes.OfType<CameraNode>().Any(camera => camera.Name == "CadCamera"))
                throw new InvalidOperationException("Link CAD imported a CAD camera.");
            if (stage.Nodes.OfType<GroupNode>().Count(group => group.Name is "SmokePart" or "part" or "Bee" or "bee") < 2
                && stage.Models.Count != 2)
                throw new InvalidOperationException("Linked models are missing.");

            var partModel = stage.Models.First(model => model.Name is "part" or "SmokePart");
            var hatch = FourDStudioCommands.DiscoverModelStates(partModel)
                .FirstOrDefault(channel => channel.Kind is CadStateKind.Open or CadStateKind.Slide)
                ?? throw new InvalidOperationException("Linked hatch had no open state.");
            FourDStudioCommands.SetModelState(stage, partModel.GroupId, hatch.Id, 100f);
            if (stage.Models.Count != 2)
                throw new InvalidOperationException("Opening a hatch split the linked model.");
            FourDStudioCommands.BindLook(stage, partModel.GroupId, "cad.coating.cabin-white");
            var cadMesh = stage.Nodes.OfType<MeshNode>().First(mesh => mesh.Name == "Mass");
            var material = stage.Nodes.OfType<MaterialNode>().First(node => node.Id == cadMesh.MaterialId);
            if (material.RecipeId != "cad.coating.cabin-white")
                throw new InvalidOperationException("Look recipe was not bound.");

            var beeGroup = stage.Find(stage.Models.First(model => model.Name is "bee" or "Bee").GroupId)
                ?? throw new InvalidOperationException("Bee model group missing.");
            stage.Tracks =
            [
                new SceneTrack
                {
                    NodeId = beeGroup.Id,
                    Channel = "position",
                    Keys =
                    [
                        new SceneKeyframe { Time = 0, Vector = [0, 0, 0] },
                        new SceneKeyframe { Time = 1, Vector = [2, 0, 0] },
                    ],
                },
            ];
            SceneTimeEvaluator.Evaluate(stage, 1);
            if (Math.Abs(beeGroup.Transform.Position[0] - 2) > 0.001f)
                throw new InvalidOperationException("Animation did not evaluate.");

            var cameras = stage.Nodes.OfType<CameraNode>().ToList();
            var close = new CameraNode { Name = "Close", ParentId = cameras[0].ParentId };
            var fill = new CameraNode { Name = "Fill", ParentId = cameras[0].ParentId };
            var rail = new CameraNode { Name = "Rail", ParentId = cameras[0].ParentId };
            var path = new SplineNode
            {
                Name = "RailPath",
                Points = [[0, 2, 8], [8, 2, 8]],
            };
            stage.Nodes.Add(close);
            stage.Nodes.Add(fill);
            stage.Nodes.Add(rail);
            stage.Nodes.Add(path);
            StageFolders.Apply(stage);
            FourDStudioCommands.PutCameraOnRail(stage, rail.Id, path.Id);
            FourDStudioCommands.AddShot(stage, 0, [cameras[0].Id]);
            FourDStudioCommands.AddShot(stage, 0.4f, [rail.Id]);
            FourDStudioCommands.AddShot(stage, 0.8f, [cameras[0].Id, close.Id]);
            FourDStudioCommands.AddShot(stage, 1.2f, [cameras[0].Id, close.Id, rail.Id]);
            FourDStudioCommands.AddShot(stage, 1.6f, [cameras[0].Id, close.Id, rail.Id, fill.Id]);
            if (StageProgramResolver.Resolve(stage, 0.5f).Cameras[0].Id != rail.Id)
                throw new InvalidOperationException("Scene cut did not jump to the rail camera.");
            if (StageProgramResolver.Resolve(stage, 0.9f).Layout != StageProgramResolver.Stack)
                throw new InvalidOperationException("Two-camera multicam did not stack.");
            if (StageProgramResolver.Resolve(stage, 1.3f).Cameras.Count != 3)
                throw new InvalidOperationException("Three-camera multicam did not keep three views.");
            if (StageProgramResolver.Resolve(stage, 1.7f).Layout != StageProgramResolver.Grid)
                throw new InvalidOperationException("Four-camera multicam did not become 2x2.");

            SceneTimeEvaluator.Evaluate(stage, 0.4f);
            var evaluator = new SceneEvaluator();
            evaluator.Bind(stage);
            _ = evaluator.Cache;
            var railAtCutIn = rail.Transform.Position[0];
            SceneTimeEvaluator.Evaluate(stage, 1.2f);
            evaluator.InvalidateAll();
            _ = evaluator.Cache;
            if (rail.Transform.Position[0] <= railAtCutIn)
                throw new InvalidOperationException("Rail camera stopped while the scene cut away.");

            var stagePath = Path.Combine(root, "smoke.stage.json");
            SceneSerializer.Save(stage, stagePath);
            var loaded = SceneSerializer.Load(stagePath);
            if (!loaded.IsStage)
                throw new InvalidOperationException("Saved stage lost novolis.stage format.");
            if (loaded.Models is not { Count: 2 })
                throw new InvalidOperationException("Saved stage lost the model list.");
            if (loaded.Program?.Shots is not { Count: 5 })
                throw new InvalidOperationException("Saved stage lost the scene program.");

            Console.WriteLine("SMOKE_OK");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            Console.WriteLine("SMOKE_FAILED");
            return 1;
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* temp cleanup */ }
        }
    }
}
