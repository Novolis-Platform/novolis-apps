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

    [Test]
    public async Task Check_ReportsEnvelopeAndSummarizesManyHiddenSolids()
    {
        var document = new CadDocument { Name = "Hidden" };
        document.Entities.Add(new CadEntity
        {
            Kind = "box",
            Name = "Deck",
            Center = [0f, 0.05f, 0f],
            HalfExtents = [2f, 0.05f, 3f],
        });
        for (var i = 0; i < 13; i++)
        {
            document.Entities.Add(new CadEntity
            {
                Kind = "box",
                Name = "Hidden" + i,
                Visible = false,
                Center = [i * 0.2f, 0.2f, 0f],
                HalfExtents = [0.05f, 0.05f, 0.05f],
            });
        }

        var findings = CadStudioSimulation.Check(document, documentPath: null);
        await Assert.That(findings.Any(f => f.Message.Contains("Envelope", StringComparison.Ordinal))).IsTrue();
        await Assert.That(findings.Any(f => f.Message.Contains("13 solids are hidden", StringComparison.Ordinal))).IsTrue();
        await Assert.That(findings.Count(f => f.Message.Contains("is hidden", StringComparison.Ordinal))).IsEqualTo(0);
    }

    [Test]
    public async Task Check_SkipsPairwiseValidateOnALargeDocument()
    {
        var document = new CadDocument { Name = "Large" };
        for (var i = 0; i < 601; i++)
        {
            document.Entities.Add(new CadEntity
            {
                Kind = "box",
                Name = "Part" + i,
                Center = [i * 0.2f, 0.05f, 0f],
                HalfExtents = [0.04f, 0.04f, 0.04f],
            });
        }

        var findings = CadStudioSimulation.Check(document, documentPath: null);
        await Assert.That(findings.Any(f => f.Message.Contains("Isolate a space", StringComparison.Ordinal))).IsTrue();
        await Assert.That(findings.Any(f => f.Message.Contains("intersects", StringComparison.Ordinal))).IsFalse();
        await Assert.That(CadStudioSimulation.Summary(findings)).Contains("Checks incomplete");
    }

    [Test]
    public async Task Check_ScreensNamedLeavesAtCabinPressure()
    {
        var document = new CadDocument { Name = "Lock" };
        document.Entities.Add(new CadEntity
        {
            Kind = "box",
            Name = "Airlock leaf",
            Center = [0f, 0.95f, 0f],
            HalfExtents = [0.5f, 0.95f, 0.012f],
        });

        var findings = CadStudioSimulation.Check(document, documentPath: null);
        await Assert.That(findings.Any(f => f.Message.Contains("plate screen", StringComparison.Ordinal))).IsTrue();
        await Assert.That(findings.Any(f => f.EntityName == "Airlock leaf")).IsTrue();
    }

    [Test]
    public async Task Check_ReportsANamedLeafSeatGap()
    {
        var document = new CadDocument { Name = "Lock" };
        document.Entities.Add(new CadEntity
        {
            Kind = "box",
            Name = "Airlock leaf",
            Center = [0f, 0.95f, 0f],
            HalfExtents = [0.5f, 0.95f, 0.012f],
        });
        document.Entities.Add(new CadEntity
        {
            Kind = "box",
            Name = "Airlock seat",
            Center = [0f, 0.95f, 0.04f],
            HalfExtents = [0.52f, 0.97f, 0.012f],
        });

        var findings = CadStudioSimulation.Check(document, documentPath: null);
        await Assert.That(findings.Any(f => f.Message.Contains("gap", StringComparison.OrdinalIgnoreCase))).IsTrue();
        await Assert.That(findings.Any(f => f.EntityName == "Airlock leaf")).IsTrue();
    }
}
