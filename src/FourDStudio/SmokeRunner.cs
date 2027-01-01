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

            var cadMesh = stage.Nodes.OfType<MeshNode>().First(mesh => mesh.Name == "Mass");
            FourDStudioCommands.BindLook(stage, cadMesh.Id, "cad.coating.cabin-white");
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

            var stagePath = Path.Combine(root, "smoke.stagejson");
            SceneSerializer.Save(stage, stagePath);
            var loaded = SceneSerializer.Load(stagePath);
            if (!loaded.IsStage)
                throw new InvalidOperationException("Saved stage lost novolis.stage format.");
            if (loaded.Models is not { Count: 2 })
                throw new InvalidOperationException("Saved stage lost the model list.");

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
