using System.Numerics;
using Novolis.Cad.Query;

namespace CadStudio.Unit;

public sealed class CadStudioRenderSettingsTests
{
    [Test]
    public async Task HeroPreset_SetsFourKCyclesQuality()
    {
        var settings = new CadStudioRenderSettings();
        settings.ApplyPreset("hero");
        await Assert.That(settings.Width).IsEqualTo(3840);
        await Assert.That(settings.Height).IsEqualTo(2160);
        await Assert.That(settings.Samples).IsEqualTo(128);
        await Assert.That(settings.Bounces).IsEqualTo(8);
        var size = settings.CurrentViewSize(1100.0 / 720.0);
        await Assert.That(size.Height).IsEqualTo(2160);
        await Assert.That(size.Width).IsEqualTo(3300);
    }

    [Test]
    public async Task SaveAndLoad_RoundTripsCyclesEngine()
    {
        var path = Path.Combine(Path.GetTempPath(), "cadstudio-render-settings-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var settings = new CadStudioRenderSettings { Engine = "cycles" };
            settings.ApplyPreset("preview");
            settings.Engine = "cycles";
            settings.Device = "optix";
            settings.Save(path);

            var loaded = CadStudioRenderSettings.Load(path);
            await Assert.That(loaded.Engine).IsEqualTo("cycles");
            await Assert.That(loaded.Preset).IsEqualTo("preview");
            await Assert.That(loaded.Width).IsEqualTo(768);
            await Assert.That(loaded.Height).IsEqualTo(432);
            await Assert.That(loaded.Samples).IsEqualTo(6);
            await Assert.That(loaded.Device).IsEqualTo("optix");
            await Assert.That(CadStudioRenderSettings.NormalizeEngine("ILGPU ray tracer")).IsEqualTo("ilgpu");
            await Assert.That(CadStudioRenderSettings.EngineLabel("cpu")).IsEqualTo("CPU ray tracer");
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Test]
    public async Task CurrentViewCamera_MatchesDraft3DVerticalFov()
    {
        var aspect = 1100f / 720f;
        var camera = CadStudioCapture.CurrentViewCamera(
            new Vector3(10, 8, 12),
            new Vector3(0, 4, 0),
            50f,
            aspect,
            [
                new CadTourSolid(
                    [new Vector3(-1, 0, -1), new Vector3(1, 0, -1), new Vector3(0, 2, 1)],
                    [0, 1, 2],
                    Vector3.Zero,
                    Vector3.One,
                    Vector3.One,
                    "box",
                    Guid.NewGuid()),
            ]);
        var halfVertical = Math.Tan(50.0 * Math.PI / 360.0);
        var expectedLens = 18.0 / (halfVertical * aspect);
        await Assert.That(camera.LensMm).IsEqualTo(expectedLens).Within(1e-4);
        await Assert.That(camera.Eye).IsEqualTo(new Vector3(10, 8, 12));
        await Assert.That(camera.Target).IsEqualTo(new Vector3(0, 4, 0));
    }
}
