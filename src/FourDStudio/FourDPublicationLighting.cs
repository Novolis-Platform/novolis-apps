using System.Globalization;
using System.Numerics;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Modeling;

namespace FourDStudio;

/// <summary>Bridges authored stage lighting into the CAD publication renderer.</summary>
internal static class FourDPublicationLighting
{
    private const float SunIrradiancePerStageUnit = 3.5f;
    private const float SkyStrengthPerStageUnit = 0.42f;
    private const float WattsPerStageUnit = 60f;

    internal readonly record struct Snapshot(
        CadEnvironment Environment,
        CadAreaLight[] Lights,
        string Fingerprint);

    public static Snapshot Capture(SceneSessionService session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var environment = EnvironmentFor(session.Document.Environment);
        var frozenLights = CaptureStageLights(session);
        return new Snapshot(environment, frozenLights, FingerprintFor(environment, frozenLights));
    }

    private static CadAreaLight[] CaptureStageLights(SceneSessionService session)
    {
        var result = new List<CadAreaLight>();
        foreach (var evaluated in session.Evaluator.Cache.Lights)
        {
            var light = CaptureStageLight(session.Document, evaluated);
            if (light is not null)
                result.Add(light);
        }

        return result.ToArray();
    }

    private static CadAreaLight? CaptureStageLight(
        SceneDocument document,
        EvaluatedNode evaluated)
    {
        if (evaluated.Source is not LightNode light ||
            !light.Enabled ||
            StageFolders.IsUnderModel(document, light) ||
            light.LightKind == LightKind.Infinite)
        {
            return null;
        }

        var watts = Math.Max(0f, light.Intensity) * WattsPerStageUnit;
        if (watts <= 0f)
            return null;

        var direction = Direction(evaluated.WorldMatrix);
        return new CadAreaLight(
            evaluated.WorldPosition,
            evaluated.WorldPosition + direction,
            watts,
            Dimension(light.AreaSize, 0),
            Dimension(light.AreaSize, 1),
            Color(light.Color));
    }

    private static Vector3 Direction(Matrix4x4 world)
    {
        var direction = Vector3.TransformNormal(-Vector3.UnitZ, world);
        return direction.LengthSquared() <= 1e-8f
            ? -Vector3.UnitY
            : Vector3.Normalize(direction);
    }

    public static CadCyclesResources ApplyEnvironment(CadCyclesResources resources, Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(resources);
        return resources.WithEnvironment(snapshot.Environment);
    }

    public static CadAreaLight[] MergeLights(CadCyclesResources resources, Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(resources);
        return snapshot.Lights.Length == 0
            ? resources.Lights.ToArray()
            : [.. resources.Lights, .. snapshot.Lights];
    }

    private static CadEnvironment EnvironmentFor(StageEnvironment? environment)
    {
        environment ??= new StageEnvironment();
        return new CadEnvironment
        {
            SunDirection = Vector(environment.SunDirection, [0.42f, 0.78f, -0.46f]),
            SunIrradiance = Math.Max(0f, environment.SunIntensity) * SunIrradiancePerStageUnit,
            SkyColor = Vector(environment.SkyColor, [0.46f, 0.58f, 0.74f]),
            SkyStrength = Math.Max(0f, environment.AmbientIntensity) * SkyStrengthPerStageUnit,
        };
    }

    private static float Dimension(float[]? size, int index) =>
        size is { Length: > 1 }
            ? Math.Max(0.01f, size[index])
            : 1f;

    private static Vector3 Color(float[]? color)
    {
        var channels = Vector(color, [1f, 1f, 1f]);
        return new Vector3(
            Math.Clamp(channels[0], 0f, 1f),
            Math.Clamp(channels[1], 0f, 1f),
            Math.Clamp(channels[2], 0f, 1f));
    }

    private static float[] Vector(float[]? source, float[] fallback) =>
        source is { Length: >= 3 }
            ? [source[0], source[1], source[2]]
            : [fallback[0], fallback[1], fallback[2]];

    private static string FingerprintFor(CadEnvironment environment, IReadOnlyList<CadAreaLight> lights)
    {
        var values = new List<string>
        {
            string.Create(
                CultureInfo.InvariantCulture,
                $"{environment.SunDirection[0]:0.####},{environment.SunDirection[1]:0.####},{environment.SunDirection[2]:0.####};" +
                $"{environment.SunIrradiance:0.####};{environment.SkyColor[0]:0.####},{environment.SkyColor[1]:0.####},{environment.SkyColor[2]:0.####};" +
                $"{environment.SkyStrength:0.####}"),
        };
        foreach (var light in lights)
        {
            values.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"{light.Eye.X:0.####},{light.Eye.Y:0.####},{light.Eye.Z:0.####};" +
                $"{light.Target.X:0.####},{light.Target.Y:0.####},{light.Target.Z:0.####};" +
                $"{light.Watts:0.####};{light.Width:0.####},{light.Height:0.####};" +
                $"{light.Tint.X:0.####},{light.Tint.Y:0.####},{light.Tint.Z:0.####}"));
        }

        return string.Join("|", values);
    }
}
