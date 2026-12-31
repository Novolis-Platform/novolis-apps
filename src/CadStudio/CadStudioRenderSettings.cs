using Novolis.Avalonia.Render;
using Novolis.Cad.Rendering;

namespace CadStudio;

/// <summary>CAD Studio render settings backed by the shared studio renderer.</summary>
internal sealed class CadStudioRenderSettings : StudioRenderSettings
{
    public float CameraFov { get; set; } = 50f;

    public float EyeHeight { get; set; } = 1.8f;

    public static string DefaultPath =>
        Path.Combine(CadStudioDataMigration.DefaultRoot, "render-settings.json");

    public static new CadStudioRenderSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (File.Exists(path))
            {
                var loaded = System.Text.Json.JsonSerializer.Deserialize<CadStudioRenderSettings>(
                    File.ReadAllText(path),
                    new System.Text.Json.JsonSerializerOptions
                    {
                        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
                        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
                    });
                if (loaded is not null)
                {
                    loaded.Normalize();
                    if (loaded.CameraFov < 1f)
                        loaded.CameraFov = 50f;
                    if (loaded.EyeHeight < 0.1f)
                        loaded.EyeHeight = 1.8f;
                    return loaded;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
        }

        var settings = new CadStudioRenderSettings();
        settings.ApplyPreset("hero");
        settings.Engine = "raylib";
        return settings;
    }

    public new void Save(string? path = null)
    {
        path ??= DefaultPath;
        Normalize();
        CameraFov = Math.Clamp(CameraFov, 20f, 100f);
        EyeHeight = Math.Clamp(EyeHeight, 0.8f, 3f);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(this, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
            Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
        }));
    }

    public RenderOptions ToCyclesOptions(int? width = null, int? height = null)
    {
        Normalize();
        return new RenderOptions(width ?? Width, height ?? Height, EffectiveSamples)
        {
            Device = ParseDevice(Device),
            Bounces = Bounces,
            NoiseThreshold = NoiseThreshold,
            GpuDenoise = GpuDenoise,
        };
    }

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
