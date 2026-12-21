using Novolis.Astro.Catalog.Data;
using Novolis.Manuscript;

namespace BooksWriterStudio.Services;

/// <summary>Builds the page chart from the open chapter and the chapters before it.</summary>
internal static class JourneyChartSource
{
    public static JourneyChartModel For(WriterSession session, bool neighbors)
    {
        var book = session.SelectedBook;
        var current = session.SelectedChapter;
        if (book is null || current is null)
            return JourneyChart.Build([], [], [], new Dictionary<string, StarStory>(), neighbors);

        var catalog = ChapterReferences.Open(session);
        var visits = new List<ChartVisit>();
        var pins = new List<ChartPin>();
        var index = 0;
        var number = 0;
        var appendix = 0;
        foreach (var chapter in book.Chapters)
        {
            var open = string.Equals(chapter.FilePath, current.FilePath, StringComparison.OrdinalIgnoreCase);
            var text = open ? session.EditorText : File.ReadAllText(chapter.FilePath);
            var meta = ManuscriptMetadata.Read(text).Meta;
            var title = string.IsNullOrWhiteSpace(meta.Title) ? chapter.Title : meta.Title;
            title = ChapterNumbering.WithTitle(ChapterNumbering.Label(chapter, ref number, ref appendix), title);
            visits.Add(new ChartVisit(index, title, Stops(catalog, meta), open, meta.Date));
            pins.AddRange(Places(catalog, meta, title));
            if (open)
                break;
            index++;
        }

        return JourneyChart.Build(Stars(), visits, pins, Stories(catalog), neighbors);
    }

    static List<ChartPin> Places(ReferencePointerCatalog catalog, ManuscriptChapterMetadata meta, string chapter)
    {
        var pins = new List<ChartPin>();
        foreach (var token in ReferencePointerCatalog.LocationPointers(meta.Location))
        {
            if (!catalog.TryGetPage(ReferencePointerKind.Location, token, out var page) || page is null)
            {
                pins.Add(new ChartPin(StarId(catalog, meta.System), token, chapter));
                continue;
            }

            var star = StarId(catalog, page.SystemSlug) ?? StarId(catalog, meta.System);
            pins.Add(new ChartPin(star, page.Name, chapter));
        }

        return pins;
    }

    static List<ChartAnchor> Stops(ReferencePointerCatalog catalog, ManuscriptChapterMetadata meta)
    {
        var tokens = new List<string>();
        if (!string.IsNullOrWhiteSpace(meta.EnRoute))
            tokens.AddRange(ReferencePointerCatalog.RoutePointers(meta.EnRoute));
        if (!string.IsNullOrWhiteSpace(meta.System))
        {
            foreach (var arrival in ReferencePointerCatalog.PlacePointers(meta.System))
            {
                if (tokens.Count == 0 || !string.Equals(tokens[^1], arrival, StringComparison.OrdinalIgnoreCase))
                    tokens.Add(arrival);
            }
        }

        var stops = new List<ChartAnchor>();
        foreach (var token in tokens)
            stops.Add(Anchor(catalog, token));
        return stops;
    }

    static string? StarId(ReferencePointerCatalog catalog, string? token)
    {
        if (string.IsNullOrWhiteSpace(token)
            || !catalog.TryGetPage(ReferencePointerKind.System, token, out var system)
            || system is null
            || string.IsNullOrWhiteSpace(system.StarId))
            return null;
        return system.StarId.Trim();
    }

    static ChartAnchor Anchor(ReferencePointerCatalog catalog, string token)
    {
        if (!catalog.TryGetPage(ReferencePointerKind.System, token, out var page) || page is null)
            return new ChartAnchor(token, null, null, null);
        var star = string.IsNullOrWhiteSpace(page.StarId) ? null : page.StarId.Trim();
        var real = string.IsNullOrWhiteSpace(page.CatalogStar) ? null : page.CatalogStar.Trim();
        return new ChartAnchor(token, star, real, page.Name);
    }

    static Dictionary<string, StarStory> Stories(ReferencePointerCatalog catalog)
    {
        var names = new Dictionary<string, (string? Catalog, List<string> Fiction)>(StringComparer.Ordinal);
        foreach (var page in catalog.Pages(ReferencePointerKind.System))
        {
            if (string.IsNullOrWhiteSpace(page.StarId))
                continue;
            var id = page.StarId.Trim();
            if (!names.TryGetValue(id, out var entry))
                entry = (null, []);
            if (entry.Catalog is null && !string.IsNullOrWhiteSpace(page.CatalogStar))
                entry.Catalog = page.CatalogStar.Trim();
            if (!string.IsNullOrWhiteSpace(page.Name) && !entry.Fiction.Contains(page.Name, StringComparer.Ordinal))
                entry.Fiction.Add(page.Name);
            names[id] = entry;
        }

        var stories = new Dictionary<string, StarStory>(StringComparer.Ordinal);
        foreach (var (id, entry) in names)
            stories[id] = new StarStory(entry.Catalog, string.Join(" / ", entry.Fiction));
        return stories;
    }

    static List<ChartStar> Stars()
    {
        var stars = new List<ChartStar>(CatalogPacks.HygLocal1901.Count);
        foreach (var star in CatalogPacks.HygLocal1901)
            stars.Add(new ChartStar(star.Id.Value, star.Name, star.Coords.X, star.Coords.Y, star.Coords.Z));
        return stars;
    }
}
