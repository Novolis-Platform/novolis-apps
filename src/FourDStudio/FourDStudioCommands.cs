using System.Text.Json;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge;
using Novolis.Modeling;
using Novolis.Visual.Materials;

namespace FourDStudio;

internal static class FourDStudioCommands
{
    public static SceneDocument LinkCad(SceneDocument scene, string cadPath)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentException.ThrowIfNullOrWhiteSpace(cadPath);
        var cad = LoadCad(cadPath);
        var bridged = CadSceneBridge.ToSceneDocument(
            cad,
            new CadSceneBridgeOptions { EnsureStudioLights = true, SourcePath = cadPath });
        if (scene.CadLinks is { Count: > 0 })
            return CadSceneBridge.RefreshLinkedScene(scene, cad, new CadSceneBridgeOptions { EnsureStudioLights = true, SourcePath = cadPath });

        foreach (var node in scene.Nodes.Where(node => bridged.Find(node.Id) is null).ToList())
            bridged.Nodes.Add(node);
        bridged.Name = scene.Name;
        return bridged;
    }

    public static SceneDocument RefreshCad(SceneDocument scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var path = scene.CadLinks?.FirstOrDefault()?.Path;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new InvalidOperationException("No linked CAD document is available to refresh.");
        return CadSceneBridge.RefreshLinkedScene(
            scene,
            LoadCad(path),
            new CadSceneBridgeOptions { EnsureStudioLights = true, SourcePath = path });
    }

    public static void BindLook(SceneDocument scene, Guid meshId, string recipeId)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var mesh = scene.Find(meshId) as MeshNode
            ?? throw new InvalidOperationException("Select a mesh before binding a look.");
        var graph = CadLookCatalog.Find(recipeId)
            ?? throw new InvalidOperationException($"Look recipe '{recipeId}' was not found.");
        var finish = graph.Layers.Select(layer => layer.Finish).FirstOrDefault(value => value is not null);
        var material = scene.Nodes.OfType<MaterialNode>().FirstOrDefault(node => node.Id == mesh.MaterialId)
            ?? new MaterialNode { Name = graph.DisplayName, ParentId = mesh.ParentId };
        if (scene.Find(material.Id) is null)
            scene.Nodes.Add(material);
        material.RecipeId = graph.MaterialId;
        material.Name = graph.DisplayName;
        if (finish is not null)
        {
            material.Color = [(float)finish.BaseColor.Red, (float)finish.BaseColor.Green, (float)finish.BaseColor.Blue];
            material.Roughness = (float)finish.Roughness;
            material.Metallic = (float)finish.Metallic;
            material.Coat = (float)finish.Clearcoat;
            material.Sheen = (float)finish.Sheen;
            material.Transmission = (float)finish.Transmission;
            material.Ior = (float)finish.Ior;
            material.Alpha = (float)finish.Alpha;
            material.GrainMm = (float)finish.GrainMm;
            material.ReliefMm = (float)finish.ReliefMm;
            material.Anisotropy = (float)finish.Anisotropy;
        }

        mesh.MaterialId = material.Id;
    }

    public static CadDocument LoadCad(string path)
    {
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<CadDocument>(json, CadJson.Options)
            ?? throw new InvalidOperationException($"Failed to read CAD document '{path}'.");
    }
}
