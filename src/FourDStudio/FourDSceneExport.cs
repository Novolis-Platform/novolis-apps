using System.Numerics;
using System.Runtime.InteropServices;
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
    public const int Width = 1920;
    public const int Height = 1080;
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
            Dictionary<string, float>? states = null;
            for (var i = 0; i < frames; i++)
            {
                var time = frames == 1 ? 0f : duration * i / (frames - 1);
                host.EvaluateAnimation(time);
                session.Evaluator.InvalidateWorlds();
                poses.Add(CapturePose(session, time));
                if (i == 0 && model.States is { Count: > 0 })
                    states = new Dictionary<string, float>(model.States, StringComparer.OrdinalIgnoreCase);
                if (i == 0 || i + 1 == frames || i % 24 == 0)
                    notice?.Invoke($"Preparing {i + 1}/{frames}…");
            }

            await Task.Run(() => RenderPublication(model, states, poses, path, width, height, fps, notice))
                .ConfigureAwait(true);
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

    static FramePose CapturePose(SceneSessionService session, float time)
    {
        var document = session.Document;
        var frame = StageProgramResolver.Resolve(document, time);
        if (frame.Cameras.Count == 0)
            throw new InvalidOperationException("The scene has no camera to render.");
        var cameras = frame.Cameras.Select(camera => ToView(session, camera)).ToArray();
        return new FramePose(time, cameras, frame.Layout);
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
        Dictionary<string, float>? states,
        IReadOnlyList<FramePose> poses,
        string path,
        int width,
        int height,
        int fps,
        Action<string>? notice)
    {
        var cad = CadDocumentFile.Clone(CadDocumentFile.Open(model.Path));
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
            cameras: [poses[0].Cameras[0]],
            volumes: null,
            namedStills: false);
        var textureFolder = Path.GetDirectoryName(Path.GetFullPath(model.Path)) ?? Path.GetTempPath();
        var stills = Path.Combine(
            Path.GetDirectoryName(Path.GetFullPath(path)) ?? Path.GetTempPath(),
            Path.GetFileNameWithoutExtension(path) + "-frames");
        Directory.CreateDirectory(stills);
        CadStills.Release();
        using var renderer = new CadGpuRenderer(
            prepared.Resources,
            prepared.Lights,
            textureFolder,
            width,
            height,
            prepared.Volumes,
            scale: 2);
        var raw = new byte[checked(width * height * 4)];
        using var encoder = new SceneVideoEncoder(path, width, height, fps);
        for (var i = 0; i < poses.Count; i++)
        {
            notice?.Invoke($"Rendering {i + 1}/{poses.Count} at {width}×{height}…");
            var pose = poses[i];
            byte[] rgba;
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

        encoder.Finish();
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

    readonly record struct FramePose(float Time, CadRenderView[] Cameras, string? Layout);
}
