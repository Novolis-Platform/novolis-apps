using System.Globalization;
using Novolis.Astro.Catalog.Data;
using Novolis.Manuscript;

namespace BooksWriterStudio.Services;

/// <summary>One chapter hop checked against the civilian drive and the story dates.</summary>
internal readonly record struct FtlChapter(string Id, string Title, string? Date, string? Time, string? System, string? EnRoute);

/// <summary>Flags a system change the dates do not allow, or a jump with no civilian route.</summary>
internal static class FtlContinuity
{
    public static IReadOnlyList<StudioIndexRow> ForBook(BookInfo book)
    {
        var chapters = new List<FtlChapter>();
        var number = 0;
        var appendix = 0;
        foreach (var chapter in book.Chapters)
        {
            var text = File.Exists(chapter.FilePath) ? File.ReadAllText(chapter.FilePath) : string.Empty;
            var meta = ManuscriptMetadata.Parse(text).Meta;
            var title = string.IsNullOrWhiteSpace(meta.Title) ? chapter.Title : meta.Title;
            title = ChapterNumbering.WithTitle(ChapterNumbering.Label(chapter, ref number, ref appendix), title);
            chapters.Add(new FtlChapter(chapter.Id, title, meta.Date, meta.Time, meta.System, meta.EnRoute));
        }

        var catalog = ReferencePointerCatalog.Load(ReferencePointerCatalog.ContainersFor(book));
        var stars = new List<ChartStar>(CatalogPacks.HygLocal1901.Count);
        foreach (var star in CatalogPacks.HygLocal1901)
            stars.Add(new ChartStar(star.Id.Value, star.Name, star.Coords.X, star.Coords.Y, star.Coords.Z));
        return Check(chapters, catalog, stars);
    }

    public static IReadOnlyList<StudioIndexRow> Check(
        IReadOnlyList<FtlChapter> chapters,
        ReferencePointerCatalog? catalog,
        IReadOnlyList<ChartStar> stars)
    {
        var byId = new Dictionary<string, ChartStar>(StringComparer.Ordinal);
        foreach (var star in stars)
            byId.TryAdd(star.Id, star);

        List<int>[]? links = null;
        var rows = new List<StudioIndexRow>();
        Stop? here = null;
        FtlChapter? leave = null;
        foreach (var chapter in chapters)
        {
            var stops = Stops(catalog, byId, chapter);
            if (stops.Count == 0)
                continue;
            if (here is null || stops.All(stop => stop.Star.Id == here.Value.Star.Id))
            {
                here = stops[^1];
                if (!string.IsNullOrWhiteSpace(chapter.Date))
                    leave = chapter;
                continue;
            }

            var chain = new List<Stop> { here.Value };
            foreach (var stop in stops)
            {
                if (chain[^1].Star.Id != stop.Star.Id)
                    chain.Add(stop);
            }

            if (Judge(chapter, leave, chain, stars, ref links) is { } row)
                rows.Add(row);
            here = stops[^1];
            leave = string.IsNullOrWhiteSpace(chapter.Date) ? null : chapter;
        }

        return rows;
    }

    static StudioIndexRow? Judge(
        FtlChapter chapter,
        FtlChapter? leave,
        List<Stop> chain,
        IReadOnlyList<ChartStar> stars,
        ref List<int>[]? links)
    {
        var hops = new List<double>();
        var from = chain[0];
        var to = chain[^1];
        for (var i = 1; i < chain.Count; i++)
        {
            var path = Leg(stars, ref links, chain[i - 1].Star, chain[i].Star);
            if (path is null)
            {
                var apart = JourneyChart.Distance(chain[i - 1].Star, chain[i].Star);
                return new StudioIndexRow(
                    chapter.Title,
                    $"{chain[i - 1].Label} to {chain[i].Label} is {apart.ToString("0.0", CultureInfo.InvariantCulture)} ly. No chain of hops stays within 12 ly.",
                    chapter.Id);
            }

            for (var step = 1; step < path.Count; step++)
                hops.Add(JourneyChart.Distance(path[step - 1], path[step]));
        }

        var miles = 0d;
        foreach (var hop in hops)
            miles += hop;
        var design = FtlTransit.Hours(hops, cruise: 1);
        var emergency = FtlTransit.Hours(hops, FtlTransit.EmergencyCruise);
        var route = $"{from.Label} → {to.Label}, {miles.ToString("0.0", CultureInfo.InvariantCulture)} ly in {hops.Count.ToString(CultureInfo.InvariantCulture)} {HopWord(hops.Count)}.";
        var leaveDate = leave?.Date;
        var leaveTime = leave?.Time;
        if (!FtlTransit.TryWindow(leaveDate, leaveTime, chapter.Date, chapter.Time, out var window))
            return new StudioIndexRow(chapter.Title, route + " A story date is missing, so the travel time cannot be checked.", chapter.Id);

        var shortfall = FtlTransit.DaysShort(window, design);
        if (shortfall == 0)
            return null;

        var detail = route + " " + When(chapter, leave, leaveDate, window, design, emergency);
        return new StudioIndexRow(chapter.Title, detail, chapter.Id, Skewable: true, SkewDays: shortfall);
    }

