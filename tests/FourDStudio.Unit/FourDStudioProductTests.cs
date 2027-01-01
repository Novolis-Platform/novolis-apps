using FourDStudio;

namespace FourDStudio.Unit;

public sealed class FourDStudioProductTests
{
    [Test]
    public async Task Product_metadata_declares_graphical_profile_and_scene_document()
    {
        await Assert.That(FourDStudioProductInfo.ApplicationName).IsEqualTo("Novolis 4D Studio");
        await Assert.That(FourDStudioProductInfo.GraphicalProfile).IsEqualTo("Novolis.GraphicalProfile");
        await Assert.That(FourDStudioProductInfo.Document).IsEqualTo(".stage.json");
        await Assert.That(FourDStudioProductInfo.IsStageFile(@"D:\ships\dock.stage.json")).IsTrue();
        await Assert.That(FourDStudioProductInfo.IsStageFile(@"D:\ships\dock.stagejson")).IsTrue();
    }

    [Test]
    public async Task SmokeRunner_ExitsZero()
    {
        await Assert.That(SmokeRunner.Run()).IsEqualTo(0);
    }

    [Test]
    public async Task SharedRenderer_UsesStudioSettings()
    {
        var settings = new Novolis.Avalonia.Render.StudioRenderSettings();
        settings.ApplyPreset("preview");
        await Assert.That(settings.Width).IsEqualTo(768);
        await Assert.That(settings.Format).IsEqualTo("png");
        await Assert.That(Novolis.Avalonia.Render.StudioRenderIds.FourD.Viewer).IsEqualTo("fourd.render.viewer");
    }
}
