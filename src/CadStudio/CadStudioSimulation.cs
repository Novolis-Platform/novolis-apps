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
        CheckEnvelope(document, findings);
        CheckMass(document, findings);
        CheckHiddenSolids(document, findings);
        CheckPlateScreening(document, findings);
        CheckHatchGaps(document, findings);
        if (findings.Count == 0)
            findings.Add(new CadStudioFinding("pass", "No validation errors.", null));
        return findings;
    }

    public static string Summary(IReadOnlyList<CadStudioFinding> findings)
    {
        ArgumentNullException.ThrowIfNull(findings);
        var errors = findings.Count(f => f.Severity == "error");
        var warns = findings.Count(f => f.Severity == "warn");
        if (errors > 0 || warns > 0)
            return $"{errors} error(s), {warns} warning(s). Ctrl-click or Shift-click to multi-select.";
        if (findings.Any(f => f.Message.Contains("Isolate a space", StringComparison.Ordinal)))
            return "Checks incomplete. Isolate a space or subgraph to finish geometry validation.";
        return "Checks passed.";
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
        var visibleSolids = 0;
        foreach (var entity in document.Entities)
        {
            if (entity.Visible && entity.Kind is not ("sketch" or "camera" or "light" or "material" or "space"))
                visibleSolids++;
        }

        if (visibleSolids > 600)
        {
            findings.Add(new CadStudioFinding(
                "info",
                "Geometry overlap check skipped on this large document. Isolate a space or subgraph to validate.",
                null));
            return;
        }

        var report = CadQuery.Validate(document);
        foreach (var issue in report.Issues)
        {
            var severity = issue.Severity.Equals("warning", StringComparison.OrdinalIgnoreCase)
                ? "warn"
                : "error";
            findings.Add(new CadStudioFinding(severity, issue.Message, issue.Name));
        }
    }

    private static void CheckEnvelope(CadDocument document, List<CadStudioFinding> findings)
    {
        if (!CadQuery.TryBounds(document, out var bounds))
            return;
        var size = bounds.Size;
        findings.Add(new CadStudioFinding(
            "info",
            $"Envelope {size.X:0.##} × {size.Y:0.##} × {size.Z:0.##} m.",
            null));
    }

    private static void CheckMass(CadDocument document, List<CadStudioFinding> findings)
    {
        if (document.Entities.Count == 0 || document.Entities.Count > 800)
            return;
        try
        {
            var mass = CadQuery.Measure(document);
            findings.Add(new CadStudioFinding(
                "info",
                $"Mass {mass.MassKg:0.#} kg · volume {mass.VolumeM3:0.###} m³.",
                null));
        }
        catch (Exception)
        {
            // Mass is optional when the document has no measurable solids.
        }
    }

    private static void CheckHiddenSolids(CadDocument document, List<CadStudioFinding> findings)
    {
        var hidden = new List<CadEntity>();
        foreach (var entity in document.Entities)
        {
            if (entity.Visible)
                continue;
            if (entity.Kind is "sketch" or "camera" or "light" or "material")
                continue;
            hidden.Add(entity);
        }

        if (hidden.Count == 0)
            return;
        if (hidden.Count > 12)
        {
            findings.Add(new CadStudioFinding("info", $"{hidden.Count} solids are hidden.", null));
            return;
        }

        foreach (var entity in hidden)
        {
            findings.Add(new CadStudioFinding(
                "info",
                $"{entity.Name ?? entity.Kind} is hidden.",
                entity.Name));
        }
    }

    private static void CheckPlateScreening(CadDocument document, List<CadStudioFinding> findings)
    {
        var visibleSolids = 0;
        foreach (var entity in document.Entities)
        {
            if (entity.Visible && entity.Kind is not ("sketch" or "camera" or "light" or "material" or "space"))
                visibleSolids++;
        }

        if (visibleSolids > 600)
            return;

        const float cabinPa = 101_325f;
        const float warnMPa = 250f;
        foreach (var entity in document.Entities)
        {
            if (!entity.Visible || string.IsNullOrWhiteSpace(entity.Name))
                continue;
            if (!IsScreenedPlate(entity.Name))
                continue;
            if (!CadQuery.TryBounds(document, entity, out var bounds))
                continue;
            if (!TryPlateSpans(bounds.Size, out var spanA, out var spanB, out var thickness))
                continue;

            try
            {
                var plate = CadQuery.Plate(spanA, spanB, thickness, cabinPa);
                var severity = plate.MaxStressMPa >= warnMPa ? "warn" : "info";
                findings.Add(new CadStudioFinding(
                    severity,
                    $"{entity.Name} plate screen at 1 atm: {plate.MaxStressMPa:0.#} MPa, deflection {plate.MaxDeflectionM * 1000f:0.##} mm.",
                    entity.Name));
            }
            catch (Exception)
            {
                // Screening stays optional when the measured spans are not a plate.
            }
        }
    }

    private static void CheckHatchGaps(CadDocument document, List<CadStudioFinding> findings)
    {
        var visibleSolids = 0;
        foreach (var entity in document.Entities)
        {
            if (entity.Visible && entity.Kind is not ("sketch" or "camera" or "light" or "material" or "space"))
                visibleSolids++;
        }

        if (visibleSolids > 80)
            return;

        var leaves = NamedVisible(document, "leaf");
        var seats = NamedVisible(document, "seat");
        var screened = 0;
        foreach (var leaf in leaves)
        {
            if (!TryAddHatchGap(document, leaf, seats, findings))
                continue;
            screened++;
            if (screened >= 8)
                return;
        }
    }

    private static bool TryAddHatchGap(
        CadDocument document,
        CadEntity leaf,
        List<CadEntity> seats,
        List<CadStudioFinding> findings)
    {
        var seat = MatchSeat(leaf.Name!, seats);
        if (seat is null)
            return false;
        try
        {
            var gap = CadQuery.Gap(document, leaf.Name!, seat.Name!);
            var severity = gap > 0.012f ? "warn" : "info";
            findings.Add(new CadStudioFinding(
                severity,
                $"{leaf.Name} to {seat.Name} gap {gap * 1000f:0.##} mm.",
                leaf.Name));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static List<CadEntity> NamedVisible(CadDocument document, string token)
    {
        var matches = new List<CadEntity>();
        foreach (var entity in document.Entities)
        {
            if (!entity.Visible || string.IsNullOrWhiteSpace(entity.Name))
                continue;
            if (entity.Name.Contains(token, StringComparison.OrdinalIgnoreCase))
                matches.Add(entity);
        }

        return matches;
    }

    private static CadEntity? MatchSeat(string leafName, List<CadEntity> seats)
    {
        var stem = leafName.Replace("leaf", "", StringComparison.OrdinalIgnoreCase).Trim();
        foreach (var seat in seats)
        {
            if (string.IsNullOrWhiteSpace(seat.Name))
                continue;
            if (stem.Length > 0 && seat.Name.Contains(stem, StringComparison.OrdinalIgnoreCase))
                return seat;
        }

        return seats.Count == 1 ? seats[0] : null;
    }

    private static bool IsScreenedPlate(string name) =>
        name.Contains("leaf", StringComparison.OrdinalIgnoreCase)
        || name.Contains("plate", StringComparison.OrdinalIgnoreCase)
        || name.Contains("bulkhead", StringComparison.OrdinalIgnoreCase)
        || name.Contains("hatch", StringComparison.OrdinalIgnoreCase);

    private static bool TryPlateSpans(System.Numerics.Vector3 size, out float spanA, out float spanB, out float thickness)
    {
        var dims = new[] { size.X, size.Y, size.Z };
        Array.Sort(dims);
        thickness = dims[0];
        spanA = dims[2];
        spanB = dims[1];
        return thickness > 0.002f && thickness <= 0.08f && spanA >= 0.3f && spanB >= 0.3f;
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
