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
        {
            if (scene.CadLinks.Any(link => PathsEqual(link.Path, cadPath)))
                return RefreshCad(scene);
            return MergeAdditionalCad(scene, bridged, cadPath);
        }

        foreach (var node in scene.Nodes.Where(node => bridged.Find(node.Id) is null).ToList())
            bridged.Nodes.Add(node);
        bridged.Name = scene.Name;
        return bridged;
    }

    public static SceneDocument RefreshCad(SceneDocument scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var links = scene.CadLinks;
        if (links is not { Count: > 0 })
            throw new InvalidOperationException("No linked CAD document is available to refresh.");

        if (links.Count == 1)
        {
            var path = links[0].Path;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                throw new InvalidOperationException("No linked CAD document is available to refresh.");
            return CadSceneBridge.RefreshLinkedScene(
                scene,
                LoadCad(path),
                new CadSceneBridgeOptions { EnsureStudioLights = true, SourcePath = path });
        }

        var placement = scene.Nodes.ToDictionary(node => node.Id, node => node);
        var lookOverrides = scene.Nodes
            .OfType<MaterialNode>()
            .Where(material => material.Overrides is { Count: > 0 } || material.InstanceId is not null || material.RecipeId is not null)
            .Select(material => material)
            .ToList();
        var native = scene.Nodes
            .Where(node => !CollectLinkedIds(scene).Contains(node.Id))
            .ToList();

        var rebuilt = new SceneDocument { Name = scene.Name };
        rebuilt.Nodes.Add(new GroupNode { Name = "Scene" });
        foreach (var link in links)
        {
            if (string.IsNullOrWhiteSpace(link.Path) || !File.Exists(link.Path))
                continue;
            rebuilt = LinkCad(rebuilt, link.Path);
        }

        foreach (var node in rebuilt.Nodes)
        {
            if (!placement.TryGetValue(node.Id, out var previous))
                continue;
            node.Transform = previous.Transform;
            node.Visible = previous.Visible;
            node.Name = previous.Name;
        }

        foreach (var material in rebuilt.Nodes.OfType<MaterialNode>())
        {
            var previous = lookOverrides.FirstOrDefault(candidate =>
                string.Equals(candidate.Name, material.Name, StringComparison.OrdinalIgnoreCase)
                || candidate.Id == material.Id);
            if (previous is null)
                continue;
            material.Overrides = previous.Overrides;
            material.InstanceId = previous.InstanceId;
            material.RecipeId = previous.RecipeId ?? material.RecipeId;
            material.CoatingRecipeId = previous.CoatingRecipeId ?? material.CoatingRecipeId;
            material.Color = previous.Color;
            material.Roughness = previous.Roughness;
            material.Metallic = previous.Metallic;
        }

        foreach (var node in native)
        {
            if (rebuilt.Find(node.Id) is null)
                rebuilt.Nodes.Add(node);
        }

        rebuilt.Name = scene.Name;
        rebuilt.ActiveCameraId = scene.ActiveCameraId;
        return rebuilt;
    }

    public static void BindLook(SceneDocument scene, Guid meshId, string recipeId)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var mesh = scene.Find(meshId) as MeshNode
            ?? throw new InvalidOperationException("Select a mesh before binding a look.");
        var graph = FindRecipe(recipeId)
            ?? throw new InvalidOperationException($"Look recipe '{recipeId}' was not found.");
        var finish = graph.Layers.Select(layer => layer.Finish).FirstOrDefault(value => value is not null);
        var shared = mesh.MaterialId is Guid currentId
            && scene.Nodes.OfType<MeshNode>().Count(candidate => candidate.MaterialId == currentId) > 1;
        var material = !shared
            ? scene.Nodes.OfType<MaterialNode>().FirstOrDefault(node => node.Id == mesh.MaterialId)
            : null;
        material ??= new MaterialNode { Name = graph.DisplayName, ParentId = mesh.ParentId };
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
        ApplyOverrides(material);
    }

    public static MaterialGraph? FindRecipe(string recipeId)
    {
        var catalog = CadLookCatalog.Find(recipeId);
        if (catalog is not null)
            return catalog;

        foreach (var path in EnumerateUserRecipePaths())
        {
            try
            {
                var graph = MaterialGraphSerializer.Deserialize(File.ReadAllText(path));
                if (string.Equals(graph.MaterialId, recipeId, StringComparison.OrdinalIgnoreCase))
                    return graph;
            }
            catch (Exception)
            {
                // Skip unreadable recipe files while scanning look roots.
            }
        }

        return null;
    }

    public static string? FindRecipePath(string recipeId)
    {
        foreach (var path in EnumerateUserRecipePaths())
        {
            try
            {
                var graph = MaterialGraphSerializer.Deserialize(File.ReadAllText(path));
                if (string.Equals(graph.MaterialId, recipeId, StringComparison.OrdinalIgnoreCase))
                    return path;
            }
            catch (Exception)
            {
            }
        }

        return null;
    }

    public static IReadOnlyList<MaterialGraph> UserRecipes()
    {
        var graphs = new List<MaterialGraph>();
        foreach (var path in EnumerateUserRecipePaths())
        {
            try
            {
                graphs.Add(MaterialGraphSerializer.Deserialize(File.ReadAllText(path)));
            }
            catch (Exception)
            {
            }
        }

        return graphs;
    }

    public static void SetOverride(SceneDocument scene, Guid materialId, string key, float value)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var material = scene.Find(materialId) as MaterialNode
            ?? throw new InvalidOperationException("Select a material before overriding a look parameter.");
        material.Overrides ??= new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        material.Overrides[key] = value;
        ApplyOverrides(material);
    }

    public static CadDocument LoadCad(string path) => CadDocumentFile.Open(path);

    private static SceneDocument MergeAdditionalCad(SceneDocument scene, SceneDocument bridged, string cadPath)
    {
        var sceneRoot = scene.Roots().OfType<GroupNode>().FirstOrDefault()
            ?? throw new InvalidOperationException("Scene root is missing.");
        var bridgedRoot = bridged.Roots().OfType<GroupNode>().First();
        var ship = new GroupNode
        {
            Name = Path.GetFileNameWithoutExtension(cadPath),
            ParentId = sceneRoot.Id,
        };
        scene.Nodes.Add(ship);

        foreach (var node in bridged.Nodes)
        {
            if (node.Id == bridgedRoot.Id)
                continue;
            if (node is LightNode && scene.Nodes.OfType<LightNode>().Any())
                continue;
            if (node.ParentId == bridgedRoot.Id)
                node.ParentId = ship.Id;
            if (scene.Find(node.Id) is null)
                scene.Nodes.Add(node);
        }

        scene.CadLinks ??= [];
        var link = bridged.CadLinks![0];
        if (!link.EntityIds.Contains(ship.Id))
            link.EntityIds.Add(ship.Id);
        scene.CadLinks.Add(link);
        scene.ModifiedAt = DateTimeOffset.UtcNow;
        return scene;
    }

    private static IEnumerable<string> EnumerateUserRecipePaths()
    {
        var roots = new List<string>();
        var env = Environment.GetEnvironmentVariable("NOVOLIS_LOOK_ROOT");
        if (!string.IsNullOrWhiteSpace(env))
            roots.Add(env);
        roots.Add(Path.Combine(AppContext.BaseDirectory, "materials"));

        foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(root))
                continue;
            foreach (var path in Directory.EnumerateFiles(root, "*.novmaterial.json", SearchOption.AllDirectories))
                yield return path;
        }
    }

    private static HashSet<Guid> CollectLinkedIds(SceneDocument document)
    {
        var ids = new HashSet<Guid>();
        if (document.CadLinks is null)
            return ids;
        foreach (var link in document.CadLinks)
        {
            foreach (var id in link.EntityIds)
                ids.Add(id);
        }

        return ids;
    }

    private static bool PathsEqual(string? left, string? right) =>
        string.Equals(
            Path.GetFullPath(left ?? string.Empty),
            Path.GetFullPath(right ?? string.Empty),
            StringComparison.OrdinalIgnoreCase);

    private static void ApplyOverrides(MaterialNode material)
    {
        if (material.Overrides is null)
            return;
        if (material.Overrides.TryGetValue("roughness", out var roughness))
            material.Roughness = roughness;
        if (material.Overrides.TryGetValue("metallic", out var metallic))
            material.Metallic = metallic;
        if (material.Overrides.TryGetValue("coat", out var coat))
            material.Coat = coat;
        if (material.Overrides.TryGetValue("sheen", out var sheen))
            material.Sheen = sheen;
        if (material.Overrides.TryGetValue("transmission", out var transmission))
            material.Transmission = transmission;
        if (material.Overrides.TryGetValue("alpha", out var alpha))
            material.Alpha = alpha;
        if (material.Overrides.TryGetValue("reliefMm", out var relief))
            material.ReliefMm = relief;
        if (material.Overrides.TryGetValue("baseColorR", out var r) && material.Color.Length >= 1)
            material.Color[0] = r;
        if (material.Overrides.TryGetValue("baseColorG", out var g) && material.Color.Length >= 2)
            material.Color[1] = g;
        if (material.Overrides.TryGetValue("baseColorB", out var b) && material.Color.Length >= 3)
            material.Color[2] = b;
    }
}
