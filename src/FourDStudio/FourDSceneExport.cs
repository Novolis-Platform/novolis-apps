using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia.Threading;
using Novolis.Avalonia.Modeling.Services;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Raylib;
using Novolis.Cad.Rendering;
using Novolis.Modeling;
using SkiaSharp;

namespace FourDStudio;

/// <summary>Renders the scene program to one MP4: cuts, multicam, and rail cameras.</summary>
internal static class FourDSceneExport
{
    public const int Width = 3840;
    public const int Height = 2160;
    public const int DraftWidth = 1920;
    public const int DraftHeight = 1080;
    public const int Fps = 24;

    public static Task<string> ExportAsync(
        FourDStudioSession host,
        string path,
        int fps = Fps,
        Action<string>? notice = null,
        int width = Width,
        int height = Height,
        CancellationToken cancellation = default) =>
        ExportPublicationAsync(host, path, fps, notice, width, height, FourDPublicationBackend.Cycles, cancellation);

    /// <summary>Renders the scene program to one rasterized GPU companion MP4.</summary>
    public static Task<string> ExportGpuAsync(
        FourDStudioSession host,
        string path,
        int fps = Fps,
        Action<string>? notice = null,
        int width = Width,
        int height = Height,
        CancellationToken cancellation = default) =>
        ExportPublicationAsync(host, path, fps, notice, width, height, FourDPublicationBackend.Gpu, cancellation);

    static async Task<string> ExportPublicationAsync(
        FourDStudioSession host,
        string path,
        int fps,
        Action<string>? notice,
        int width,
        int height,
        FourDPublicationBackend backend,
        CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        fps = Math.Max(Fps, fps);
        width = width > 0 ? width : Width;
        height = height > 0 ? height : Height;

        var session = host.Scene;
        var duration = Math.Max(session.Document.Duration, SceneTimeEvaluator.Duration(session.Document));
        if (duration <= 0f)
            duration = 1f;
        var frames = Math.Max(1, (int)Math.Ceiling(duration * fps));
        var restoreTime = session.CurrentTime;
        var restoreCamera = session.Document.ActiveCameraId;
        var restoreGizmos = session.RenderSettings.ShowEditorGizmos;
        session.RenderSettings.ShowEditorGizmos = false;

        try
        {
            var models = LinkedModels(session.Document);
            if (models.Count == 0)
                throw new InvalidOperationException("Publication export needs at least one linked CAD model.");

            var poses = new List<FramePose>(frames);
            var log = path + ".export.log";
            File.WriteAllText(log, $"prepare {frames} frames {backend}{Environment.NewLine}");
            for (var i = 0; i < frames; i++)
            {
                var time = frames == 1 ? 0f : duration * i / (frames - 1);
                cancellation.ThrowIfCancellationRequested();
                host.EvaluateAnimation(time, refreshModels: false, present: false);
                session.Evaluator.InvalidateWorlds();
                _ = session.Evaluator.Cache;
                poses.Add(CapturePose(session, time, models, width, height));
                if (i == 0 || i + 1 == frames || i % 24 == 0)
                {
                    notice?.Invoke($"Preparing {i + 1}/{frames}…");
                    File.AppendAllText(log, $"prepare {i + 1}/{frames}{Environment.NewLine}");
                }

                if (i % 8 == 7)
                    await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            }

            File.AppendAllText(log, $"render {poses.Count} frames{Environment.NewLine}");
            var skybox = session.Document.Environment?.Skybox;
            if (backend == FourDPublicationBackend.Gpu)
            {
                await Task.Run(() => RenderGpuPublication(poses, path, width, height, fps, notice, log, skybox, cancellation), cancellation)
                    .ConfigureAwait(true);
            }
            else
            {
                await Task.Run(() => RenderPublication(poses, path, width, height, fps, notice, log, skybox, cancellation), cancellation)
                    .ConfigureAwait(true);
            }

            File.AppendAllText(log, $"done {path}{Environment.NewLine}");
            return path;
        }
        catch (OperationCanceledException)
        {
            File.AppendAllText(path + ".export.log", "cancelled" + Environment.NewLine);
            throw;
        }
        catch (Exception exception)
        {
            File.AppendAllText(path + ".export.log", exception + Environment.NewLine);
            throw;
        }
        finally
        {
            session.RenderSettings.ShowEditorGizmos = restoreGizmos;
            host.EvaluateAnimation(restoreTime);
            if (restoreCamera is { } cameraId)
            {
                session.Document.ActiveCameraId = cameraId;
                session.RequestLookThrough();
            }
        }
    }

