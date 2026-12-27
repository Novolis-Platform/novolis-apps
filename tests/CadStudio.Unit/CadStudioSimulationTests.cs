using Novolis.Cad.Primitives;

namespace CadStudio.Unit;

public sealed class CadStudioSimulationTests
{
    [Test]
    public async Task Check_ReportsOverlappingSolidsFromGeometryValidation()
    {
        var document = new CadDocument { Name = "Plate" };
        document.Entities.Add(new CadEntity
        {
            Kind = "box",
            Name = "Left",
            Center = [0f, 0.01f, 0f],
            HalfExtents = [0.01f, 0.01f, 0.01f],
        });
        document.Entities.Add(new CadEntity
        {
            Kind = "box",
            Name = "Right",
            Center = [0.01f, 0.01f, 0f],
            HalfExtents = [0.01f, 0.01f, 0.01f],
        });

        var findings = CadStudioSimulation.Check(document, documentPath: null);
        await Assert.That(findings.Any(f => f.Message.Contains("intersects", StringComparison.Ordinal))).IsTrue();
        await Assert.That(findings.Any(f => f.Message.Contains("hatch", StringComparison.OrdinalIgnoreCase))).IsFalse();
        await Assert.That(findings.Any(f => f.Message.Contains("collar", StringComparison.OrdinalIgnoreCase))).IsFalse();
        await Assert.That(findings.Any(f => f.Message.Contains("hull", StringComparison.OrdinalIgnoreCase))).IsFalse();
    }

    [Test]
    public async Task Check_DoesNotInventCraftRulesForABlankDocument()
    {
        var findings = CadStudioSimulation.Check(new CadDocument { Name = "Blank" }, documentPath: null);
        await Assert.That(findings.Count).IsEqualTo(1);
        await Assert.That(findings[0].Severity).IsEqualTo("pass");
    }
}
