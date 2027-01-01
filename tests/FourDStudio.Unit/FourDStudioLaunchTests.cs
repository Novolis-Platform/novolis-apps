using FourDStudio;

namespace FourDStudio.Unit;

public sealed class FourDStudioLaunchTests
{
    [Test]
    public async Task Parse_LinksCadAndOpensScenes()
    {
        var link = FourDStudioLaunch.Parse(["--link", @"D:\ships\hull.cadjson"]);
        var open = FourDStudioLaunch.Parse(["--open", @"D:\ships\dock.stage.json"]);
        var bareCad = FourDStudioLaunch.Parse([@"D:\ships\hull.cadjson"]);
        await Assert.That(link.Kind).IsEqualTo(FourDStudioLaunchKind.LinkCad);
        await Assert.That(open.Kind).IsEqualTo(FourDStudioLaunchKind.OpenScene);
        await Assert.That(bareCad.Kind).IsEqualTo(FourDStudioLaunchKind.LinkCad);
        await Assert.That(FourDStudioLaunch.Parse(["--smoke"]).Kind).IsEqualTo(FourDStudioLaunchKind.None);
    }
}