    /// <summary>Renders one full CAD publication frame with authored art, decals, and stage lighting.</summary>
    public static Task<string> RenderStillAsync(
        FourDStudioSession host,
        string path,
        int width = DraftWidth,
        int height = DraftHeight,
        CancellationToken cancellation = default) =>
        RenderPublicationStillAsync(host, path, width, height, FourDPublicationBackend.Cycles, cancellation);

    /// <summary>Renders one rasterized GPU companion still with authored CAD art, decals, and stage lighting.</summary>
    public static Task<string> RenderGpuStillAsync(
        FourDStudioSession host,
        string path,
        int width = DraftWidth,
        int height = DraftHeight,
        CancellationToken cancellation = default) =>
        RenderPublicationStillAsync(host, path, width, height, FourDPublicationBackend.Gpu, cancellation);

    static async Task<string> RenderPublicationStillAsync(
        FourDStudioSession host,
        string path,
        int width,
        int height,
        FourDPublicationBackend backend,
        CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        width = width > 0 ? width : DraftWidth;
        height = height > 0 ? height : DraftHeight;

        var session = host.Scene;
        var restoreTime = session.CurrentTime;
        var restoreCamera = session.Document.ActiveCameraId;
        var restoreGizmos = session.RenderSettings.ShowEditorGizmos;
        session.RenderSettings.ShowEditorGizmos = false;
        try
        {
            var models = LinkedModels(session.Document);
            if (models.Count == 0)
                throw new InvalidOperationException("Publication still needs at least one linked CAD model.");

            host.EvaluateAnimation(restoreTime, refreshModels: false, present: false);
            session.Evaluator.InvalidateWorlds();
            _ = session.Evaluator.Cache;
            var pose = CapturePose(session, restoreTime, models, width, height);
            var skybox = session.Document.Environment?.Skybox;
            if (backend == FourDPublicationBackend.Gpu)
            {
                await Task.Run(
                    () => RenderGpuStill(pose, path, width, height, skybox, cancellation),
                    cancellation).ConfigureAwait(true);
            }
            else
            {
                await Task.Run(
                    () => RenderStill(pose, path, width, height, skybox, cancellation),
                    cancellation).ConfigureAwait(true);
            }

            return path;
        }
        finally
        {
            session.RenderSettings.ShowEditorGizmos = restoreGizmos;
            host.EvaluateAnimation(restoreTime);
            if (restoreCamera is { } cameraId)
            {
                session.Document.ActiveCameraId = cameraId;
                session.RequestLookThrough();
            }
        }
    }

    static List<StageModel> LinkedModels(SceneDocument document)
    {
        var models = new List<StageModel>();
        foreach (var model in document.Models ?? [])
        {
            if (string.IsNullOrWhiteSpace(model.Path) || !File.Exists(model.Path))
                throw new InvalidOperationException($"Linked CAD model is missing: {model.Name}.");
            models.Add(model);
        }

        return models;
    }

    static FramePose CapturePose(SceneSessionService session, float time, IReadOnlyList<StageModel> models, int width, int height)
    {
        var document = session.Document;
        var frame = StageProgramResolver.Resolve(document, time);
        if (frame.Cameras.Count == 0)
            throw new InvalidOperationException("The scene has no camera to render.");
        var cameras = frame.Cameras.Select(camera => ToView(session, camera, width, height)).ToArray();
        var captured = new ModelCapture[models.Count];
        for (var i = 0; i < models.Count; i++)
            captured[i] = CaptureModel(session, models[i]);
        var particles = CaptureParticles(session, time);
        var lighting = FourDPublicationLighting.Capture(session);
        return new FramePose(
            time,
            cameras,
            frame.Layout,
            captured,
            lighting,
            particles);
    }

    static ModelCapture CaptureModel(SceneSessionService session, StageModel model)
    {
        var states = model.States is { Count: > 0 }
            ? Quantize(model.States)
            : null;
        var world = Matrix4x4.Identity;
        if (session.Evaluator.Worlds.TryGetValue(model.GroupId, out var evaluated))
            world = evaluated;
        else if (session.Document.Find(model.GroupId) is { } group)
            world = WorldOf(session.Document, group);
        var folder = Path.GetDirectoryName(Path.GetFullPath(model.Path)) ?? Path.GetTempPath();
        var stateKey = Fingerprint(states);
        return new ModelCapture(
            model.Id.ToString("N"),
            model.Path,
            folder,
            states,
            stateKey,
            world);
    }

    static CadGlowParticle[] CaptureParticles(SceneSessionService session, float time)
    {
        var particles = new List<SceneParticle>();
        SceneParticleField.Evaluate(session.Document, session.Evaluator.Worlds, time, particles);
        if (particles.Count == 0)
            return [];

        var glow = new CadGlowParticle[particles.Count];
        for (var i = 0; i < particles.Count; i++)
        {
            var particle = particles[i];
            glow[i] = new CadGlowParticle(particle.Position, particle.Size, particle.Color, particle.Alpha);
        }

        return glow;
    }

