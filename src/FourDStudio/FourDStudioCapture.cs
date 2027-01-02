using System.Numerics;
using Novolis.Avalonia.Modeling;
using Novolis.Avalonia.Render;
using Novolis.Math.Geometry;
using Novolis.Modeling;
using Novolis.Rendering.Backends.Cpu;
using Novolis.Rendering.Backends.Igpu;
using Novolis.Rendering.Backends.Vulkan;
using Novolis.Rendering.Compile;
using Novolis.Rendering.Runtime;
using Novolis.Rendering.Scene;
using SkiaSharp;

namespace FourDStudio;

/// <summary>Scene stills for 4D Studio using the shared renderer settings.</summary>
internal static class FourDStudioCapture
{
    public static void WriteStill(
        SceneDocument document,
        string path,
        Vector3 eye,
        Vector3 target,
        float fieldOfViewDegrees,
        StudioRenderSettings settings,
        int? widthOverride = null,
        int? heightOverride = null)
    {
        settings.Normalize();
        var width = widthOverride ?? settings.Width;
        var height = heightOverride ?? settings.Height;
        var scene = SceneDocumentRenderingBridge.ToScene(document);
        if (scene.Meshes.Count == 0)
            throw new InvalidOperationException("Scene has no drawable mesh.");

        var lights = scene.Lights.ToList();
        if (lights.Count == 0 || settings.AmbientStrength > 0)
            lights.AddRange(AmbientLights(settings));
        var compiled = SceneCompiler.Compile(new Scene(scene.Meshes, lights));
        var camera = CameraSnapshot.LookAt(eye, target, Vector3.UnitY, fieldOfViewDegrees, width / (float)height);
        var pixels = Trace(compiled, camera, settings, width, height);
        WritePng(path, pixels, width, height, settings.TransparentBackground || settings.Alpha);
    }

    public static void WriteSceneStill(
        SceneDocument document,
        string path,
        float time,
        StudioRenderSettings settings,
        int? widthOverride = null,
        int? heightOverride = null)
    {
        settings.Normalize();
        var width = widthOverride ?? settings.Width;
        var height = heightOverride ?? settings.Height;
        var rgba = CaptureSceneRgba(document, time, settings, width, height);
        WritePngBytes(path, rgba, width, height, settings.TransparentBackground || settings.Alpha);
    }

    public static byte[] CaptureSceneRgba(
        SceneDocument document,
        float time,
        StudioRenderSettings settings,
        int width,
        int height)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(settings);
        settings.Normalize();
        width = Math.Max(2, width);
        height = Math.Max(2, height);
        var scene = SceneDocumentRenderingBridge.ToScene(document);
        if (scene.Meshes.Count == 0)
            throw new InvalidOperationException("Scene has no drawable mesh.");

        var lights = scene.Lights.ToList();
        if (lights.Count == 0 || settings.AmbientStrength > 0)
            lights.AddRange(AmbientLights(settings));
        var compiled = SceneCompiler.Compile(new Scene(scene.Meshes, lights));
        var frame = StageProgramResolver.Resolve(document, time);
        if (frame.Cameras.Count == 0)
            throw new InvalidOperationException("The scene has no camera to render.");

        if (frame.Cameras.Count == 1)
        {
            var camera = CameraFromNode(frame.Cameras[0], width, height);
            return ToRgba(Trace(compiled, camera, settings, width, height));
        }

        var tiles = new List<byte[]>();
        var sizes = new List<(int Width, int Height)>();
        var rects = StageProgramResolver.Tiles(width, height, frame.Cameras.Count, frame.Layout);
        for (var i = 0; i < frame.Cameras.Count; i++)
        {
            var tileW = Math.Max(2, rects[i].Width);
            var tileH = Math.Max(2, rects[i].Height);
            var camera = CameraFromNode(frame.Cameras[i], tileW, tileH);
            tiles.Add(ToRgba(Trace(compiled, camera, settings, tileW, tileH)));
            sizes.Add((tileW, tileH));
        }

        return StageProgramResolver.Composite(tiles, sizes, width, height, frame.Layout);
    }

    static CameraSnapshot CameraFromNode(CameraNode node, int width, int height)
    {
        var eye = new Vector3(node.Transform.Position[0], node.Transform.Position[1], node.Transform.Position[2]);
        var target = new Vector3(node.Target[0], node.Target[1], node.Target[2]);
        return CameraSnapshot.LookAt(eye, target, Vector3.UnitY, node.FovDeg, width / (float)Math.Max(1, height));
    }

    static Rgba32[] Trace(CompiledScene compiled, CameraSnapshot camera, StudioRenderSettings settings, int width, int height)
    {
        var engine = StudioRenderSettings.NormalizeEngine(settings.Engine);
        IRayTracingBackend tracer = engine switch
        {
            "vulkan" => new VulkanRayTracingBackend(deterministic: true),
            "ilgpu" => new IlgpuRayTracingBackend(),
            _ => new CpuRayTracingBackend(deterministic: true),
        };
        tracer.ResizeAsync(width, height).GetAwaiter().GetResult();
        tracer.UploadSceneAsync(compiled).GetAwaiter().GetResult();
        for (var sample = 0; sample < settings.EffectivePathTraceSamples; sample++)
            tracer.RenderAsync(camera, sample).GetAwaiter().GetResult();
        if (!tracer.Output.TryGetCpuPixels(out var pixels, out _, out _))
            throw new InvalidOperationException("Path tracer produced no pixels.");
        var copy = pixels.ToArray();
        if (tracer is IDisposable disposable)
            disposable.Dispose();
        return copy;
    }

    static byte[] ToRgba(ReadOnlySpan<Rgba32> pixels)
    {
        var rgba = new byte[pixels.Length * 4];
        for (var i = 0; i < pixels.Length; i++)
        {
            rgba[i * 4] = pixels[i].R;
            rgba[i * 4 + 1] = pixels[i].G;
            rgba[i * 4 + 2] = pixels[i].B;
            rgba[i * 4 + 3] = pixels[i].A;
        }

        return rgba;
    }

    static IEnumerable<LightDefinition> AmbientLights(StudioRenderSettings settings)
    {
        var strength = (float)settings.AmbientStrength * (settings.AmbientOcclusion ? 1f : 0.35f);
        yield return new LightDefinition(
            Novolis.Rendering.Scene.LightKind.Directional,
            Vector3.Normalize(new Vector3(-0.35f, -1f, -0.28f)),
            new Vector3(1f, 0.97f, 0.92f),
            2.2f * strength);
        yield return new LightDefinition(
            Novolis.Rendering.Scene.LightKind.Directional,
            Vector3.Normalize(new Vector3(0.45f, -0.25f, 0.55f)),
            new Vector3(0.55f, 0.62f, 0.78f),
            0.7f * strength);
    }

    static void WritePng(string path, ReadOnlySpan<Rgba32> pixels, int width, int height, bool keepAlpha) =>
        WritePngBytes(path, ToRgba(pixels), width, height, keepAlpha);

    static void WritePngBytes(string path, ReadOnlySpan<byte> rgba, int width, int height, bool keepAlpha)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
        using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = (y * width + x) * 4;
                var alpha = keepAlpha ? rgba[i + 3] : (rgba[i + 3] == 0 ? (byte)255 : rgba[i + 3]);
                bitmap.SetPixel(x, y, new SKColor(rgba[i], rgba[i + 1], rgba[i + 2], alpha));
            }
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        using var stream = File.Create(path);
        data.SaveTo(stream);
    }
}
