using Novolis.Modeling;

namespace FourDStudio.Unit;

public sealed class FourDStudioSkyboxTests
{
    [Test]
    public async Task CreateStage_DefaultsToSpaceSkybox()
    {
        var stage = SceneDocument.CreateStage();
        await Assert.That(stage.Environment?.Skybox).IsEqualTo(StageSkybox.Space);
    }

    [Test]
    public async Task EnsureStage_FillsMissingSkybox()
    {
        var stage = SceneDocument.CreateStage();
        stage.Environment!.Skybox = null;
        SceneDocument.EnsureStage(stage);
        await Assert.That(stage.Environment.Skybox).IsEqualTo(StageSkybox.Space);
    }

    [Test]
    public async Task CreateSpace_WritesStarsOnADarkField()
    {
        var pixels = StageSkybox.CreateSpace(256, 128);
        await Assert.That(pixels.Length).IsEqualTo(256 * 128 * 4);
        var bright = 0;
        var dark = 0;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var luma = pixels[i] + pixels[i + 1] + pixels[i + 2];
            if (luma > 180)
                bright++;
            if (luma < 40)
                dark++;
        }

        await Assert.That(bright).IsGreaterThan(20);
        await Assert.That(dark).IsGreaterThan(1000);
    }
}
