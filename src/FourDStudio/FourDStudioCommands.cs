using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge;
using Novolis.Modeling;
using Novolis.Visual.Materials;

namespace FourDStudio;

internal static class FourDStudioCommands
{
    public static CadSceneBridgeOptions StageBridgeOptions(string cadPath) => new()
    {
        EnsureStudioLights = false,
        IncludeCameras = false,
        IncludeEnvironmentSun = false,
        IncludeCadLights = true,
        IncludeFixtureLights = true,
        SourcePath = cadPath,
    };

    public static SceneDocument LinkCad(SceneDocument scene, string cadPath)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentException.ThrowIfNullOrWhiteSpace(cadPath);
        SceneDocument.EnsureStage(scene);
        if (scene.Models!.Any(model => PathsEqual(model.Path, cadPath)))
            return RefreshCad(scene);

        var model = new StageModel
        {
            Name = Path.GetFileNameWithoutExtension(cadPath),
            Path = Path.GetFullPath(cadPath),
        };
        scene.Models ??= [];
        scene.Models.Add(model);
        MergeModel(scene, model);
        SyncCadLinks(scene);
        StageFolders.Apply(scene);
        scene.ModifiedAt = DateTimeOffset.UtcNow;
        return scene;
    }

    public static SceneDocument RefreshCad(SceneDocument scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        SceneDocument.EnsureStage(scene);
        if (scene.Models is not { Count: > 0 })
            throw new InvalidOperationException("No linked CAD model is available to refresh.");

        foreach (var model in scene.Models.ToList())
        {
            if (string.IsNullOrWhiteSpace(model.Path) || !File.Exists(model.Path))
                continue;
            ApplyPreparedModel(scene, PrepareModel(scene, model));
        }

        FinishModelMutation(scene);
        return scene;
    }

    public static void FinishModelMutation(SceneDocument scene)
    {
        RestoreLooks(scene);
        SyncCadLinks(scene);
        StageFolders.Apply(scene);
        scene.ModifiedAt = DateTimeOffset.UtcNow;
    }

    public static void HydrateLinkedModels(SceneDocument scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (scene.Models is not { Count: > 0 })
            return;
        if (scene.Models.All(model => string.IsNullOrWhiteSpace(model.Path) || !File.Exists(model.Path)))
            return;
        foreach (var model in scene.Models.ToList())
        {
            if (string.IsNullOrWhiteSpace(model.Path) || !File.Exists(model.Path))
                continue;
            try
            {
                ApplyPreparedModel(scene, PrepareModel(scene, model));
            }
            catch (InvalidDataException) when (model.EntityIds.Any(id => id != model.GroupId && scene.Find(id) is MeshNode))
            {
                // Keep the meshes already stored on the stage when a linked CAD
                // definition has moved and needs a fresh approval pin.
            }
        }

        FinishModelMutation(scene);
    }

    public static void SaveStage(SceneDocument scene, string path)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        SceneDocument.EnsureStage(scene);
        var detached = DetachModelMeshes(scene);
        try
        {
            SceneSerializer.Save(scene, path);
        }
        finally
        {
            RestoreModelMeshes(scene, detached);
        }
    }

    public static string SnapshotStage(SceneDocument scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        SceneDocument.EnsureStage(scene);
        var detached = DetachModelMeshes(scene);
        try
        {
            return SceneSerializer.Serialize(scene);
        }
        finally
        {
            RestoreModelMeshes(scene, detached);
        }
    }

    public static SceneDocument RestoreStage(string json, SceneDocument live)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        ArgumentNullException.ThrowIfNull(live);
        var restored = SceneSerializer.Deserialize(json);
        SceneDocument.EnsureStage(restored);
        ReattachLiveMeshes(restored, live);
        HydrateMissingModels(restored);
        FinishModelMutation(restored);
        return restored;
    }

    static void ReattachLiveMeshes(SceneDocument restored, SceneDocument live)
    {
        if (restored.Models is not { Count: > 0 } || live.Models is not { Count: > 0 })
            return;
        foreach (var model in restored.Models)
        {
            var source = live.Models.FirstOrDefault(item => item.GroupId == model.GroupId);
            if (source is null)
                continue;
            foreach (var id in source.EntityIds)
                ReattachLiveNode(restored, live, model.GroupId, id);

            model.EntityIds = [.. source.EntityIds];
        }

        restored.InvalidateLookups();
    }

    static void ReattachLiveNode(SceneDocument restored, SceneDocument live, Guid groupId, Guid id)
    {
        if (id == groupId || restored.Find(id) is not null)
            return;
        if (live.Find(id) is { } node)
            restored.Nodes.Add(node);
    }

    static void HydrateMissingModels(SceneDocument scene)
    {
        if (scene.Models is not { Count: > 0 })
            return;
        foreach (var model in scene.Models.ToList())
        {
            if (model.EntityIds.Any(id => id != model.GroupId && scene.Find(id) is MeshNode))
                continue;
            if (string.IsNullOrWhiteSpace(model.Path) || !File.Exists(model.Path))
                continue;
            ApplyPreparedModel(scene, PrepareModel(scene, model));
        }
    }

    internal sealed record PreparedModel(
        StageModel Model,
        SceneDocument Bridged,
        int Stamp,
        string Name,
        SceneTransform? Transform,
        bool Visible);

    internal static PreparedModel PrepareModel(StageModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var cad = CloneCad(model.Path);
        CadDoors.EnsureLeaves(cad);
        if (model.States is { Count: > 0 })
            CadStates.SetMany(cad, model.States);
        return new PreparedModel(
            model,
            CadSceneBridge.ToSceneDocument(cad, StageBridgeOptions(model.Path)),
            CadDocumentStamp.Compute(cad),
            string.IsNullOrWhiteSpace(model.Name) ? cad.Name : model.Name,
            Transform: null,
            Visible: true);
    }

    internal static PreparedModel PrepareModel(SceneDocument scene, StageModel model)
    {
        var prepared = PrepareModel(model);
        var placement = scene.Find(model.GroupId);
        return prepared with
        {
            Transform = placement?.Transform,
            Visible = placement?.Visible ?? true,
        };
    }

    internal static void ApplyPreparedModel(SceneDocument scene, PreparedModel prepared)
    {
        var model = prepared.Model;
        RemoveModelNodes(scene, model);
        MergePrepared(scene, prepared);
        if (scene.Find(model.GroupId) is { } group)
        {
            if (prepared.Transform is not null)
                group.Transform = prepared.Transform;
            group.Visible = prepared.Visible;
        }
    }

    static List<(StageModel Model, List<SceneNode> Nodes, List<Guid> EntityIds)> DetachModelMeshes(SceneDocument scene)
    {
        var detached = new List<(StageModel, List<SceneNode>, List<Guid>)>();
        if (scene.Models is not { Count: > 0 })
            return detached;
        foreach (var model in scene.Models)
        {
            var nodes = new List<SceneNode>();
            foreach (var id in model.EntityIds.Where(id => id != model.GroupId).ToList())
            {
                if (scene.Find(id) is not { } node)
                    continue;
                nodes.Add(node);
                scene.Nodes.Remove(node);
            }

            detached.Add((model, nodes, [.. model.EntityIds]));
            model.EntityIds = model.GroupId == Guid.Empty ? [] : [model.GroupId];
        }

        scene.InvalidateLookups();
        return detached;
    }

    static void RestoreModelMeshes(SceneDocument scene, List<(StageModel Model, List<SceneNode> Nodes, List<Guid> EntityIds)> detached)
    {
        foreach (var (model, nodes, entityIds) in detached)
        {
            foreach (var node in nodes)
            {
                if (scene.Find(node.Id) is null)
                    scene.Nodes.Add(node);
            }

            model.EntityIds = entityIds;
        }

        scene.InvalidateLookups();
    }

    public static StageShot AddShot(SceneDocument scene, float time, IReadOnlyList<Guid> cameraIds)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(cameraIds);
        SceneDocument.EnsureStage(scene);
        var cameras = cameraIds
            .Where(id => scene.Find(id) is CameraNode)
            .Distinct()
            .Take(4)
            .ToList();
        if (cameras.Count == 0)
            throw new InvalidOperationException("Pick at least one stage camera.");

        scene.Program ??= new StageProgram();
        scene.Program.Shots.RemoveAll(shot => Math.Abs(shot.Time - time) < 0.001f);
        var shot = new StageShot
        {
            Time = time,
            CameraIds = cameras,
            Layout = StageProgramResolver.LayoutFor(cameras.Count),
        };
        scene.Program.Shots.Add(shot);
        scene.Program.Shots.Sort((a, b) => a.Time.CompareTo(b.Time));
        if (scene.Duration < time)
            SetDuration(scene, time);
        scene.ModifiedAt = DateTimeOffset.UtcNow;
        return shot;
    }

    public static void SetDuration(SceneDocument scene, float duration)
    {
        ArgumentNullException.ThrowIfNull(scene);
        SceneDocument.EnsureStage(scene);
        scene.Duration = Math.Max(0.01f, duration);
        StretchRailFollow(scene);
        scene.ModifiedAt = DateTimeOffset.UtcNow;
    }

    public static void StretchRailFollow(SceneDocument scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (scene.Tracks is not { Count: > 0 })
            return;

        var duration = Math.Max(scene.Duration, 0.01f);
        foreach (var node in scene.Nodes.Where(candidate => candidate.FollowSplineId is not null))
        {
            var track = scene.Tracks.FirstOrDefault(candidate =>
                candidate.NodeId == node.Id
                && string.Equals(candidate.Channel, "follow", StringComparison.OrdinalIgnoreCase));
            if (track is null)
                continue;

            var keys = track.Keys.OrderBy(key => key.Time).ToList();
            if (keys.Count == 0)
            {
                track.Keys =
                [
                    new SceneKeyframe { Time = 0, Scalar = 0 },
                    new SceneKeyframe { Time = duration, Scalar = 1 },
                ];
                continue;
            }

            if (keys[0].Time > 0.0001f)
                keys[0].Time = 0;
            keys[0].Scalar ??= 0;

            var last = keys[^1];
            if (last.Scalar is not float end || end >= 0.999f)
            {
                last.Time = duration;
                last.Scalar = 1;
            }
            else if (last.Time < duration - 0.0001f)
            {
                keys.Add(new SceneKeyframe { Time = duration, Scalar = 1 });
            }

            track.Keys = keys.Where(key => key.Time <= duration + 0.0001f).OrderBy(key => key.Time).ToList();
        }
    }

    public static void PutCameraOnRail(SceneDocument scene, Guid cameraId, Guid? splineId = null) =>
        PutNodeOnRail(scene, cameraId, splineId, railId: null, align: false);

    public static void PutNodeOnRail(
        SceneDocument scene,
        Guid nodeId,
        Guid? splineId = null,
        Guid? railId = null,
        bool? align = null,
        Guid? lookAtId = null)
    {
        ArgumentNullException.ThrowIfNull(scene);
        SceneDocument.EnsureStage(scene);
        var node = scene.Find(nodeId)
            ?? throw new InvalidOperationException("Select a camera or model to put on a rail.");
        if (node is not CameraNode && scene.FindModel(nodeId) is null && scene.FindModelForNode(nodeId) is null
            && node is not GroupNode)
            throw new InvalidOperationException("Select a camera or model to put on a rail.");

        var spline = splineId is { } id ? scene.Find(id) as SplineNode : null;
        spline ??= scene.SelectionId is { } selected ? scene.Find(selected) as SplineNode : null;
        spline ??= scene.Nodes.OfType<SplineNode>().FirstOrDefault()
            ?? throw new InvalidOperationException("Add a path before putting a node on a rail.");

        node.FollowSplineId = spline.Id;
        node.FollowAlign = align ?? node is not CameraNode;
        if (railId is { } rail && scene.Find(rail) is SplineNode)
            node.FollowRailSplineId = rail;
        if (node is CameraNode camera && lookAtId is { } lookAt && scene.Find(lookAt) is not null)
            camera.FollowLookAtId = lookAt;
        scene.Tracks ??= [];
        var duration = Math.Max(scene.Duration, 6f);
        scene.Duration = duration;
        var track = scene.Tracks.FirstOrDefault(candidate =>
            candidate.NodeId == node.Id
            && string.Equals(candidate.Channel, "follow", StringComparison.OrdinalIgnoreCase));
        if (track is null)
        {
            scene.Tracks.Add(new SceneTrack
            {
                NodeId = node.Id,
                Channel = "follow",
                Keys =
                [
                    new SceneKeyframe { Time = 0, Scalar = 0 },
                    new SceneKeyframe { Time = duration, Scalar = 1 },
                ],
            });
        }

        StretchRailFollow(scene);
        scene.ModifiedAt = DateTimeOffset.UtcNow;
    }

    public static bool ApplyAnimation(SceneDocument scene, float time, bool refreshModels = true)
    {
        ArgumentNullException.ThrowIfNull(scene);
        SceneTimeEvaluator.Evaluate(scene, time);
        if (scene.Models is not { Count: > 0 } || scene.Tracks is not { Count: > 0 })
            return false;

        var dirty = false;
        foreach (var track in scene.Tracks.Where(candidate =>
                     string.Equals(candidate.Channel, "state", StringComparison.OrdinalIgnoreCase)))
        {
            var model = scene.FindModel(track.NodeId) ?? scene.FindModelForNode(track.NodeId);
            if (model is null || string.IsNullOrWhiteSpace(track.StateId))
                continue;
            if (SceneTimeEvaluator.SampleScalar(track, time) is not float value)
                continue;
            model.States ??= new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            if (model.States.TryGetValue(track.StateId, out var previous)
                && Math.Abs(QuantizeState(track.StateId, previous) - QuantizeState(track.StateId, value)) < 0.0001f)
            {
                model.States[track.StateId] = value;
                continue;
            }

            model.States[track.StateId] = value;
            dirty = true;
        }

        if (dirty && refreshModels)
            RefreshCad(scene);
        return dirty;
    }

    public static float SetModelState(SceneDocument scene, Guid modelOrNodeId, string stateId, float value)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentException.ThrowIfNullOrWhiteSpace(stateId);
        var model = scene.FindModel(modelOrNodeId) ?? scene.FindModelForNode(modelOrNodeId)
            ?? throw new InvalidOperationException("Select a linked model before setting state.");
        if (string.IsNullOrWhiteSpace(model.Path) || !File.Exists(model.Path))
            throw new InvalidOperationException("The model CAD file is missing.");

        var cad = CloneCad(model.Path);
        CadDoors.EnsureLeaves(cad);
        var written = CadStates.Set(cad, stateId, value);
        model.States ??= new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        model.States[stateId] = written;
        RefreshCad(scene);
        return written;
    }

    static readonly Dictionary<string, IReadOnlyList<CadStateChannel>> DiscoverCache = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<CadStateChannel> DiscoverModelStates(StageModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (string.IsNullOrWhiteSpace(model.Path) || !File.Exists(model.Path))
            return [];
        var stamp = File.GetLastWriteTimeUtc(model.Path).Ticks;
        var key = Path.GetFullPath(model.Path) + "|" + stamp;
        if (DiscoverCache.TryGetValue(key, out var cached))
            return cached;
        var cad = CloneCad(model.Path);
        CadDoors.EnsureLeaves(cad);
        var channels = CadStates.Discover(cad)
            .Where(channel => channel.Kind is CadStateKind.Open or CadStateKind.Slide or CadStateKind.Travel
                or CadStateKind.Intensity or CadStateKind.Dim or CadStateKind.Position)
            .ToList();
        DiscoverCache[key] = channels;
        return channels;
    }

    public static void ApplyEnvironment(SceneDocument scene, Novolis.Avalonia.Modeling.Services.SceneRenderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(settings);
        var environment = scene.Environment ?? new StageEnvironment();
        scene.Environment = environment;
        settings.Skybox = string.IsNullOrWhiteSpace(environment.Skybox) ? StageSkybox.Space : environment.Skybox;
        if (environment.SkyColor is { Length: >= 3 })
        {
            settings.ClearColor = new System.Numerics.Vector3(environment.SkyColor[0], environment.SkyColor[1], environment.SkyColor[2]);
        }

        if (environment.AmbientColor is { Length: >= 3 })
        {
            settings.AmbientColor = new System.Numerics.Vector3(
                environment.AmbientColor[0],
                environment.AmbientColor[1],
                environment.AmbientColor[2]);
        }

        settings.AmbientStrength = environment.AmbientIntensity;
        var sun = scene.Nodes.OfType<LightNode>().FirstOrDefault(light =>
            light.LightKind == LightKind.Infinite && string.Equals(light.Name, "Sun", StringComparison.OrdinalIgnoreCase)
            && !StageFolders.IsUnderModel(scene, light));
        if (sun is null)
            return;
        sun.Intensity = environment.SunIntensity;
        if (environment.SunDirection is { Length: >= 3 })
        {
            sun.Transform.Position =
            [
                environment.SunDirection[0] * 40f,
                environment.SunDirection[1] * 40f,
                environment.SunDirection[2] * 40f,
            ];
        }
    }

    public static int AttachEngineBurns(SceneDocument scene, SceneEvaluator evaluator, Guid? modelId = null)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(evaluator);
        SceneDocument.EnsureStage(scene);
        evaluator.Bind(scene);
        evaluator.InvalidateAll();
        _ = evaluator.Cache;
        var worlds = evaluator.Worlds;
        var added = 0;
        foreach (var model in scene.Models ?? [])
        {
            if (modelId is { } only && model.Id != only && model.GroupId != only)
                continue;
            added += AttachModelBurns(scene, evaluator, worlds, model);
        }

        StageFolders.Apply(scene);
        scene.ModifiedAt = DateTimeOffset.UtcNow;
        return added;
    }

    static int AttachModelBurns(
        SceneDocument scene,
        SceneEvaluator evaluator,
        IReadOnlyDictionary<Guid, Matrix4x4> worlds,
        StageModel model)
    {
        if (scene.Find(model.GroupId) is not { } group)
            return 0;
        if (!worlds.TryGetValue(group.Id, out var modelWorld) || !Matrix4x4.Invert(modelWorld, out var inverse))
            return 0;

        var modelMeshes = scene.Nodes.OfType<MeshNode>()
            .Where(mesh => scene.FindModelForNode(mesh.Id)?.GroupId == model.GroupId)
            .ToList();
        var nozzles = modelMeshes
            .Where(mesh => mesh.Name.Contains("nozzle", StringComparison.OrdinalIgnoreCase)
                && mesh.Name.Contains("exit", StringComparison.OrdinalIgnoreCase)
                && !IsNozzleDetail(mesh.Name))
            .ToList();
        if (nozzles.Count == 0)
            nozzles = modelMeshes
                .Where(mesh => mesh.Name.Contains("exhaust-liner", StringComparison.OrdinalIgnoreCase))
                .ToList();
        if (nozzles.Count == 0)
            nozzles = modelMeshes.Where(mesh => IsNozzleName(mesh.Name)).ToList();
        if (nozzles.Count == 0)
            nozzles = modelMeshes.Where(mesh => IsEngineName(mesh.Name)).ToList();
        if (nozzles.Count == 0)
            nozzles = modelMeshes.Where(mesh => IsAftRcsPod(mesh.Name)).ToList();

        var added = 0;
        foreach (var mesh in nozzles)
        {
            var name = $"{model.Name} {mesh.Name} Burn";
            if (scene.Nodes.OfType<EmitterNode>().Any(emitter => emitter.ParentId == group.Id && emitter.Name == name))
                continue;
            if (!TryAftPoint(evaluator, mesh, inverse, out var local))
                continue;
            scene.Nodes.Add(new EmitterNode
            {
                Name = name,
                ParentId = group.Id,
                EmitterKind = EmitterKind.EngineBurn,
                Intensity = 1f,
                Scale = IsAftRcsPod(mesh.Name) ? 0.22f : 1f,
                Seed = name.GetHashCode(StringComparison.Ordinal),
                Direction = [0f, 0f, -1f],
                Transform = new SceneTransform { Position = [local.X, local.Y, local.Z] },
            });
            added++;
        }

        return added;
    }

    static bool TryAftPoint(SceneEvaluator evaluator, MeshNode mesh, Matrix4x4 inverseModel, out Vector3 local)
    {
        local = default;
        var evaluated = evaluator.Cache.EvaluatedMeshes.FirstOrDefault(item => item.SourceId == mesh.Id);
        if (evaluated is null || evaluated.Vertices.Length == 0)
            return false;

        var minZ = float.PositiveInfinity;
        var sum = Vector3.Zero;
        var count = 0;
        foreach (var vertex in evaluated.Vertices)
        {
            var world = Vector3.Transform(vertex, evaluated.World);
            var point = Vector3.Transform(world, inverseModel);
            if (point.Z < minZ - 0.02f)
            {
                minZ = point.Z;
                sum = point;
                count = 1;
            }
            else if (point.Z <= minZ + 0.02f)
            {
                minZ = System.Math.Min(minZ, point.Z);
                sum += point;
                count++;
            }
        }

        if (count == 0)
            return false;
        local = sum / count;
        local.Z -= 0.08f;
        return true;
    }

    static bool IsNozzleName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || IsNozzleDetail(name))
            return false;
        if (name.Contains("exhaust-liner", StringComparison.OrdinalIgnoreCase)
            || name.Contains("exhaust", StringComparison.OrdinalIgnoreCase))
            return true;
        if (!name.Contains("nozzle", StringComparison.OrdinalIgnoreCase)
            && !name.Contains("thruster", StringComparison.OrdinalIgnoreCase)
            && !name.Contains("rcs", StringComparison.OrdinalIgnoreCase))
            return false;
        return name.Contains("exit", StringComparison.OrdinalIgnoreCase)
            || name.Contains("rim", StringComparison.OrdinalIgnoreCase)
            || name.Contains("lip", StringComparison.OrdinalIgnoreCase)
            || name.Contains("bell", StringComparison.OrdinalIgnoreCase);
    }

    static bool IsNozzleDetail(string name) =>
        name.Contains("tap", StringComparison.OrdinalIgnoreCase)
        || name.Contains("galley", StringComparison.OrdinalIgnoreCase)
        || name.Contains("fastener", StringComparison.OrdinalIgnoreCase)
        || name.Contains("tile", StringComparison.OrdinalIgnoreCase)
        || name.Contains("shield", StringComparison.OrdinalIgnoreCase)
        || name.Contains("seat", StringComparison.OrdinalIgnoreCase)
        || name.Contains("vane", StringComparison.OrdinalIgnoreCase)
        || name.Contains("well", StringComparison.OrdinalIgnoreCase)
        || name.Contains("injector", StringComparison.OrdinalIgnoreCase)
        || name.Contains("chamber", StringComparison.OrdinalIgnoreCase)
        || name.Contains("throat", StringComparison.OrdinalIgnoreCase)
        || name.Contains("rcs", StringComparison.OrdinalIgnoreCase)
        || name.Contains("pad", StringComparison.OrdinalIgnoreCase)
        || name.Contains("arm", StringComparison.OrdinalIgnoreCase)
        || name.Contains("pod", StringComparison.OrdinalIgnoreCase)
        || name.Contains("band", StringComparison.OrdinalIgnoreCase)
        || name.Contains("cap", StringComparison.OrdinalIgnoreCase)
        || name.Contains("fin", StringComparison.OrdinalIgnoreCase);

    static bool IsEngineName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;
        return name.Contains("main-engine", StringComparison.OrdinalIgnoreCase)
            || name.Contains("engine-bell", StringComparison.OrdinalIgnoreCase)
            || name.Contains("expansion bell", StringComparison.OrdinalIgnoreCase);
    }

    static bool IsAftRcsPod(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;
        return name.Contains("rcs", StringComparison.OrdinalIgnoreCase)
            && name.Contains("pod", StringComparison.OrdinalIgnoreCase)
            && name.Contains("aft", StringComparison.OrdinalIgnoreCase)
            && !name.Contains("pad", StringComparison.OrdinalIgnoreCase)
            && !name.Contains("arm", StringComparison.OrdinalIgnoreCase);
    }

    public static void UnlinkModel(SceneDocument scene, StageModel model)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(model);
        RemoveModelNodes(scene, model);
        if (scene.Find(model.GroupId) is { } group)
            scene.Nodes.Remove(group);
        scene.Models?.Remove(model);
        SyncCadLinks(scene);
        StageFolders.Apply(scene);
        scene.ModifiedAt = DateTimeOffset.UtcNow;
    }

    public static void BindLook(SceneDocument scene, Guid meshId, string recipeId)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (scene.FindModel(meshId) is { } model)
        {
            foreach (var meshNode in scene.Nodes.OfType<MeshNode>().Where(node => StageFolders.IsUnderModel(scene, node) && scene.FindModelForNode(node.Id)?.GroupId == model.GroupId))
                BindLook(scene, meshNode.Id, recipeId);
            return;
        }

        var mesh = scene.Find(meshId) as MeshNode
            ?? throw new InvalidOperationException("Select a model before binding a look.");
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

    private static readonly Dictionary<string, (DateTime WriteUtc, CadDocument Document)> CadCache = new(StringComparer.OrdinalIgnoreCase);

    public static CadDocument LoadCad(string path)
    {
        var full = Path.GetFullPath(path);
        var write = File.GetLastWriteTimeUtc(full);
        if (CadCache.TryGetValue(full, out var cached) && cached.WriteUtc == write)
            return cached.Document;
        var document = CadDocumentFile.Open(full);
        CadCache[full] = (write, document);
        return document;
    }

    internal static float QuantizeState(string stateId, float value)
    {
        if (stateId.EndsWith("/position", StringComparison.OrdinalIgnoreCase))
            return MathF.Round(value / 10f) * 10f;
        if (stateId.EndsWith("/intensity", StringComparison.OrdinalIgnoreCase)
            || stateId.EndsWith("/dim", StringComparison.OrdinalIgnoreCase))
            return MathF.Round(value / 20f) * 20f;
        return value;
    }

    internal static CadDocument CloneCad(string path)
    {
        // Open keeps assembly pose tables. A JSON clone drops them, so iris
        // and other occurrence motion cannot be written onto the copy.
        var cad = CadDocumentFile.Open(path);
        CadMaterialLibrary.BindFromFile(cad, path);
        return cad;
    }

    private static void MergeModel(SceneDocument scene, StageModel model) =>
        MergePrepared(scene, PrepareModel(model));

    private static void MergePrepared(SceneDocument scene, PreparedModel prepared)
    {
        var model = prepared.Model;
        var bridged = prepared.Bridged;
        var modelsFolder = StageFolders.EnsureFolder(
            scene,
            scene.Roots().OfType<GroupNode>().First().Id,
            StageFolders.Models);
        var group = scene.Find(model.GroupId) as GroupNode;
        if (group is null)
        {
            group = new GroupNode
            {
                Id = model.GroupId == Guid.Empty ? Guid.NewGuid() : model.GroupId,
                Name = model.Name,
                ParentId = modelsFolder.Id,
            };
            model.GroupId = group.Id;
            scene.Nodes.Add(group);
        }

        var bridgedRoot = bridged.Roots().OfType<GroupNode>().First();
        RemapCollidingIds(scene, bridged, bridgedRoot.Id);
        var linkedIds = new List<Guid> { group.Id };
        foreach (var node in bridged.Nodes)
        {
            if (node.Id == bridgedRoot.Id || node is CameraNode)
                continue;
            if (node.ParentId == bridgedRoot.Id)
                node.ParentId = group.Id;
            if (scene.Find(node.Id) is null)
                scene.Nodes.Add(node);
            linkedIds.Add(node.Id);
        }

        model.Stamp = prepared.Stamp;
        model.EntityIds = linkedIds;
        if (string.IsNullOrWhiteSpace(model.Name))
            model.Name = prepared.Name;
        group.Name = model.Name;
    }

    private static void RemoveModelNodes(SceneDocument scene, StageModel model)
    {
        var keep = model.GroupId;
        foreach (var id in model.EntityIds.Where(id => id != keep).ToList())
        {
            var node = scene.Find(id);
            if (node is null)
                continue;
            if (!IsUnderGroup(scene, node, keep))
                continue;
            scene.Nodes.Remove(node);
        }
    }

    static bool IsUnderGroup(SceneDocument scene, SceneNode node, Guid groupId)
    {
        var current = node;
        for (var guard = 0; current is not null && guard < 64; guard++)
        {
            if (current.Id == groupId)
                return true;
            current = current.ParentId is { } parentId ? scene.Find(parentId) : null;
        }

        return false;
    }

    static void RemapCollidingIds(SceneDocument scene, SceneDocument bridged, Guid bridgedRootId)
    {
        var occupied = scene.Nodes.Select(node => node.Id).ToHashSet();
        var remap = new Dictionary<Guid, Guid>();
        foreach (var node in bridged.Nodes)
        {
            if (node.Id == bridgedRootId)
                continue;
            if (occupied.Add(node.Id))
                continue;
            var next = Guid.NewGuid();
            remap[node.Id] = next;
            occupied.Add(next);
        }

        if (remap.Count == 0)
            return;

        foreach (var node in bridged.Nodes)
            ApplyIdRemap(node, remap);
    }

    static void ApplyIdRemap(SceneNode node, Dictionary<Guid, Guid> remap)
    {
        if (remap.TryGetValue(node.Id, out var id))
            node.Id = id;
        node.ParentId = RemapId(node.ParentId, remap);
        node.FollowSplineId = RemapId(node.FollowSplineId, remap);
        node.FollowRailSplineId = RemapId(node.FollowRailSplineId, remap);
        if (node is CameraNode camera)
            camera.FollowLookAtId = RemapId(camera.FollowLookAtId, remap);
        switch (node)
        {
            case MeshNode mesh:
                mesh.MaterialId = RemapId(mesh.MaterialId, remap);
                if (mesh.MaterialSlots is { Count: > 0 })
                {
                    foreach (var slot in mesh.MaterialSlots)
                        slot.MaterialId = RemapId(slot.MaterialId, remap);
                }

                break;
            case ModifierNode modifier:
                modifier.InputId = RemapId(modifier.InputId, remap);
                break;
            case GeneratorNode generator:
                generator.SourceId = RemapId(generator.SourceId, remap);
                generator.TargetId = RemapId(generator.TargetId, remap);
                generator.CutterId = RemapId(generator.CutterId, remap);
                break;
        }
    }

    static Guid? RemapId(Guid? id, Dictionary<Guid, Guid> remap) =>
        id is { } value && remap.TryGetValue(value, out var next) ? next : id;

    private static void RestoreLooks(SceneDocument scene)
    {
        foreach (var material in scene.Nodes.OfType<MaterialNode>())
            ApplyOverrides(material);
    }

    private static void SyncCadLinks(SceneDocument scene)
    {
        scene.CadLinks = (scene.Models ?? [])
            .Select(model => new SceneCadLink
            {
                Path = model.Path,
                Stamp = model.Stamp,
                EntityIds = [.. model.EntityIds],
            })
            .ToList();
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
