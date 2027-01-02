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
    public const int Fps = 24;

    public static async Task<string> ExportAsync(
        FourDStudioSession host,
        string path,
        int fps = Fps,
        Action<string>? notice = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        fps = Math.Max(Fps, fps);
        var width = Width;
        var height = Height;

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
            var model = session.Document.Models is { Count: 1 } models ? models[0] : null;
            if (model is null || string.IsNullOrWhiteSpace(model.Path) || !File.Exists(model.Path))
                throw new InvalidOperationException("Publication export needs one linked CAD model.");

            var poses = new List<FramePose>(frames);
            var log = path + ".export.log";
            File.WriteAllText(log, $"prepare {frames} frames{Environment.NewLine}");
            for (var i = 0; i < frames; i++)
            {
                var time = frames == 1 ? 0f : duration * i / (frames - 1);
                host.EvaluateAnimation(time, refreshModels: false, present: false);
                session.Evaluator.InvalidateWorlds();
                poses.Add(CapturePose(session, time, model));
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
            await Task.Run(() => RenderPublication(model, poses, path, width, height, fps, notice, log, skybox))
                .ConfigureAwait(true);
            File.AppendAllText(log, $"done {path}{Environment.NewLine}");
            return path;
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

    static FramePose CapturePose(SceneSessionService session, float time, StageModel model)
    {
        var document = session.Document;
        var frame = StageProgramResolver.Resolve(document, time);
        if (frame.Cameras.Count == 0)
            throw new InvalidOperationException("The scene has no camera to render.");
        var cameras = frame.Cameras.Select(camera => ToView(session, camera)).ToArray();
        var states = model.States is { Count: > 0 }
            ? Quantize(model.States)
            : null;
        var particles = CaptureParticles(session, model);
        return new FramePose(time, cameras, frame.Layout, states, Fingerprint(states), particles);
    }

    static CadGlowParticle[] CaptureParticles(SceneSessionService session, StageModel model)
    {
        var particles = new List<SceneParticle>();
        SceneParticleField.Evaluate(session.Document, session.Evaluator.Worlds, session.CurrentTime, particles);
        if (particles.Count == 0)
            return [];

        Matrix4x4? inverse = null;
        if (session.Document.Find(model.GroupId) is { } group
            && Matrix4x4.Invert(WorldOf(session.Document, group), out var worldInverse))
            inverse = worldInverse;

        var glow = new CadGlowParticle[particles.Count];
        for (var i = 0; i < particles.Count; i++)
        {
            var particle = particles[i];
            var position = inverse is { } matrix
                ? Vector3.Transform(particle.Position, matrix)
                : particle.Position;
            glow[i] = new CadGlowParticle(position, particle.Size, particle.Color, particle.Alpha);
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

    static CadRenderView ToView(SceneSessionService session, CameraNode camera)
    {
        var document = session.Document;
        var evaluated = session.Evaluator.Cache.Cameras.FirstOrDefault(node => node.Source.Id == camera.Id);
        var eye = evaluated?.WorldPosition
            ?? new Vector3(camera.Transform.Position[0], camera.Transform.Position[1], camera.Transform.Position[2]);
        var target = new Vector3(camera.Target[0], camera.Target[1], camera.Target[2]);
        if (document.Models is { Count: 1 } models
            && document.Find(models[0].GroupId) is { } group
            && Matrix4x4.Invert(WorldOf(document, group), out var inverse))
        {
            eye = Vector3.Transform(eye, inverse);
            target = Vector3.Transform(target, inverse);
        }

        return new CadRenderView(camera.Name ?? "camera", eye, target, 35)
        {
            FovDeg = camera.FovDeg > 1 ? camera.FovDeg : 45,
            Aspect = Width / (double)Height,
        };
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
        StageModel model,
        IReadOnlyList<FramePose> poses,
        string path,
        int width,
        int height,
        int fps,
        Action<string>? notice,
        string log,
        string? skybox)
    {
        var textureFolder = Path.GetDirectoryName(Path.GetFullPath(model.Path)) ?? Path.GetTempPath();
        var stills = Path.Combine(
            Path.GetDirectoryName(Path.GetFullPath(path)) ?? Path.GetTempPath(),
            Path.GetFileNameWithoutExtension(path) + "-frames");
        Directory.CreateDirectory(stills);
        CadStills.Release();
        CadGpuRenderer? renderer = null;
        var fingerprint = "\0";
        var raw = new byte[checked(width * height * 4)];
        using var encoder = new SceneVideoEncoder(path, width, height, fps);
        try
        {
            for (var i = 0; i < poses.Count; i++)
            {
                var pose = poses[i];
                if (renderer is null || !string.Equals(fingerprint, pose.Fingerprint, StringComparison.Ordinal))
                {
                    notice?.Invoke($"Reloading model states for frame {i + 1}/{poses.Count}…");
                    File.AppendAllText(log, $"reload {i + 1}/{poses.Count} {pose.Fingerprint}{Environment.NewLine}");
                    renderer?.Dispose();
                    renderer = OpenRenderer(model, pose.States, pose.Cameras[0], textureFolder, width, height, skybox);
                    File.AppendAllText(log, $"ready {i + 1}/{poses.Count} skybox {skybox ?? StageSkybox.Space}{Environment.NewLine}");
                    fingerprint = pose.Fingerprint;
                }

                notice?.Invoke($"Rendering {i + 1}/{poses.Count} at {width}×{height}…");
                if (i == 0 || i + 1 == poses.Count || i % fps == 0)
                    File.AppendAllText(log, $"render {i + 1}/{poses.Count}{Environment.NewLine}");
                byte[] rgba;
                renderer.SetParticles(pose.Particles);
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

    static CadGpuRenderer OpenRenderer(
        StageModel model,
        IReadOnlyDictionary<string, float>? states,
        CadRenderView camera,
        string textureFolder,
        int width,
        int height,
        string? skybox)
    {
        var cad = CadDocumentFile.Open(model.Path);
        CadMaterialLibrary.BindFromFile(cad, model.Path);
        CadLayersSidecar.BindFromFile(cad, model.Path);
        CadClassificationAxes.ConfigureShip(cad);
        CadDoors.EnsureLeaves(cad);
        if (states is { Count: > 0 })
            CadStates.SetMany(cad, states);

        var prepared = CadRaylib.Prepare(
            cad,
            solidId: null,
            classification: null,
            solidIds: null,
            views: null,
            cameras: [camera],
            volumes: null,
            namedStills: false);
        var renderer = new CadGpuRenderer(
            prepared.Resources,
            prepared.Lights,
            textureFolder,
            width,
            height,
            prepared.Volumes,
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

    readonly record struct FramePose(
        float Time,
        CadRenderView[] Cameras,
        string? Layout,
        Dictionary<string, float>? States,
        string Fingerprint,
        CadGlowParticle[] Particles);
}