    static Dictionary<string, float> Quantize(IReadOnlyDictionary<string, float> states)
    {
        var quantized = new Dictionary<string, float>(states.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var (id, value) in states)
        {
            quantized[id] = id.EndsWith("/position", StringComparison.OrdinalIgnoreCase)
                ? MathF.Round(value / 10f) * 10f
                : id.EndsWith("/intensity", StringComparison.OrdinalIgnoreCase) || id.EndsWith("/dim", StringComparison.OrdinalIgnoreCase)
                    ? MathF.Round(value / 20f) * 20f
                    : MathF.Round(value);
        }

        return quantized;
    }

    static string Fingerprint(IReadOnlyDictionary<string, float>? states)
    {
        if (states is not { Count: > 0 })
            return "";
        return string.Join(
            "|",
            states.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                .Select(pair => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{pair.Key}={pair.Value:0.###}")));
    }

    static CadRenderView ToView(SceneSessionService session, CameraNode camera, int width, int height)
    {
        var evaluated = session.Evaluator.Cache.Cameras.FirstOrDefault(node => node.Source.Id == camera.Id);
        var eye = evaluated?.WorldPosition
            ?? new Vector3(camera.Transform.Position[0], camera.Transform.Position[1], camera.Transform.Position[2]);
        var target = new Vector3(camera.Target[0], camera.Target[1], camera.Target[2]);
        var aspect = width / (double)height;
        var vertical = camera.FovDeg > 1 ? camera.FovDeg : 45;
        return new CadRenderView(camera.Name ?? "camera", eye, target, 35)
        {
            FovDeg = HorizontalFovFromVertical(vertical, aspect),
            Aspect = aspect,
        };
    }

    internal static (int Width, int Height) SizeForPreset(string? preset) =>
        string.Equals(preset, "draft", StringComparison.OrdinalIgnoreCase)
            ? (DraftWidth, DraftHeight)
            : (Width, Height);

    internal const string GpuStillSuggestedName = "scene-gpu.png";
    internal const string GpuVideoSuggestedName = "scene-gpu.mp4";

    internal static string GpuOutputPath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var directory = Path.GetDirectoryName(path);
        var name = Path.GetFileNameWithoutExtension(path);
        var extension = Path.GetExtension(path);
        if (!name.EndsWith("-gpu", StringComparison.OrdinalIgnoreCase))
            name += "-gpu";
        return string.IsNullOrWhiteSpace(directory)
            ? name + extension
            : Path.Combine(directory, name + extension);
    }

    internal static int GpuScale(int width, bool video) =>
        video ? 1 : width <= DraftWidth ? 2 : 1;

    internal static bool GpuSceneNeedsReload(string? previousState, string? previousLighting, string state, string lighting) =>
        previousState is null
        || previousLighting is null
        || !string.Equals(previousState, state, StringComparison.Ordinal)
        || !string.Equals(previousLighting, lighting, StringComparison.Ordinal);

    internal static byte[] CompositePublicationTiles(
        IReadOnlyList<byte[]> tiles,
        int width,
        int height,
        string? layout)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        if (tiles.Count == 0)
            throw new ArgumentException("Publication compose needs at least one camera tile.", nameof(tiles));
        if (tiles.Count == 1)
            return tiles[0];
        return StageProgramResolver.Composite(
            tiles,
            Enumerable.Repeat((width, height), tiles.Count).ToArray(),
            width,
            height,
            layout ?? StageProgramResolver.Single);
    }

    /// <summary>Stage cameras store a vertical field of view, matching the shaded preview.</summary>
    internal static double HorizontalFovFromVertical(double verticalFovDeg, double aspect)
    {
        if (verticalFovDeg <= 1 || verticalFovDeg >= 179)
            throw new ArgumentOutOfRangeException(nameof(verticalFovDeg), "Vertical FOV must be between 1 and 179 degrees.");
        if (aspect <= 0)
            throw new ArgumentOutOfRangeException(nameof(aspect), "Aspect must be positive.");
        var half = System.Math.Tan(verticalFovDeg * System.Math.PI / 360.0) * aspect;
        return 2.0 * System.Math.Atan(half) * (180.0 / System.Math.PI);
    }

    static Matrix4x4 WorldOf(SceneDocument document, SceneNode node)
    {
        var world = node.Transform.ToMatrix();
        var current = node;
        var guard = 0;
        while (current.ParentId is { } parentId && document.Find(parentId) is { } parent && guard++ < 64)
        {
            world *= parent.Transform.ToMatrix();
            current = parent;
        }

        return world;
    }

    static void RenderPublication(
        IReadOnlyList<FramePose> poses,
        string path,
        int width,
        int height,
        int fps,
        Action<string>? notice,
        string log,
        string? skybox,
        CancellationToken cancellation)
    {
        var stills = Path.Combine(
            Path.GetDirectoryName(Path.GetFullPath(path)) ?? Path.GetTempPath(),
            Path.GetFileNameWithoutExtension(path) + "-frames");
        Directory.CreateDirectory(stills);
        var frames = Path.Combine(Path.GetTempPath(), "novolis-4d-cycles-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(frames);
        try
        {
            var clock = Stopwatch.StartNew();
            var plan = BuildCyclesPlan(poses, width, height);
            var rendered = 0;
            var encoded = 0;
            var total = plan.Frames.Count;
            File.AppendAllText(log, $"cycles prepare {total} views{Environment.NewLine}");
            var readyViews = new HashSet<string>(StringComparer.Ordinal);
            using var encoder = new SceneVideoEncoder(path, width, height, fps);
            RenderCycleBatches(
                plan, frames, CyclesOptions(width, height), BackdropFor(skybox, frames),
                name =>
                {
                    cancellation.ThrowIfCancellationRequested();
                    readyViews.Add(name);
                    rendered++;
                    if (rendered == 1 || rendered == total || rendered % fps == 0)
                        File.AppendAllText(log, $"cycles {rendered}/{total} views {clock.ElapsedMilliseconds}ms{Environment.NewLine}");

                    // Batch completion can be out of timeline order; only feed complete frames in order.
                    while (encoded < poses.Count && plan.Outputs[encoded].All(tile => readyViews.Contains(tile.Name)))
                    {
                        cancellation.ThrowIfCancellationRequested();
                        var tiles = plan.Outputs[encoded];
                        var pose = poses[encoded];
                        var rgba = ComposeCycleFrame(frames, tiles, pose.Layout, width, height);
                        encoder.Write(rgba);
                        if (encoded == 0 || encoded + 1 == poses.Count || encoded % fps == 0)
                            WritePng(Path.Combine(stills, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"t{pose.Time:00.00}.png")), rgba, width, height);
                        foreach (var tile in tiles)
                        {
                            File.Delete(Path.Combine(frames, tile.Name + ".png"));
                            readyViews.Remove(tile.Name);
                        }
                        encoded++;
                    }
                    notice?.Invoke($"Cycles {rendered}/{total} views · {encoded}/{poses.Count} video frames…");
                },
                cancellation, log);

            cancellation.ThrowIfCancellationRequested();
            if (encoded != poses.Count)
                throw new IOException($"Cycles delivered {encoded}/{poses.Count} video frames.");
            notice?.Invoke($"Finalizing {encoded} full-look frames…");
            encoder.Finish();
            File.AppendAllText(log, $"cycles encoded {clock.ElapsedMilliseconds}ms{Environment.NewLine}");
        }
        finally
        {
            if (Directory.Exists(frames))
                Directory.Delete(frames, recursive: true);
        }
    }

    static void RenderStill(
        FramePose pose,
        string path,
        int width,
        int height,
        string? skybox,
        CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        var frames = Path.Combine(Path.GetTempPath(), "novolis-4d-cycles-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(frames);
        try
        {
            var plan = BuildCyclesPlan([pose], width, height);
            RenderCycleBatches(
                plan, frames, CyclesOptions(width, height), BackdropFor(skybox, frames),
                cancellation: cancellation);
            cancellation.ThrowIfCancellationRequested();
            WritePng(path, ComposeCycleFrame(frames, plan.Outputs[0], pose.Layout, width, height), width, height);
        }
        finally
        {
            if (Directory.Exists(frames))
                Directory.Delete(frames, recursive: true);
        }
    }

    static void RenderCycleBatches(
        CyclesPlan plan,
        string folder,
        RenderOptions options,
        CadCyclesBackdrop backdrop,
        Action<string>? ready = null,
        CancellationToken cancellation = default,
        string? log = null)
    {
        // The worker has one raster width per job. Reuse its scene for all views of that size,
        // including nonadjacent cuts, without running multiple workers on the same GPU.
        foreach (var batch in plan.Frames.GroupBy(entry => entry.Tile.Size))
        {
            cancellation.ThrowIfCancellationRequested();
            var frames = batch.Select(entry => entry.Frame).ToArray();
            var (width, height) = batch.Key;
            if (log is not null)
                File.AppendAllText(log, $"cycles batch {width}×{height}: {frames.Length} views{Environment.NewLine}");
            CadCycles.RenderSequence(folder, plan.Instances, frames, options with { Width = width, Height = height },
                backdrop, ready, cancellation);
        }
    }

    static CyclesPlan BuildCyclesPlan(IReadOnlyList<FramePose> poses, int width, int height)
    {
        var catalog = BuildCyclesVariants(poses);
        var frames = BuildCyclesFrames(poses, catalog.VariantIds, width, height, out var outputs);
        return new CyclesPlan(catalog.Instances, frames, outputs);
    }

    static CyclesVariantCatalog BuildCyclesVariants(IReadOnlyList<FramePose> poses)
    {
        var local = new Dictionary<string, CadCyclesResources>(StringComparer.OrdinalIgnoreCase);
        var variants = new Dictionary<string, List<CadCyclesSequenceVariant>>(StringComparer.Ordinal);
        var variantIds = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var model in poses.SelectMany(pose => pose.Models))
        {
            var key = model.InstanceId + "|" + model.Path + "|" + model.StateKey;
            if (variantIds.ContainsKey(key))
                continue;
            if (!variants.TryGetValue(model.InstanceId, out var instanceVariants))
            {
                instanceVariants = [];
                variants[model.InstanceId] = instanceVariants;
            }

            var localKey = model.Path + "|" + model.StateKey;
            if (!local.TryGetValue(localKey, out var resources))
            {
                resources = OpenLocal(model);
                local[localKey] = resources;
            }

            var variantId = "state-" + instanceVariants.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            instanceVariants.Add(new CadCyclesSequenceVariant(variantId, resources));
            variantIds[key] = variantId;
        }

        return new CyclesVariantCatalog(
            variants.Select(pair => new CadCyclesSequenceInstance(pair.Key, pair.Value)).ToArray(),
            variantIds);
    }

    static IReadOnlyList<(CycleTile Tile, CadCyclesSequenceFrame Frame)> BuildCyclesFrames(
        IReadOnlyList<FramePose> poses,
        IReadOnlyDictionary<string, string> variantIds,
        int width,
        int height,
        out IReadOnlyList<CycleTile[]> outputs)
    {
        var tiles = new List<CycleTile[]>(poses.Count);
        var frames = new List<(CycleTile, CadCyclesSequenceFrame)>();
        for (var poseIndex = 0; poseIndex < poses.Count; poseIndex++)
        {
            var pose = poses[poseIndex];
            var sizes = CycleTileSizes(width, height, pose.Cameras.Length, pose.Layout);
            var frameTiles = new CycleTile[sizes.Length];
            var modelPoses = pose.Models.Select(model =>
            {
                var key = model.InstanceId + "|" + model.Path + "|" + model.StateKey;
                return new CadCyclesSequencePose(model.InstanceId, variantIds[key], model.World);
            }).ToArray();
            var particles = pose.Particles
                .Select(particle => new CadCyclesParticle(
                    particle.Position,
                    particle.Size,
                    particle.Color,
                    particle.Alpha))
                .ToArray();
            for (var cameraIndex = 0; cameraIndex < sizes.Length; cameraIndex++)
            {
                var name = string.Create(
                    System.Globalization.CultureInfo.InvariantCulture,
                    $"f{poseIndex:000000}-c{cameraIndex:00}");
                var tile = new CycleTile(name, sizes[cameraIndex]);
                frameTiles[cameraIndex] = tile;
                frames.Add((tile, new CadCyclesSequenceFrame(
                    name,
                    pose.Cameras[cameraIndex] with { Name = name, Aspect = null },
                    modelPoses,
                    pose.Lighting.Lights,
                    pose.Lighting.Environment,
                    particles)));
            }

            tiles.Add(frameTiles);
        }

        outputs = tiles;
        return frames;
    }

    internal static (int Width, int Height)[] CycleTileSizes(int width, int height, int cameras, string? layout)
    {
        var tiles = StageProgramResolver.Tiles(width, height, cameras, layout ?? StageProgramResolver.Single);
        // Use exact multiples of the output aspect so the captured camera lens and letterbox
        // remain unchanged. The batch owns the raster dimensions, not the camera.
        var gcd = width;
        for (var divisor = height; divisor != 0;)
            (gcd, divisor) = (divisor, gcd % divisor);
        var unitW = width / gcd;
        var unitH = height / gcd;
        return tiles.Select(tile =>
        {
            var units = Math.Min(tile.Width / unitW, tile.Height / unitH);
            return units * unitH >= 4 ? (units * unitW, units * unitH) : (width, height);
        }).ToArray();
    }

    static RenderOptions CyclesOptions(int width, int height)
    {
        var final = width >= Width || height >= Height;
        return final
            ? new RenderOptions(width, height, 64)
            {
                Workers = 1,
                Bounces = 7,
                NoiseThreshold = 0.025,
                GpuDenoise = true,
                Cull = false,
            }
            : new RenderOptions(width, height, 20)
            {
                Workers = 1,
                Bounces = 5,
                NoiseThreshold = 0.05,
                GpuDenoise = true,
                Cull = false,
            };
    }

    static CadCyclesBackdrop BackdropFor(string? skybox, string temporaryFolder)
    {
        if (StageSkybox.IsStudio(skybox))
            return CadCyclesBackdrop.Studio;
        if (StageSkybox.IsFile(skybox))
            return CadCyclesBackdrop.File(skybox!.Trim());

        const int width = 2048;
        const int height = 1024;
        var path = Path.Combine(temporaryFolder, "space-skybox.png");
        WritePng(path, StageSkybox.CreateSpace(width, height), width, height);
        return CadCyclesBackdrop.File(path);
    }

    static byte[] ComposeCycleFrame(
        string folder,
        IReadOnlyList<CycleTile> views,
        string? layout,
        int width,
        int height)
    {
        var sizes = views.Select(view => view.Size).ToArray();
        var tiles = views.Select(view => ReadPng(Path.Combine(folder, view.Name + ".png"), view.Size.Width, view.Size.Height)).ToArray();
        return tiles.Length == 1 && sizes[0] == (width, height)
            ? tiles[0]
            : StageProgramResolver.Composite(tiles, sizes, width, height, layout ?? StageProgramResolver.Single);
    }

    static void RenderGpuPublication(
        IReadOnlyList<FramePose> poses,
        string path,
        int width,
        int height,
        int fps,
        Action<string>? notice,
        string log,
        string? skybox,
        CancellationToken cancellation)
    {
        var stills = Path.Combine(
            Path.GetDirectoryName(Path.GetFullPath(path)) ?? Path.GetTempPath(),
            Path.GetFileNameWithoutExtension(path) + "-frames");
        Directory.CreateDirectory(stills);
        CadStills.Release();
        CadGpuRenderer? renderer = null;
        string? stateFingerprint = null;
        string? lightingFingerprint = null;
        Matrix4x4[]? uploadedWorlds = null;
        Matrix4x4[]? previousWorlds = null;
        var local = new Dictionary<string, CadCyclesResources>(StringComparer.OrdinalIgnoreCase);
        var scale = GpuScale(width, video: true);
        var clock = Stopwatch.StartNew();
        try
        {
            File.AppendAllText(log, $"gpu direct {poses.Count} frames scale {scale}{Environment.NewLine}");
            // The synchronous encoder callback keeps WGL creation, draws, and disposal on one thread.
            CadVideo.EncodeFrames(path, width, height, fps, poses.Count, (i, raw) =>
            {
                var pose = poses[i];
                var state = StateFingerprint(pose.Models);
                var lighting = pose.Lighting.Fingerprint;
                var worlds = pose.Models.Select(model => model.World).ToArray();
                if (renderer is null)
                {
                    var prepared = PrepareGpuWorld(pose, local);
                    notice?.Invoke($"Opening GPU companion for frame {i + 1}/{poses.Count}…");
                    File.AppendAllText(log, $"gpu open {i + 1}/{poses.Count}{Environment.NewLine}");
                    renderer = OpenGpuRenderer(prepared.Scene, prepared.Lights, width, height, skybox, scale, prepared.InstanceSolidCounts);
                    uploadedWorlds = worlds;
                }
                else if (GpuSceneNeedsReload(stateFingerprint, lightingFingerprint, state, lighting))
                {
                    var prepared = PrepareGpuWorld(pose, local);
                    notice?.Invoke($"Reloading GPU companion for frame {i + 1}/{poses.Count}…");
                    File.AppendAllText(log, $"gpu reload {i + 1}/{poses.Count}{Environment.NewLine}");
                    renderer.Reload(prepared.Scene, prepared.Lights, Path.GetTempPath(), volumes: null, instanceSolidCounts: prepared.InstanceSolidCounts);
                    uploadedWorlds = worlds;
                }
                else if (previousWorlds is null || !worlds.AsSpan().SequenceEqual(previousWorlds))
                {
                    var prepared = PrepareGpuWorld(pose, local);
                    var relative = uploadedWorlds is null ? null : GpuRelativePoses(uploadedWorlds, worlds);
                    if (relative is not null && renderer.TrySetInstancePose(prepared.Scene, prepared.Lights, relative))
                    {
                        if (i + 1 == poses.Count || i % fps == 0)
                            File.AppendAllText(log, $"gpu instance pose {i + 1}/{poses.Count}{Environment.NewLine}");
                    }
                    else if (renderer.TryUpdatePose(prepared.Scene, prepared.Lights))
                    {
                        if (uploadedWorlds is not null)
                            File.AppendAllText(log, $"gpu vertex pose {i + 1}/{poses.Count}{Environment.NewLine}");
                        uploadedWorlds = null;
                    }
                    else
                    {
                        File.AppendAllText(log, $"gpu reload {i + 1}/{poses.Count}{Environment.NewLine}");
                        renderer.Reload(prepared.Scene, prepared.Lights, Path.GetTempPath(), volumes: null, instanceSolidCounts: prepared.InstanceSolidCounts);
                        uploadedWorlds = worlds;
                    }
                }

                stateFingerprint = state;
                lightingFingerprint = lighting;
                previousWorlds = worlds;
                notice?.Invoke($"GPU {i + 1}/{poses.Count} at {width}×{height}…");
                DrawGpuPose(renderer, pose, raw, width, height);
                if (i == 0 || i + 1 == poses.Count || i % fps == 0)
                {
                    File.AppendAllText(log, $"gpu render {i + 1}/{poses.Count}{Environment.NewLine}");
                    WritePng(
                        Path.Combine(stills, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"t{pose.Time:00.00}.png")),
                        Flip(raw, width, height),
                        width,
                        height);
                }
            }, cancellation);
        }
        finally
        {
            renderer?.Dispose();
        }

        File.AppendAllText(log, $"gpu encoded {clock.ElapsedMilliseconds}ms{Environment.NewLine}");
    }

