using Novolis.Cad.Primitives;

namespace CadStudio.Unit;

public sealed class CadStudioShipSeedTests
{
    [Test]
    public async Task TryFromDocument_MapsCadAxesToShipLengthBeamAndHeight()
    {
        var document = new CadDocument { Name = "Calypso" };
        document.Entities.Add(new CadEntity
        {
            Kind = "box",
            Name = "Hull",
            Center = [0f, 6.485f, 0f],
            HalfExtents = [13.15f, 6.485f, 34.585f],
        });

        await Assert.That(CadStudioShipSeed.TryFromDocument(document, out var seed)).IsTrue();
        await Assert.That(seed.Name).IsEqualTo("Calypso");
        await Assert.That(seed.BeamM).IsEqualTo(26.3f);
        await Assert.That(seed.HeightM).IsEqualTo(12.97f);
        await Assert.That(seed.LengthM).IsEqualTo(69.17f);
        await Assert.That(seed.DeckCount).IsEqualTo(3);
    }
}
