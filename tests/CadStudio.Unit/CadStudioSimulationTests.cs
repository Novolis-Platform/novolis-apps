using Novolis.Cad.Primitives;

namespace CadStudio.Unit;

public sealed class CadStudioSimulationTests
{
    [Test]
    public async Task Check_ReportsAMissingHatchAndAnUnsealedCollar()
    {
        var document = new CadDocument { Name = "Craft" };
        document.Entities.Add(new CadEntity
        {
            Kind = "mesh",
            Name = "PC collar/PC structural annulus",
            Visible = true,
        });

        var findings = CadStudioSimulation.Check(document, documentPath: null);
        await Assert.That(findings.Any(f => f.Message.Contains("no opening or hatch", StringComparison.Ordinal))).IsTrue();
        await Assert.That(findings.Any(f => f.Message.Contains("no seal or gasket", StringComparison.Ordinal))).IsTrue();
    }
}
