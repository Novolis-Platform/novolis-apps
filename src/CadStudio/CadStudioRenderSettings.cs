using System.Text.Json;
using System.Text.Json.Serialization;
using Novolis.Cad.Rendering;

namespace CadStudio;

/// <summary>Persisted Current view and still quality for Raylib, Cycles, and path tracers.</summary>
internal sealed class CadStudioRenderSettings
{
    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    public string Engine { get; set; } = "raylib";
    public string Preset { get; set; } = "hero";
    public int Width { get; set; } = 3840;
    public int Height { get; set; } = 2160;
    public int Samples { get; set; } = 128;
    public int Bounces { get; set; } = 8;
    public double NoiseThreshold { get; set; } = 0.015;
    public string Device { get; set; } = "auto";
    public bool GpuDenoise { get; set; } = true;
    public int PathTraceSamples { get; set; } = 48;
    public int RaylibScale { get; set; } = 1;

    public static string DefaultPath =>
        Path.Combine(CadStudioDataMigration.DefaultRoot, "render-settings.json");

    public static CadStudioRenderSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<CadStudioRenderSettings>(File.ReadAllText(path), Json);
                if (loaded is not null)
                {
                    loaded.Normalize();
                    return loaded;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
        }

        var settings = new CadStudioRenderSettings();
        settings.ApplyPreset("hero");
        settings.Engine = "raylib";
        return settings;
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        Normalize();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
    }

    public void ApplyPreset(string preset)
    {
        Preset = NormalizePreset(preset);
        var options = RenderOptions.For(ParsePreset(Preset));
        Width = options.Width;
        Height = options.Height;
        Samples = options.Samples;
        Bounces = options.Bounces;
        NoiseThreshold = options.NoiseThreshold;
        GpuDenoise = options.GpuDenoise;
        PathTraceSamples = PathTraceSamplesFor(ParsePreset(Preset));
        RaylibScale = Width <= 1920 ? 2 : 1;
    }

    public static int PathTraceSamplesFor(RenderPreset preset) => preset switch
    {
        RenderPreset.Preview => 8,
        RenderPreset.Interactive => 16,
        RenderPreset.Standard => 32,
        RenderPreset.Cinematic => 48,
        _ => 64,
    };

    public void Normalize()
    {
        Engine = NormalizeEngine(Engine);
        Preset = NormalizePreset(Preset);
        Device = NormalizeDevice(Device);
        Width = Math.Clamp(Width, 64, 7680);
        Height = Math.Clamp(Height, 64, 4320);
        Samples = Math.Clamp(Samples, 1, 4096);
        Bounces = Math.Clamp(Bounces, 1, 32);
        PathTraceSamples = Math.Clamp(PathTraceSamples, 1, 1024);
        RaylibScale = Width <= 1920 ? 2 : 1;
        if (!double.IsFinite(NoiseThreshold))
            NoiseThreshold = 0.04;
        NoiseThreshold = Math.Clamp(NoiseThreshold, 0, 1);
    }

    public (int Width, int Height) CurrentViewSize(double viewportAspect)
    {
        Normalize();
        var aspect = double.IsFinite(viewportAspect) && viewportAspect > 0.1 ? viewportAspect : Width / (double)Height;
        var height = Height;
        var width = Math.Max(64, (int)Math.Round(height * aspect));
        return (width, height);
    }

    public RenderOptions ToCyclesOptions(int? width = null, int? height = null)
    {
        Normalize();
        return new RenderOptions(width ?? Width, height ?? Height, Samples)
        {
            Device = ParseDevice(Device),
            Bounces = Bounces,
            NoiseThreshold = NoiseThreshold,
            GpuDenoise = GpuDenoise,
        };
    }

    public static readonly string[] EngineLabels =
    [
        "Raylib",
        "Cycles",
        "CPU ray tracer",
        "ILGPU ray tracer",
        "Vulkan",
    ];

    public static string EngineLabel(string? engine) =>
        NormalizeEngine(engine) switch
        {
            "cycles" => "Cycles",
            "cpu" => "CPU ray tracer",
            "ilgpu" => "ILGPU ray tracer",
            "vulkan" => "Vulkan",
            _ => "Raylib",
        };

    public static bool IsPathTrace(string? engine) =>
        NormalizeEngine(engine) is "cpu" or "ilgpu" or "vulkan";

    public static string NormalizeEngine(string? engine) =>
        (engine ?? "").Trim().ToLowerInvariant() switch
        {
            "cycles" => "cycles",
            "cpu" or "cpu ray tracer" => "cpu",
            "ilgpu" or "ilgpu ray tracer" => "ilgpu",
            "vulkan" => "vulkan",
            _ => "raylib",
        };

    public static string NormalizePreset(string? preset) =>
        (preset ?? "").Trim().ToLowerInvariant() switch
        {
            "preview" => "preview",
            "interactive" => "interactive",
            "standard" => "standard",
            "cinematic" => "cinematic",
            _ => "hero",
        };

    public static string NormalizeDevice(string? device) =>
        (device ?? "").Trim().ToLowerInvariant() switch
        {
            "cpu" => "cpu",
            "optix" => "optix",
            "hybrid" => "hybrid",
            _ => "auto",
        };

    public static RenderPreset ParsePreset(string preset) =>
        NormalizePreset(preset) switch
        {
            "preview" => RenderPreset.Preview,
            "interactive" => RenderPreset.Interactive,
            "standard" => RenderPreset.Standard,
            "cinematic" => RenderPreset.Cinematic,
            _ => RenderPreset.Hero,
        };

    public static RenderDevice ParseDevice(string device) =>
        NormalizeDevice(device) switch
        {
            "cpu" => RenderDevice.Cpu,
            "optix" => RenderDevice.Optix,
            "hybrid" => RenderDevice.Hybrid,
            _ => RenderDevice.Auto,
        };
}