    static string When(FtlChapter chapter, FtlChapter? leave, string? leaveDate, double window, double design, double emergency)
    {
        var needs = " Design cruise needs " + design.ToString("0", CultureInfo.InvariantCulture) + " h.";
        needs += window >= emergency
            ? " An emergency run would fit."
            : " An emergency run still needs " + emergency.ToString("0", CultureInfo.InvariantCulture) + " h.";
        if (window < 0 && FtlTransit.TryCalendarDays(leaveDate, chapter.Date, out var span) && span < 0)
        {
            var days = -span;
            var word = days == 1 ? "day" : "days";
            var earlier = leave is null ? "the departure" : leave.Value.Title;
            return chapter.Title
                + " is dated "
                + chapter.Date
                + ", "
                + days.ToString(CultureInfo.InvariantCulture)
                + " "
                + word
                + " before "
                + earlier
                + " ("
                + leaveDate
                + ")."
                + needs;
        }

        var from = leave is null ? leaveDate : leave.Value.Title + " " + leaveDate;
        return from
            + " → "
            + chapter.Title
            + " "
            + chapter.Date
            + " allows "
            + window.ToString("0", CultureInfo.InvariantCulture)
            + " h."
            + needs;
    }

    static IReadOnlyList<ChartStar>? Leg(
        IReadOnlyList<ChartStar> stars,
        ref List<int>[]? links,
        ChartStar from,
        ChartStar to)
    {
        if (JourneyChart.Distance(from, to) <= JourneyChartModel.CeilingLy)
            return [from, to];
        links ??= JourneyChart.CivilianLinks(stars);
        return JourneyChart.CivilianPath(stars, links, from, to);
    }

    static List<Stop> Stops(ReferencePointerCatalog? catalog, Dictionary<string, ChartStar> byId, FtlChapter chapter)
    {
        var tokens = new List<string>();
        if (!string.IsNullOrWhiteSpace(chapter.EnRoute))
            tokens.AddRange(ReferencePointerCatalog.RoutePointers(chapter.EnRoute));
        if (!string.IsNullOrWhiteSpace(chapter.System))
        {
            foreach (var arrival in ReferencePointerCatalog.PlacePointers(chapter.System))
            {
                if (tokens.Count == 0 || !string.Equals(tokens[^1], arrival, StringComparison.OrdinalIgnoreCase))
                    tokens.Add(arrival);
            }
        }

        var stops = new List<Stop>();
        foreach (var token in tokens)
        {
            if (Resolve(catalog, byId, token) is { } stop)
                stops.Add(stop);
        }

        return stops;
    }

    static Stop? Resolve(ReferencePointerCatalog? catalog, Dictionary<string, ChartStar> byId, string token)
    {
        if (catalog is not null
            && catalog.TryGetPage(ReferencePointerKind.System, token, out var page)
            && page is not null
            && !string.IsNullOrWhiteSpace(page.StarId)
            && byId.TryGetValue(page.StarId.Trim(), out var named))
        {
            var label = string.IsNullOrWhiteSpace(page.Name) ? named.Name : page.Name;
            return new Stop(named, label);
        }

        if (byId.TryGetValue(token, out var direct))
            return new Stop(direct, direct.Name);
        return null;
    }

    static string HopWord(int count) => count == 1 ? "hop" : "hops";

    readonly record struct Stop(ChartStar Star, string Label);
}
