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
            File.WriteAllText(cadPath, JsonSerializer.Serialize(cad, CadJson.Options));

            var scene = SceneDocument.CreatePrimitiveStage("Smoke");
            var dressing = scene.Nodes.OfType<MeshNode>().First();
            scene = FourDStudioCommands.LinkCad(scene, cadPath);
            if (scene.CadLinks is not { Count: > 0 })
                throw new InvalidOperationException("CAD link missing.");
            if (scene.Find(dressing.Id) is null)
                throw new InvalidOperationException("Native dressing was dropped.");

            var cadMesh = scene.Nodes.OfType<MeshNode>().First(mesh => mesh.Name == "Mass");
            FourDStudioCommands.BindLook(scene, cadMesh.Id, "cad.coating.cabin-white");
            var material = scene.Nodes.OfType<MaterialNode>().First(node => node.Id == cadMesh.MaterialId);
            if (material.RecipeId != "cad.coating.cabin-white")
                throw new InvalidOperationException("Look recipe was not bound.");

            scene.Tracks =
            [
                new SceneTrack
                {
                    NodeId = cadMesh.Id,
                    Channel = "position",
                    Keys =
                    [
                        new SceneKeyframe { Time = 0, Vector = [0, 0, 0] },
                        new SceneKeyframe { Time = 1, Vector = [2, 0, 0] },
                    ],
                },
            ];
            SceneTimeEvaluator.Evaluate(scene, 1);
            if (Math.Abs(cadMesh.Transform.Position[0] - 2) > 0.001f)
                throw new InvalidOperationException("Scene time did not evaluate.");

            var scenePath = Path.Combine(root, "smoke.nov3djson");
            SceneSerializer.Save(scene, scenePath);
            var loaded = SceneSerializer.Load(scenePath);
            if (loaded.CadLinks is not { Count: > 0 })
                throw new InvalidOperationException("Saved scene lost the CAD link.");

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