    internal static Matrix4x4[]? GpuRelativePoses(Matrix4x4[] uploaded, Matrix4x4[] worlds)
    {
        var result = new Matrix4x4[worlds.Length];
        for (var i = 0; i < worlds.Length; i++)
        {
            if (uploaded[i] == worlds[i])
                result[i] = Matrix4x4.Identity;
            else if (Matrix4x4.Invert(uploaded[i], out var inverse))
                result[i] = inverse * worlds[i];
            else
                return null;
        }

        return result;
    }

    static void RenderGpuStill(
        FramePose pose,
        string path,
        int width,
        int height,
        string? skybox,
        CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        CadStills.Release();
        var local = new Dictionary<string, CadCyclesResources>(StringComparer.OrdinalIgnoreCase);
        var prepared = PrepareGpuWorld(pose, local);
        using var renderer = OpenGpuRenderer(prepared.Scene, prepared.Lights, width, height, skybox, GpuScale(width, video: false));
        cancellation.ThrowIfCancellationRequested();
        var raw = new byte[checked(width * height * 4)];
        DrawGpuPose(renderer, pose, raw, width, height);
        WritePng(path, Flip(raw, width, height), width, height);
    }

    static (CadCyclesResources Scene, CadAreaLight[] Lights, int[] InstanceSolidCounts) PrepareGpuWorld(
        FramePose pose,
        Dictionary<string, CadCyclesResources> local)
    {
        var parts = new CadCyclesResources[pose.Models.Length];
        for (var i = 0; i < pose.Models.Length; i++)
        {
            var model = pose.Models[i];
            var key = model.Path + "|" + model.StateKey;
            if (!local.TryGetValue(key, out var resources))
            {
                resources = OpenLocal(model);
                local[key] = resources;
            }

            parts[i] = resources.Transform(model.World);
        }

        var combined = FourDPublicationLighting.ApplyEnvironment(
            CadCyclesResources.Combine(parts),
            pose.Lighting);
        return (combined, FourDPublicationLighting.MergeLights(combined, pose.Lighting),
            parts.Select(part => part.Solids.Count).ToArray());
    }

