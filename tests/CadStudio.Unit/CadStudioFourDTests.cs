using CadStudio;

namespace CadStudio.Unit;

public sealed class CadStudioFourDTests
{
    [Test]
    public async Task CreateStart_LinksCadAndOpensScenesWithoutAConsole()
    {
        var cad = CadStudioFourD.CreateStart(@"D:\apps\FourDStudio.exe", @"D:\ships\hull.cadjson");
        var scene = CadStudioFourD.CreateStart(@"D:\apps\FourDStudio.exe", @"D:\ships\hull.nov3djson");
        await Assert.That(cad.UseShellExecute).IsFalse();
        await Assert.That(cad.CreateNoWindow).IsTrue();
        await Assert.That(cad.ArgumentList[0]).IsEqualTo("--link");
        await Assert.That(scene.ArgumentList[0]).IsEqualTo("--open");
    }

    [Test]
    public async Task AssetStart_OpensARecipeWithoutAConsole()
    {
        var start = CadStudioAsset.CreateStart(@"D:\apps\AssetStudio.exe", "elastomer-black");
        await Assert.That(start.UseShellExecute).IsFalse();
        await Assert.That(start.CreateNoWindow).IsTrue();
        await Assert.That(start.ArgumentList[0]).IsEqualTo("--recipe");
        await Assert.That(start.ArgumentList[1]).IsEqualTo("elastomer-black");
    }
}
