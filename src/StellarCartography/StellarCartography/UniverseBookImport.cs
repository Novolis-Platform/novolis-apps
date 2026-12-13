namespace StellarCartography;

/// <summary>Reads fiction names and catalog star ids from the books system pages. Existing decisions stay.</summary>
internal static class UniverseBookImport
{
    public static (int Imported, int Kept, int Missing, string? Error) Import(
        UniverseDocument document,
        CartographyProject project,
        string repositoryRoot)
    {
        if (string.IsNullOrWhiteSpace(repositoryRoot) || !Directory.Exists(repositoryRoot))
            return (0, 0, 0, "Set the books folder in universe.settings.json before importing.");

        var systems = Path.Combine(
            repositoryRoot,
            "src",
            "Fiction",
            "galactic-confederation",
            "the-calypso-cycle",
            "References",
            "places",
            "systems");
        if (!Directory.Exists(systems))
            return (0, 0, 0, "The books checkout has no system pages to import.");

        var rows = new Dictionary<string, (string Name, string Note, bool Hub)>(StringComparer.OrdinalIgnoreCase);
        ReadRoute(Path.Combine(systems, "catalog", "calypso-route-stars.tsv"), rows);
        ReadPages(systems, rows);
        return Apply(document, project, rows);
    }

    static void ReadRoute(string path, Dictionary<string, (string Name, string Note, bool Hub)> rows)
    {
        if (!File.Exists(path))
            return;
        var lines = File.ReadAllLines(path);
        if (lines.Length == 0 || RouteColumns(lines[0]) is not { } columns)
            return;
        for (var i = 1; i < lines.Length; i++)
            AddRouteRow(rows, columns, lines[i]);
    }

    static (int Id, int Label, int Catalog, int Inhabited)? RouteColumns(string headerLine)
    {
        var header = headerLine.Split('\t');
        var id = Column(header, "star_id");
        var label = Column(header, "fiction_label");
        if (id < 0 || label < 0)
            return null;
        return (id, label, Column(header, "catalog_name"), Column(header, "inhabited"));
    }

    static void AddRouteRow(
        Dictionary<string, (string Name, string Note, bool Hub)> rows,
        (int Id, int Label, int Catalog, int Inhabited) columns,
        string line)
    {
        var cell = line.Split('\t');
        if (columns.Id >= cell.Length || !IsStarId(cell[columns.Id]))
            return;
        rows[cell[columns.Id].Trim()] = (Cell(cell, columns.Label), Cell(cell, columns.Catalog), Cell(cell, columns.Inhabited) == "1");
    }

    static string Cell(string[] cells, int index) =>
        index >= 0 && index < cells.Length ? cells[index].Trim() : "";

    static void ReadPages(string systems, Dictionary<string, (string Name, string Note, bool Hub)> rows)
    {
        foreach (var path in Directory.EnumerateFiles(systems, "*.md"))
        {
            if (!TryPage(File.ReadAllText(path), out var id, out var name, out var catalog))
                continue;
            if (rows.TryGetValue(id, out var route))
            {
                var fiction = string.IsNullOrWhiteSpace(route.Name) ? name : route.Name;
                var note = string.IsNullOrWhiteSpace(route.Note) ? catalog : route.Note;
                rows[id] = (fiction, note, route.Hub);
                continue;
            }

            rows[id] = (name, catalog, false);
        }
    }

    static (int Imported, int Kept, int Missing, string? Error) Apply(
        UniverseDocument document,
        CartographyProject project,
        Dictionary<string, (string Name, string Note, bool Hub)> rows)
    {
        var imported = 0;
        var kept = 0;
        var missing = 0;
        foreach (var (id, row) in rows)
        {
            if (document.Find(id) is not null)
            {
                kept++;
                continue;
            }

            var star = project.Stars.FirstOrDefault(candidate => string.Equals(candidate.Id, id, StringComparison.OrdinalIgnoreCase));
            if (star is null)
            {
                missing++;
                continue;
            }

            var fiction = string.IsNullOrWhiteSpace(row.Name) ? star.Name : row.Name;
            document.Upsert(UniverseChart.Capture(
                star,
                fiction,
                row.Hub ? CartographyStarKind.Hub : CartographyStarKind.Star,
                row.Note,
                waypoint: false));
            imported++;
        }

        return (imported, kept, missing, null);
    }

    internal static bool TryPage(string markdown, out string id, out string name, out string catalog)
    {
        id = "";
        name = "";
        catalog = "";
        var start = markdown.IndexOf("---", StringComparison.Ordinal);
        if (start < 0)
            return false;
        var end = markdown.IndexOf("---", start + 3, StringComparison.Ordinal);
        if (end < 0)
            return false;
        var front = markdown[start..end];
        id = Field(front, "star-id");
        name = Field(front, "name");
        catalog = Field(front, "catalog-star");
        return IsStarId(id) && name.Length > 0;
    }

    static string Field(string front, string key)
    {
        foreach (var line in front.Split('\n'))
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith(key + ":", StringComparison.OrdinalIgnoreCase))
                continue;
            return trimmed[(key.Length + 1)..].Trim().Trim('"');
        }

        return "";
    }

    static int Column(string[] header, string name)
    {
        for (var i = 0; i < header.Length; i++)
        {
            if (string.Equals(header[i].Trim(), name, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }

    static bool IsStarId(string value) => value.Length > 0 && value.All(char.IsAsciiDigit);
}