    static CadGpuRenderer OpenGpuRenderer(
        CadCyclesResources prepared,
        IReadOnlyList<CadAreaLight> lights,
        int width,
        int height,
        string? skybox,
        int scale,
        IReadOnlyList<int>? instanceSolidCounts = null)
    {
        try
        {
            var renderer = new CadGpuRenderer(
                prepared,
                lights,
                Path.GetTempPath(),
                width,
                height,
                volumes: null,
                scale: scale,
                interactive: false,
                instanceSolidCounts: instanceSolidCounts);
            try
            {
                ApplyGpuSkybox(renderer, skybox);
                return renderer;
            }
            catch
            {
                renderer.Dispose();
                throw;
            }
        }
        catch (Exception exception) when (exception is PlatformNotSupportedException or InvalidOperationException or DllNotFoundException)
        {
            throw new InvalidOperationException(
                "GPU companion rendering needs a Windows WGL/Raylib context. " + exception.Message,
                exception);
        }
    }

    static void ApplyGpuSkybox(CadGpuRenderer renderer, string? skybox)
    {
        if (StageSkybox.IsStudio(skybox))
        {
            renderer.SetSkybox(0, 0, ReadOnlySpan<byte>.Empty);
            return;
        }

        if (StageSkybox.IsFile(skybox))
        {
            using var image = SKBitmap.Decode(skybox!.Trim()) ?? throw new InvalidDataException(skybox);
            using var pixels = image.Copy(SKColorType.Rgba8888);
            renderer.SetSkybox(pixels.Width, pixels.Height, pixels.Bytes);
            return;
        }

        const int skyWidth = 2048;
        const int skyHeight = 1024;
        renderer.SetSkybox(skyWidth, skyHeight, StageSkybox.CreateSpace(skyWidth, skyHeight));
    }

