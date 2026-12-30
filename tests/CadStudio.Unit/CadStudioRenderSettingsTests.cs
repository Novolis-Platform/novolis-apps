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
}
