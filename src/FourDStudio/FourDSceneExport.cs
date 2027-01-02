using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia.Threading;
using Novolis.Avalonia.Modeling.Services;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Raylib;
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

    public static async Task<string> ExportAsync(
        FourDStudioSession host,
        string path,
        int fps = Fps,
        Action<string>? notice = null,
        int width = Width,
        int height = Height,
        CancellationToken cancellation = default)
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
            File.WriteAllText(log, $"prepare {frames} frames{Environment.NewLine}");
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
            await Task.Run(() => RenderPublication(poses, path, width, height, fps, notice, log, skybox, cancellation), cancellation)
                .ConfigureAwait(true);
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
        return new FramePose(time, cameras, frame.Layout, captured, Fingerprint(captured), StateFingerprint(captured), particles);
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
        return new ModelCapture(model.Path, folder, states, world, Fingerprint(states) + "|" + PoseKey(world));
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

    static string Fingerprint(IReadOnlyList<ModelCapture> models) =>
        string.Join("||", models.Select(model => model.Path + "|" + model.Key));

    static string StateFingerprint(IReadOnlyList<ModelCapture> models) =>
        string.Join("||", models.Select(model => model.Path + "|" + Fingerprint(model.States)));

    static string PoseKey(Matrix4x4 world) =>
        string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{world.M11:0.###},{world.M12:0.###},{world.M13:0.###},{world.M21:0.###},{world.M22:0.###},{world.M23:0.###},{world.M31:0.###},{world.M32:0.###},{world.M33:0.###},{world.M41:0.###},{world.M42:0.###},{world.M43:0.###}");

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
        CadStills.Release();
        CadGpuRenderer? renderer = null;
        var fingerprint = "\0";
        var stateFingerprint = "\0";
        var local = new Dictionary<string, CadCyclesResources>(StringComparer.OrdinalIgnoreCase);
        var raw = new byte[checked(width * height * 4)];
        using var encoder = new SceneVideoEncoder(path, width, height, fps);
        try
        {
            for (var i = 0; i < poses.Count; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                var pose = poses[i];
                if (renderer is null || !string.Equals(fingerprint, pose.Fingerprint, StringComparison.Ordinal))
                {
                    var prepared = PrepareWorld(pose.Models, local);
                    var stateChanged = renderer is null
                        || !string.Equals(stateFingerprint, pose.StateFingerprint, StringComparison.Ordinal);
                    if (renderer is null)
                    {
                        notice?.Invoke($"Reloading model states for frame {i + 1}/{poses.Count}…");
                        File.AppendAllText(log, $"reload {i + 1}/{poses.Count} {pose.Fingerprint}{Environment.NewLine}");
                        renderer = OpenRenderer(prepared, width, height, skybox);
                    }
                    else if (stateChanged || i % 8 == 0 || !renderer.TryUpdatePose(prepared, prepared.Lights))
                    {
                        notice?.Invoke($"Reloading model states for frame {i + 1}/{poses.Count}…");
                        File.AppendAllText(log, $"reload {i + 1}/{poses.Count} {pose.Fingerprint}{Environment.NewLine}");
                        renderer.Reload(prepared, prepared.Lights, Path.GetTempPath());
                    }
                    else if (i == 0 || i + 1 == poses.Count || i % fps == 0)
                    {
                        File.AppendAllText(log, $"pose {i + 1}/{poses.Count}{Environment.NewLine}");
                    }

                    File.AppendAllText(log, $"ready {i + 1}/{poses.Count} skybox {skybox ?? StageSkybox.Space}{Environment.NewLine}");
                    fingerprint = pose.Fingerprint;
                    stateFingerprint = pose.StateFingerprint;
                }

                notice?.Invoke($"Rendering {i + 1}/{poses.Count} at {width}×{height}…");
                if (i == 0 || i + 1 == poses.Count || i % fps == 0)
                    File.AppendAllText(log, $"render {i + 1}/{poses.Count}{Environment.NewLine}");
                byte[] rgba;
                renderer.SetParticles(pose.Particles);
                if (i == 0 || i + 1 == poses.Count || i % fps == 0)
                {
                    var camera = pose.Cameras[0];
                    File.AppendAllText(
                        log,
                        string.Create(
                            System.Globalization.CultureInfo.InvariantCulture,
                            $"camera {camera.Name} eye={camera.Eye.X:0.###},{camera.Eye.Y:0.###},{camera.Eye.Z:0.###} target={camera.Target.X:0.###},{camera.Target.Y:0.###},{camera.Target.Z:0.###} fov={camera.FovDeg:0.###}{Environment.NewLine}"));
                }

                if (pose.Cameras.Length == 1)
                {
                    renderer.Draw(pose.Cameras[0], raw);
                    rgba = Flip(raw, width, height);
                }
                else
                {
                    var tiles = new List<byte[]>();
                    var sizes = new List<(int Width, int Height)>();
                    for (var c = 0; c < pose.Cameras.Length; c++)
                    {
                        renderer.SetParticles(pose.Particles);
                        renderer.Draw(pose.Cameras[c] with { Aspect = width / (double)height }, raw);
                        tiles.Add(Flip(raw, width, height));
                        sizes.Add((width, height));
                    }

                    rgba = StageProgramResolver.Composite(tiles, sizes, width, height, pose.Layout ?? StageProgramResolver.Single);
                }

                encoder.Write(rgba);
                if (i == 0 || i + 1 == poses.Count || i % fps == 0)
                    WritePng(Path.Combine(stills, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"t{pose.Time:00.00}.png")), rgba, width, height);
            }
        }
        finally
        {
            renderer?.Dispose();
        }

        encoder.Finish();
    }

    static CadCyclesResources PrepareWorld(
        IReadOnlyList<ModelCapture> models,
        Dictionary<string, CadCyclesResources> local)
    {
        var parts = new CadCyclesResources[models.Count];
        for (var i = 0; i < models.Count; i++)
        {
            var model = models[i];
            var key = model.Path + "|" + Fingerprint(model.States);
            if (!local.TryGetValue(key, out var resources))
            {
                resources = OpenLocal(model);
                local[key] = resources;
            }

            parts[i] = resources.Transform(model.World);
        }

        return CadCyclesResources.Combine(parts);
    }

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

    static CadGpuRenderer OpenRenderer(
        CadCyclesResources prepared,
        int width,
        int height,
        string? skybox)
    {
        var renderer = new CadGpuRenderer(
            prepared,
            prepared.Lights,
            Path.GetTempPath(),
            width,
            height,
            volumes: null,
            scale: width <= 1920 ? 2 : 1);
        ApplySkybox(renderer, skybox);
        return renderer;
    }

    static void ApplySkybox(CadGpuRenderer renderer, string? skybox)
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

        const int width = 2048;
        const int height = 1024;
        renderer.SetSkybox(width, height, StageSkybox.CreateSpace(width, height));
    }

    static byte[] Flip(byte[] raw, int width, int height)
    {
        var flipped = new byte[raw.Length];
        var stride = width * 4;
        for (var y = 0; y < height; y++)
            Buffer.BlockCopy(raw, y * stride, flipped, (height - 1 - y) * stride, stride);
        return flipped;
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
        string Path,
        string Folder,
        Dictionary<string, float>? States,
        Matrix4x4 World,
        string Key);

    readonly record struct FramePose(
        float Time,
        CadRenderView[] Cameras,
        string? Layout,
        ModelCapture[] Models,
        string Fingerprint,
        string StateFingerprint,
        CadGlowParticle[] Particles);
}