    static void DrawGpuPose(CadGpuRenderer renderer, FramePose pose, byte[] raw, int width, int height)
    {
        renderer.SetParticles(pose.Particles);
        if (pose.Cameras.Length == 1)
        {
            renderer.Draw(pose.Cameras[0], raw);
            return;
        }

        var tiles = new byte[pose.Cameras.Length][];
        for (var c = 0; c < pose.Cameras.Length; c++)
        {
            renderer.Draw(pose.Cameras[c] with { Aspect = width / (double)height }, raw);
            tiles[c] = Flip(raw, width, height);
        }

        CopyFlipped(CompositePublicationTiles(tiles, width, height, pose.Layout), raw, width, height);
    }

    static byte[] Flip(byte[] raw, int width, int height)
    {
        var flipped = new byte[raw.Length];
        CopyFlipped(raw, flipped, width, height);
        return flipped;
    }

    static void CopyFlipped(byte[] source, byte[] target, int width, int height)
    {
        var stride = width * 4;
        for (var y = 0; y < height; y++)
            Buffer.BlockCopy(source, y * stride, target, (height - 1 - y) * stride, stride);
    }

    static string StateFingerprint(IReadOnlyList<ModelCapture> models) =>
        string.Join("||", models.Select(model => model.InstanceId + "|" + model.Path + "|" + model.StateKey));

