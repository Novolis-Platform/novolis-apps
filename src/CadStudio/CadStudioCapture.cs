using System.Numerics;
using Novolis.Avalonia.Modeling;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Raylib;
using Novolis.Cad.Rendering;
using Novolis.Cad.SceneBridge;
using Novolis.Cad.SceneBridge.Tessellation;
using Novolis.Math.Geometry;
using Novolis.Modeling;
using Novolis.Rendering.Backends.Cpu;
using Novolis.Rendering.Backends.Igpu;
using Novolis.Rendering.Backends.Vulkan;
using Novolis.Rendering.Compile;
using Novolis.Rendering.Materials;
using Novolis.Rendering.Runtime;
using Novolis.Rendering.Scene;
using SkiaSharp;

namespace CadStudio;

/// <summary>Headless CadStudio stills and movies for Raylib, CPU, and Vulkan.</summary>
internal static class CadStudioCapture
{
    public static void WriteRaylibStill(
        CadDocument document,
        string path,
        IReadOnlyCollection<Guid>? solidIds = null,
        int width = 1280,
        int height = 720,
        CadRenderView? camera = null,
        int scale = 0)
    {
        var (resources, lights, view, folder, volumes) = PrepareRaylib(document, solidIds);
        if (camera is not null)
            view = camera;
        CadStills.Release();
        try
        {
            var captureScale = scale is 1 or 2 ? scale : width <= 1920 ? 2 : 1;
            CadStills.Render(folder, resources, lights, [view with { Name = "still" }], width, height, volumes, captureScale);
            CopyPng(Path.Combine(folder, "still.png"), path);
        }
        finally
        {
            CadStills.Release();
        }
    }

