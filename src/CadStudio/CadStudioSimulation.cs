using Novolis.Cad.Primitives;
using Novolis.Cad.Query;

namespace CadStudio;

/// <summary>Document checks shown in the Simulation view.</summary>
internal static class CadStudioSimulation
{
    public static IReadOnlyList<CadStudioFinding> Check(CadDocument document, string? documentPath)
    {
        ArgumentNullException.ThrowIfNull(document);
        document = CadDocumentFile.Clone(document);
        var findings = new List<CadStudioFinding>();
        CheckCadspec(document, documentPath, findings);
        CheckGeometry(document, findings);
        CheckHiddenSolids(document, findings);
        if (findings.Count == 0)
            findings.Add(new CadStudioFinding("pass", "No validation errors.", null));
        return findings;
    }

    private static void CheckCadspec(CadDocument document, string? documentPath, List<CadStudioFinding> findings)
    {
        if (string.IsNullOrWhiteSpace(documentPath))
            return;
        var specPath = Path.ChangeExtension(documentPath, ".cadspec");
        if (!File.Exists(specPath))
        {
            findings.Add(new CadStudioFinding("info", "No cadspec sidecar next to this document.", null));
            return;
        }

        try
        {
            var report = CadSpec.Check(CadSpec.Load(specPath), document);
            foreach (var finding in report.Findings)
                findings.Add(new CadStudioFinding("error", finding, GuessEntity(finding, document)));
        }
        catch (Exception ex)
        {
            findings.Add(new CadStudioFinding("error", "Cadspec check failed: " + ex.Message, null));
        }
    }

    private static void CheckGeometry(CadDocument document, List<CadStudioFinding> findings)
    {
        var report = CadQuery.Validate(document);
        foreach (var issue in report.Issues)
        {
            var severity = issue.Severity.Equals("warning", StringComparison.OrdinalIgnoreCase)
                ? "warn"
                : "error";
            findings.Add(new CadStudioFinding(severity, issue.Message, issue.Name));
        }
    }

    private static void CheckHiddenSolids(CadDocument document, List<CadStudioFinding> findings)
    {
        foreach (var entity in document.Entities)
        {
            if (entity.Visible)
                continue;
            if (entity.Kind is "sketch" or "camera" or "light" or "material")
                continue;
            findings.Add(new CadStudioFinding(
                "info",
                $"{entity.Name ?? entity.Kind} is hidden.",
                entity.Name));
        }
    }

    private static string? GuessEntity(string finding, CadDocument document)
    {
        foreach (var entity in document.Entities)
        {
            if (string.IsNullOrWhiteSpace(entity.Name))
                continue;
            if (finding.Contains(entity.Name, StringComparison.OrdinalIgnoreCase))
                return entity.Name;
        }

        return null;
    }
}