    static CadCyclesResources OpenLocal(ModelCapture model)
    {
        var cad = CadDocumentFile.Open(model.Path);
        CadMaterialLibrary.BindFromFile(cad, model.Path);
        CadLayersSidecar.BindFromFile(cad, model.Path);
        CadClassificationAxes.ConfigureShip(cad);
        CadDoors.EnsureLeaves(cad);
        if (model.States is { Count: > 0 })
            CadStates.SetMany(cad, model.States);

        var prepared = CadRaylib.Prepare(
            cad,
            solidId: null,
            classification: null,
            solidIds: null,
            views: null,
            cameras: [new CadRenderView("export", new Vector3(0f, 8f, 24f), Vector3.Zero, 35)],
            volumes: null,
            namedStills: false);
        return prepared.Resources.ResolveTextures(model.Folder);
    }

    static byte[] ReadPng(string path, int width, int height)
    {
        using var image = SKBitmap.Decode(path) ?? throw new InvalidDataException(path);
        if (image.Width != width || image.Height != height)
            throw new InvalidDataException($"Cycles frame '{path}' is {image.Width}×{image.Height}, expected {width}×{height}.");
        using var rgba = image.Copy(SKColorType.Rgba8888);
        var result = new byte[checked(width * height * 4)];
        for (var y = 0; y < height; y++)
            Marshal.Copy(rgba.GetPixels() + y * rgba.RowBytes, result, y * width * 4, width * 4);
        return result;
    }