    public static void WriteCyclesStill(
        CadDocument document,
        string path,
        CadRenderView camera,
        RenderOptions options,
        IReadOnlyCollection<Guid>? solidIds = null,
        IEnumerable<CadAreaLight>? environment = null)
    {
        var solids = CadTourSolids.Remaining(document, solidIds: solidIds);
        if (solids.Count == 0)
            throw new InvalidOperationException("Document has no drawable mesh.");
        var folder = Path.Combine(Path.GetTempPath(), "cadstudio-cycles-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var quality = options with { CacheDirectory = options.CacheDirectory ?? Path.Combine(folder, "cache") };
        CadCycles.Render(folder, document, solids, [camera with { Name = "still" }], quality, environment: environment);
        CopyPng(Path.Combine(folder, "still.png"), path);
    }

    public static IReadOnlyList<string> WriteCyclesViews(
        CadDocument document,
        string folder,
        RenderOptions options,
        IReadOnlyCollection<Guid>? solidIds = null,
        IReadOnlyList<string>? views = null)
    {
        return CadCycles.RenderDocument(
            folder,
            document,
            options: options,
            solidIds: solidIds,
            views: views);
    }

    public static CadRenderView CurrentViewCamera(
        Vector3 eye,
        Vector3 target,
        float fieldOfViewDegrees,
        float aspect,
        IReadOnlyList<CadTourSolid> solids)
    {
        var fill = LitView(solids).FillWatts;
        var halfVertical = System.Math.Tan(System.Math.Max(1f, fieldOfViewDegrees) * System.Math.PI / 360.0);
        var lensMm = 18.0 / (halfVertical * System.Math.Max(0.1, aspect));
        return new CadRenderView("still", eye, target, lensMm, fill);
    }

    public static void WriteRaylibMovie(
        CadDocument document,
        string path,
        string move,
        IReadOnlyCollection<Guid>? solidIds = null,
        int width = 1280,
        int height = 720,
        int fps = 24)
    {
        var (resources, lights, _, folder, volumes) = PrepareRaylib(document, solidIds);
        var cameras = CadStudioMoves.For(move, resources.Solids);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        CadStills.Release();
        using var renderer = new CadGpuRenderer(resources, lights, folder, width, height, volumes, scale: 1);
        CadVideo.Encode(renderer, path, fps, cameras.Length, i => cameras[i]);
    }

    public static void WritePathTraceStill(
        CadDocument document,
        string path,
        bool vulkan,
        IReadOnlyCollection<Guid>? solidIds = null,
        int width = 960,
        int height = 540,
        int samples = 48,
        Vector3? eye = null,
        Vector3? target = null,
        float fieldOfViewDegrees = 42f,
        string? backend = null,
        bool keepAlpha = false)
    {
        var solids = CadTourSolids.Remaining(document, solidIds: solidIds);
        var currentView = eye is not null && target is not null;
        CompiledScene compiled;
        if (currentView)
        {
            compiled = CompileTourScene(solids);
        }
        else
        {
            var sceneDoc = CadSceneBridge.ToSceneDocument(document, new CadSceneBridgeOptions
            {
                EnsureStudioLights = true,
                SolidIds = solidIds,
            });
            AddStudioSet(sceneDoc, solids);
            compiled = SceneCompiler.Compile(SceneDocumentRenderingBridge.ToScene(sceneDoc));
        }

        var camera = currentView
            ? CameraSnapshot.LookAt(eye!.Value, target!.Value, Vector3.UnitY, fieldOfViewDegrees, width / (float)height)
            : LitCamera(solids, width / (float)height);
        var kind = CadStudioRenderSettings.NormalizeEngine(backend ?? (vulkan ? "vulkan" : "cpu"));
        IRayTracingBackend tracer = kind switch
        {
            "vulkan" => new VulkanRayTracingBackend(deterministic: true),
            "ilgpu" => new IlgpuRayTracingBackend(),
            _ => new CpuRayTracingBackend(deterministic: true),
        };
        tracer.ResizeAsync(width, height).GetAwaiter().GetResult();
        tracer.UploadSceneAsync(compiled).GetAwaiter().GetResult();
        for (var sample = 0; sample < samples; sample++)
            tracer.RenderAsync(camera, sample).GetAwaiter().GetResult();
        if (!tracer.Output.TryGetCpuPixels(out var pixels, out var w, out var h))
            throw new InvalidOperationException("Path tracer produced no pixels.");
        WritePng(path, pixels, w, h, keepAlpha);
        if (tracer is IDisposable disposable)
            disposable.Dispose();
    }

    static readonly object RaylibPrepGate = new();
    static RaylibPrepCache? _raylibPrep;

    sealed record RaylibPrepCache(
        CadDocument Document,
        int Stamp,
        float? Clip,
        Task<(CadCyclesResources Resources, CadAreaLight[] Lights, CadRenderView View, string Folder, AmbientVolume[] Volumes)> Task);

    internal static void PrefetchRaylib(CadDocument document, float? clipY = null) =>
        _ = StartRaylibPrep(document, clipY);

    internal static (CadCyclesResources Resources, CadAreaLight[] Lights, CadRenderView View, string Folder, AmbientVolume[] Volumes) PrepareRaylib(
        CadDocument document,
        IReadOnlyCollection<Guid>? solidIds,
        float? clipY = null)
    {
        if (solidIds is { Count: > 0 })
            return PrepareRaylibCore(document, solidIds, clipY);
        return StartRaylibPrep(document, clipY).GetAwaiter().GetResult();
    }

    static Task<(CadCyclesResources Resources, CadAreaLight[] Lights, CadRenderView View, string Folder, AmbientVolume[] Volumes)> StartRaylibPrep(
        CadDocument document,
        float? clipY)
    {
        var stamp = CadDocumentStamp.Compute(document);
        lock (RaylibPrepGate)
        {
            if (_raylibPrep is { } hit
                && hit.Task is { IsFaulted: false, IsCanceled: false }
                && ReferenceEquals(hit.Document, document)
                && hit.Stamp == stamp
                && hit.Clip == clipY)
                return hit.Task;

            var task = Task.Run(() => PrepareRaylibCore(document, solidIds: null, clipY));
            _raylibPrep = new RaylibPrepCache(document, stamp, clipY, task);
            return task;
        }
    }

    static (CadCyclesResources Resources, CadAreaLight[] Lights, CadRenderView View, string Folder, AmbientVolume[] Volumes) PrepareRaylibCore(
        CadDocument document,
        IReadOnlyCollection<Guid>? solidIds,
        float? clipY)
    {
        var solids = CadTourSolids.Remaining(document, solidIds: solidIds, clipY: clipY);
        if (solids.Count == 0)
            throw new InvalidOperationException("Document has no drawable mesh.");
        var resources = CadCyclesResources.Translate(document, solids);
        var lights = resources.Lights.Where(light => light.Watts > 0).ToArray();
        if (lights.Length == 0)
            lights = CadStillRig.DefaultLights(resources.Solids);
        lights = [..lights, ..AmbientLights(resources.Solids).Skip(2)];
        var view = LitView(resources.Solids);
        var folder = Path.Combine(Path.GetTempPath(), "cadstudio-raylib-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return (resources, lights, view, folder, StudioVolumes(document, resources.Solids));
    }

    public static AmbientVolume[] StudioVolumes(CadDocument document, IReadOnlyList<CadTourSolid> solids)
    {
        var volumes = CadRaylib.DefaultVolumes(document, solids);
        if (volumes.Length > 0)
            return volumes.Select(volume => volume with { Irradiance = Vector3.Max(volume.Irradiance * 3.2f, new Vector3(0.38f, 0.38f, 0.36f)) }).ToArray();
        var (min, max, center, _) = CadStillRig.Bounds(solids);
        var half = (max - min) * 0.5f + new Vector3(0.2f);
        return [new AmbientVolume(center, half, new Vector3(0.28f, 0.28f, 0.26f))];
    }

    public static CadAreaLight[] AmbientLights(IReadOnlyList<CadTourSolid> solids)
    {
        var fill = CadStillRig.DefaultLights(solids);
        var (_, _, center, size) = CadStillRig.Bounds(solids);
        var span = MathF.Max(size, 0.05f);
        var watts = System.Math.Clamp(span * span * 36.0, 2.0, 3600.0);
        return
        [
            ..fill,
            new(center + new Vector3(0f, span * 1.7f, 0f), center, watts, span * 2.2f, span * 2.2f, new Vector3(0.82f, 0.88f, 1f)),
            new(center + new Vector3(0f, -span * 0.15f, 0f), center + Vector3.UnitY, watts * 0.4, span * 2.4f, span * 2.4f, new Vector3(0.62f, 0.58f, 0.52f)),
        ];
    }

    public static CadAreaLight[] ScaleAmbient(CadAreaLight[] lights, double strength, bool ambientOcclusion)
    {
        var scale = ambientOcclusion ? strength : strength * 0.35;
        if (System.Math.Abs(scale - 1) < 1e-4)
            return lights;
        return lights.Select(light => light with { Watts = light.Watts * scale }).ToArray();
    }

    static CompiledScene CompileTourScene(IReadOnlyList<CadTourSolid> solids)
    {
        var meshes = new List<MeshInstance>(solids.Count);
        foreach (var solid in solids)
        {
            meshes.Add(new MeshInstance(
                solid.Vertices,
                solid.Indices,
                new StandardMaterial
                {
                    BaseColor = solid.Color,
                    Roughness = 0.45f,
                },
                Matrix4x4.Identity));
        }

        var lights = AmbientLights(solids)
            .Select(light => new LightDefinition(Novolis.Rendering.Scene.LightKind.Point, light.Eye, light.Tint, (float)System.Math.Max(1.0, light.Watts / 80.0)))
            .ToList();
        lights.Add(new LightDefinition(
            Novolis.Rendering.Scene.LightKind.Directional,
            Vector3.Normalize(new Vector3(-0.35f, -1f, -0.28f)),
            new Vector3(1f, 0.97f, 0.92f),
            2.2f));
        lights.Add(new LightDefinition(
            Novolis.Rendering.Scene.LightKind.Directional,
            Vector3.Normalize(new Vector3(0.45f, -0.25f, 0.55f)),
            new Vector3(0.55f, 0.62f, 0.78f),
            0.7f));
        return SceneCompiler.Compile(new Scene(meshes, lights));
    }

    static CameraSnapshot LitCamera(IReadOnlyList<CadTourSolid> solids, float aspect)
    {
        var view = LitView(solids);
        return CameraSnapshot.LookAt(view.Eye, view.Target, Vector3.UnitY, 42f, aspect);
    }

    static void AddStudioSet(SceneDocument scene, IReadOnlyList<CadTourSolid> solids)
    {
        var (min, _, center, size) = CadStillRig.Bounds(solids);
        var root = scene.Roots().OfType<GroupNode>().First();
        var floorMat = AddSetMaterial(scene, root.Id, "Studio floor", [0.62f, 0.62f, 0.64f], 0.55f);
        var wallMat = AddSetMaterial(scene, root.Id, "Studio wall", [0.78f, 0.72f, 0.42f], 0.7f);
        AddSetBox(scene, root.Id, "Studio floor", new Vector3(center.X, min.Y - size * 0.03f, center.Z), new Vector3(size * 1.8f, size * 0.03f, size * 1.8f), floorMat);
        AddSetBox(scene, root.Id, "Studio wall", new Vector3(center.X, min.Y + size * 0.7f, center.Z - size * 1.35f), new Vector3(size * 1.8f, size * 0.7f, size * 0.03f), wallMat);
    }

    static Guid AddSetMaterial(SceneDocument scene, Guid rootId, string name, float[] color, float roughness)
    {
        var material = new MaterialNode
        {
            Name = name,
            ParentId = rootId,
            Color = color,
            Roughness = roughness,
        };
        scene.Nodes.Add(material);
        return material.Id;
    }

    static void AddSetBox(SceneDocument scene, Guid rootId, string name, Vector3 center, Vector3 half, Guid materialId)
    {
        var mesh = CadSolidTessellator.Box(half);
        mesh.Transform(Matrix4x4.CreateTranslation(center));
        var node = new MeshNode
        {
            Name = name,
            ParentId = rootId,
            MaterialId = materialId,
        };
        MeshEditBake.WriteBaked(node, mesh);
        scene.Nodes.Add(node);
    }

    static CadRenderView LitView(IReadOnlyList<CadTourSolid> solids)
    {
        var (_, _, center, size) = CadStillRig.Bounds(solids);
        var eye = center + new Vector3(size * 0.18f, size * 0.42f, size * 1.55f);
        var fill = size < 1f ? 1.0 : System.Math.Max(1.0, size * 1.5);
        return new CadRenderView("still", eye, center, 35, fill);
    }

    static void CopyPng(string source, string dest)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(dest));
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
        File.Copy(source, dest, overwrite: true);
    }

    public static void WritePng(string path, ReadOnlySpan<Rgba32> pixels, int width, int height, bool keepAlpha = false)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
        using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var pixel = pixels[y * width + x];
                var alpha = keepAlpha ? pixel.A : (pixel.A == 0 ? (byte)255 : pixel.A);
                bitmap.SetPixel(x, y, new SKColor(pixel.R, pixel.G, pixel.B, alpha));
            }
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        using var stream = File.Create(path);
        data.SaveTo(stream);
    }
}
