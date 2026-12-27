using Novolis.Cad.Primitives;
using Novolis.Cad.Query;

namespace CadStudio;

/// <summary>Document checks shown in the Simulation view.</summary>
internal static class CadStudioSimulation
{
    public static IReadOnlyList<CadStudioFinding> Check(CadDocument document, string? documentPath)
    {
        ArgumentNullException.ThrowIfNull(document);
        var findings = new List<CadStudioFinding>();
        CheckCadspec(document, documentPath, findings);
        CheckOpenings(document, findings);
        CheckGlass(document, findings);
        CheckCollarSeal(document, findings);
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

    private static void CheckOpenings(CadDocument document, List<CadStudioFinding> findings)
    {
        var openings = document.Entities
            .Where(e => e.Kind.Equals("opening", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (openings.Length == 0)
        {
            findings.Add(new CadStudioFinding("error", "The document has no opening or hatch.", null));
            return;
        }

        foreach (var opening in openings)
        {
            var name = opening.Name ?? "opening";
            if (opening.Leaves is not { Count: > 0 })
            {
                findings.Add(new CadStudioFinding("error", $"{name} has no swinging leaf.", name));
                continue;
            }

            if (!opening.Visible)
                findings.Add(new CadStudioFinding("warn", $"{name} is hidden, so the hatch will not read in the views.", name));

            var face = opening.Leaves[0].Face;
            if (opening.OpeningType is "hatch"
                && !string.Equals(face, "in", StringComparison.OrdinalIgnoreCase))
                findings.Add(new CadStudioFinding("error", $"{name} swings outward. A sealable pressure hatch must swing inward.", name));
        }
    }

    private static void CheckGlass(CadDocument document, List<CadStudioFinding> findings)
    {
        foreach (var entity in document.Entities)
        {
            if (!entity.Visible)
                continue;
            if (!string.Equals(entity.Material, "Glass", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!TrySpan(entity, out var span))
                continue;
            var large = new[] { span.X, span.Y, span.Z }.Count(v => v > 0.45f);
            if (large >= 2 && (entity.Name?.Contains("window", StringComparison.OrdinalIgnoreCase) != true)
                && (entity.Name?.Contains("pane", StringComparison.OrdinalIgnoreCase) != true))
            {
                findings.Add(new CadStudioFinding(
                    "error",
                    $"{entity.Name ?? entity.Kind} is glass across a whole panel. Windows belong inset in a hull panel.",
                    entity.Name));
            }
        }
    }

    private static void CheckCollarSeal(CadDocument document, List<CadStudioFinding> findings)
    {
        var collar = document.Entities.FirstOrDefault(e =>
            e.Visible
            && e.Name is not null
            && e.Name.Contains("collar", StringComparison.OrdinalIgnoreCase)
            && e.Name.Contains("annulus", StringComparison.OrdinalIgnoreCase));
        if (collar is null)
            return;

        var seal = document.Entities.Any(e =>
            e.Visible
            && e.Name is not null
            && (e.Name.Contains("seal", StringComparison.OrdinalIgnoreCase)
                || e.Name.Contains("gasket", StringComparison.OrdinalIgnoreCase)
                || e.Name.Contains("collar housing", StringComparison.OrdinalIgnoreCase)));
        if (!seal)
            findings.Add(new CadStudioFinding(
                "error",
                "The docking collar has no seal or gasket against the craft.",
                collar.Name));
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

    private static bool TrySpan(CadEntity entity, out System.Numerics.Vector3 span)
    {
        span = default;
        var any = false;
        var min = new System.Numerics.Vector3(float.MaxValue);
        var max = new System.Numerics.Vector3(float.MinValue);
        foreach (var point in CadVec.EnumerateWorldPoints(entity))
        {
            any = true;
            min = System.Numerics.Vector3.Min(min, point);
            max = System.Numerics.Vector3.Max(max, point);
        }

        if (!any)
            return false;
        span = max - min;
        return true;
    }
}
