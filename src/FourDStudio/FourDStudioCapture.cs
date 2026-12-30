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
        Trace(compiled, camera, settings, width, height, path);
    }

    static void Trace(CompiledScene compiled, CameraSnapshot camera, StudioRenderSettings settings, int width, int height, string path)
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
        if (!tracer.Output.TryGetCpuPixels(out var pixels, out var w, out var h))
            throw new InvalidOperationException("Path tracer produced no pixels.");
        WritePng(path, pixels, w, h, settings.TransparentBackground || settings.Alpha);
        if (tracer is IDisposable disposable)
            disposable.Dispose();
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

    static void WritePng(string path, ReadOnlySpan<Rgba32> pixels, int width, int height, bool keepAlpha)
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