    static void WritePng(string path, byte[] rgba, int width, int height)
    {
        using var image = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        var stride = width * 4;
        for (var y = 0; y < height; y++)
            Marshal.Copy(rgba, y * stride, image.GetPixels() + y * image.RowBytes, stride);
        image.NotifyPixelsChanged();
        using var png = image.Encode(SKEncodedImageFormat.Png, 100) ?? throw new IOException(path);
        using var output = File.Create(path);
        png.SaveTo(output);
    }

    readonly record struct ModelCapture(
        string InstanceId,
        string Path,
        string Folder,
        Dictionary<string, float>? States,
        string StateKey,
        Matrix4x4 World);

    readonly record struct FramePose(
        float Time,
        CadRenderView[] Cameras,
        string? Layout,
        ModelCapture[] Models,
        FourDPublicationLighting.Snapshot Lighting,
        CadGlowParticle[] Particles);

    readonly record struct CyclesPlan(
        IReadOnlyList<CadCyclesSequenceInstance> Instances,
        IReadOnlyList<(CycleTile Tile, CadCyclesSequenceFrame Frame)> Frames,
        IReadOnlyList<CycleTile[]> Outputs);

    readonly record struct CycleTile(string Name, (int Width, int Height) Size);

    readonly record struct CyclesVariantCatalog(
        IReadOnlyList<CadCyclesSequenceInstance> Instances,
        IReadOnlyDictionary<string, string> VariantIds);
}
