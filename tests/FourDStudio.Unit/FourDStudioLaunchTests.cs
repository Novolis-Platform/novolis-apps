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

    [Test]
    public async Task Parse_JoinsASpacedOpenPath()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Novolis 4D Studio");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "dock.stage.json");
        await File.WriteAllTextAsync(path, "{}");
        try
        {
            var split = path.Split(' ');
            var open = FourDStudioLaunch.Parse(["--open", .. split]);
            await Assert.That(open.Kind).IsEqualTo(FourDStudioLaunchKind.OpenScene);
            await Assert.That(open.Path).IsEqualTo(path);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
