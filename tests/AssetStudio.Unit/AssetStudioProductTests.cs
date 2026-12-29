using AssetStudio;

namespace AssetStudio.Unit;

public sealed class AssetStudioProductTests
{
    [Test]
    public async Task Product_metadata_declares_graphical_profile_and_authoring_modes()
    {
        await Assert.That(AssetStudioProductInfo.ApplicationName)
            .IsEqualTo("Asset Studio");
        await Assert.That(AssetStudioProductInfo.GraphicalProfile)
            .IsEqualTo("Novolis.GraphicalProfile");
        await Assert.That(AssetStudioProductInfo.SupportedAuthoringModes)
            .Contains("Material");
        await Assert.That(AssetStudioProductInfo.SupportedAuthoringModes)
            .Contains("Coating");
        await Assert.That(AssetStudioProductInfo.SupportedAuthoringModes)
            .DoesNotContain("Scene/Assembly");
    }
}
