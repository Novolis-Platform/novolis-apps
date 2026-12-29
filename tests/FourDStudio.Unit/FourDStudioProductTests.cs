using FourDStudio;

namespace FourDStudio.Unit;

public sealed class FourDStudioProductTests
{
    [Test]
    public async Task Product_metadata_declares_graphical_profile_and_scene_document()
    {
        await Assert.That(FourDStudioProductInfo.ApplicationName).IsEqualTo("Novolis 4D Studio");
        await Assert.That(FourDStudioProductInfo.GraphicalProfile).IsEqualTo("Novolis.GraphicalProfile");
        await Assert.That(FourDStudioProductInfo.Document).IsEqualTo(".nov3djson");
    }

    [Test]
    public async Task SmokeRunner_ExitsZero()
    {
        await Assert.That(SmokeRunner.Run()).IsEqualTo(0);
    }
}
