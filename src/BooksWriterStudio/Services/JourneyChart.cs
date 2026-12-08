namespace BooksWriterStudio.Services;

/// <summary>One real star from a catalog. Coordinates are equatorial light-years.</summary>
internal readonly record struct ChartStar(string Id, string Name, double X, double Y, double Z);

/// <summary>A manuscript stop. A missing star id is a story place with no catalog star.</summary>
internal readonly record struct ChartAnchor(string Token, string? StarId, string? CatalogStar, string? Fiction);

/// <summary>Spoken name and catalog proper name attached to a real star by the manuscript.</summary>
internal readonly record struct StarStory(string? CatalogName, string Fiction);

/// <summary>One chapter's ordered system stops. <paramref name="Current"/> is the open chapter.</summary>
internal readonly record struct ChartVisit(int Index, string Title, IReadOnlyList<ChartAnchor> Stops, bool Current, string? Date = null);

/// <summary>A planet, station, or other place. It sits on a catalog star, or it is unplaced.</summary>
internal readonly record struct ChartPin(string? StarId, string Name, string? Chapter);

/// <summary>A plotted star. The map plane is equatorial X and Z. Neighbors have no label.</summary>
internal readonly record struct ChartPoint(
    string Id,
    string CatalogName,
    string? Label,
    string? Places,
    string? Chapters,
    double X,
    double Y,
    bool Referenced,
    double FromHereLy);

/// <summary>One chapter hop. Lane spreads repeated trips on the same stars. Color brightens toward the destination.</summary>
internal readonly record struct ChartLeg(
    string Id,
    int ChapterIndex,
    string ChapterTitle,
    string FromId,
    string ToId,
    string FromName,
    string ToName,
    double DistanceLy,
    string Band,
    double Lane,
    ChartColor From,
    ChartColor To,
    string? Date = null);

/// <summary>A display color that does not depend on Avalonia.</summary>
internal readonly record struct ChartColor(byte R, byte G, byte B);

/// <summary>
/// Stars the ship has reached through the open chapter, and the hops between them.
/// Story names annotate stars. They never supply a coordinate.
/// </summary>
internal sealed class JourneyChartModel
{
    public const double RoutineLy = 10;
    public const double CeilingLy = 12;

    public JourneyChartModel(
        IReadOnlyList<ChartPoint> points,
        IReadOnlyList<ChartLeg> legs,
        string? hereId,
        double hereX,
        double hereY,
        IReadOnlyList<string> unplaced,
        string summary)
    {
        Points = points;
        Legs = legs;
        HereId = hereId;
        HereX = hereX;
        HereY = hereY;
        Unplaced = unplaced;
        Summary = summary;
    }

    public IReadOnlyList<ChartPoint> Points { get; }

    public IReadOnlyList<ChartLeg> Legs { get; }

    public string? HereId { get; }

    public double HereX { get; }

    public double HereY { get; }

    public IReadOnlyList<string> Unplaced { get; }

    public string Summary { get; }

    public string AboutStar(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return Summary;
        foreach (var point in Points)
        {
            if (!string.Equals(point.Id, id, StringComparison.Ordinal))
                continue;
            var name = string.IsNullOrWhiteSpace(point.Label) ? point.CatalogName : point.Label;
            var text = name;
            if (!string.IsNullOrWhiteSpace(point.Places))
                text += ". Places: " + point.Places;
            if (!string.IsNullOrWhiteSpace(point.Chapters))
                text += ". " + point.Chapters;
            if (!point.Referenced)
            {
                var hop = point.FromHereLy <= RoutineLy ? "routine" : "painful";
                text += $". {point.FromHereLy:0.0} ly from here, {hop}. Not in the book.";
            }

            return text;
        }

        return Summary;
    }

    public string AboutLeg(string? id)
    {
        foreach (var leg in Legs)
        {
            if (!string.Equals(leg.Id, id, StringComparison.Ordinal))
                continue;
            var limit = leg.Band == "beyond" ? "past 12 ly" : leg.Band == "long" ? "painful" : "routine";
            var when = string.IsNullOrWhiteSpace(leg.Date) ? "" : leg.Date + " · ";
            return $"{when}{leg.ChapterTitle}. {leg.FromName} → {leg.ToName}. {leg.DistanceLy:0.0} ly, {limit}.";
        }

        return Summary;
    }
}

internal static class JourneyChart
{
    public static JourneyChartModel Build(
        IReadOnlyList<ChartStar> stars,
        IReadOnlyList<ChartVisit> visits,
        IReadOnlyList<ChartPin> pins,
        IReadOnlyDictionary<string, StarStory> stories,
        bool neighbors)
    {
        visits = ThroughCurrent(visits);
        pins = PinsThrough(visits, pins);
        var byId = Index(stars);
        var placed = new List<ChartStar>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var raw = new List<RawLeg>();
        var unplaced = new List<string>();
        var places = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var chapters = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var here = Walk(visits, byId, stories, placed, seen, raw, unplaced, chapters);
        Pin(pins, byId, stories, placed, seen, places, chapters, unplaced);
        var legs = Color(Lane(Expand(raw, stars, placed, seen)), visits, stories);
        if (here is null && placed.Count > 0)
            here = placed[^1];
        var points = Points(placed, places, chapters, stories, here, neighbors ? Within(stars, here, placed, seen) : []);
        return new JourneyChartModel(
            points,
            legs,
            here?.Id,
            here?.X ?? 0,
            here?.Z ?? 0,
            unplaced,
            Summary(visits, legs, placed, neighbors));
    }

    static IReadOnlyList<ChartVisit> ThroughCurrent(IReadOnlyList<ChartVisit> visits)
    {
        var current = -1;
        foreach (var visit in visits)
        {
            if (visit.Current)
                current = visit.Index;
        }

        if (current < 0)
            return visits;
        var kept = new List<ChartVisit>();
        foreach (var visit in visits)
        {
            if (visit.Index <= current)
                kept.Add(visit);
        }

        return kept;
    }

    static IReadOnlyList<ChartPin> PinsThrough(IReadOnlyList<ChartVisit> visits, IReadOnlyList<ChartPin> pins)
    {
        var titles = new HashSet<string>(StringComparer.Ordinal);
        foreach (var visit in visits)
            titles.Add(visit.Title);
        var kept = new List<ChartPin>();
        foreach (var pin in pins)
        {
            if (pin.Chapter is null || titles.Contains(pin.Chapter))
                kept.Add(pin);
        }

        return kept;
    }

    static Dictionary<string, ChartStar> Index(IReadOnlyList<ChartStar> stars)
    {
        var byId = new Dictionary<string, ChartStar>(StringComparer.Ordinal);
        foreach (var star in stars)
            byId.TryAdd(star.Id, star);
        return byId;
    }

    static ChartStar? Walk(
        IReadOnlyList<ChartVisit> visits,
        Dictionary<string, ChartStar> byId,
        IReadOnlyDictionary<string, StarStory> stories,
        List<ChartStar> placed,
        HashSet<string> seen,
        List<RawLeg> raw,
        List<string> unplaced,
        Dictionary<string, List<string>> chapters)
    {
        ChartStar? here = null;
        ChartStar? previous = null;
        var passedCurrent = false;
        foreach (var visit in visits)
        {
            foreach (var stop in visit.Stops)
            {
                if (string.IsNullOrWhiteSpace(stop.StarId) || !byId.TryGetValue(stop.StarId, out var star))
                {
                    Note(unplaced, string.IsNullOrWhiteSpace(stop.Fiction) ? stop.Token : stop.Fiction);
                    continue;
                }

                star = Named(star, stories);
                if (seen.Add(star.Id))
                    placed.Add(star);
                Remember(chapters, star.Id, visit.Title);
                if (previous is not null && previous.Value.Id != star.Id)
                    raw.Add(new RawLeg(visit.Index, visit.Title, previous.Value, star, Date: visit.Date));
                previous = star;
            }

            if (visit.Current)
                passedCurrent = true;
            if (!passedCurrent && previous is not null)
                here = previous;
            if (visit.Current && previous is not null)
                here = previous;
        }

        return here;
    }

    static void Pin(
        IReadOnlyList<ChartPin> pins,
        Dictionary<string, ChartStar> byId,
        IReadOnlyDictionary<string, StarStory> stories,
        List<ChartStar> placed,
        HashSet<string> seen,
        Dictionary<string, List<string>> places,
        Dictionary<string, List<string>> chapters,
        List<string> unplaced)
    {
        foreach (var pin in pins)
        {
            if (string.IsNullOrWhiteSpace(pin.StarId) || !byId.TryGetValue(pin.StarId, out var star))
            {
                Note(unplaced, pin.Name);
                continue;
            }

            star = Named(star, stories);
            if (seen.Add(star.Id))
                placed.Add(star);
            if (!string.IsNullOrWhiteSpace(pin.Chapter))
                Remember(chapters, star.Id, pin.Chapter);
            if (!places.TryGetValue(star.Id, out var names))
            {
                names = [];
                places[star.Id] = names;
            }

            if (!names.Contains(pin.Name, StringComparer.Ordinal))
                names.Add(pin.Name);
        }
    }

    static ChartStar Named(ChartStar star, IReadOnlyDictionary<string, StarStory> stories)
    {
        if (stories.TryGetValue(star.Id, out var story) && !string.IsNullOrWhiteSpace(story.CatalogName))
            return star with { Name = story.CatalogName };
        return star;
    }

    static List<RawLeg> Lane(List<RawLeg> raw)
    {
        var groups = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        for (var i = 0; i < raw.Count; i++)
        {
            var key = Corridor(raw[i].From.Id, raw[i].To.Id);
            if (!groups.TryGetValue(key, out var indexes))
            {
                indexes = [];
                groups[key] = indexes;
            }

            indexes.Add(i);
        }

        var laned = new List<RawLeg>(raw);
        foreach (var indexes in groups.Values)
        {
            for (var slot = 0; slot < indexes.Count; slot++)
            {
                var lane = slot - ((indexes.Count - 1) / 2.0);
                var leg = laned[indexes[slot]];
                laned[indexes[slot]] = leg with { Lane = lane };
            }
        }

        return laned;
    }

    static string Corridor(string a, string b) =>
        string.CompareOrdinal(a, b) <= 0 ? a + "|" + b : b + "|" + a;

    static List<ChartLeg> Color(
        List<RawLeg> raw,
        IReadOnlyList<ChartVisit> visits,
        IReadOnlyDictionary<string, StarStory> stories)
    {
        var last = 0;
        foreach (var visit in visits)
            last = Math.Max(last, visit.Index);
        var counts = new Dictionary<int, int>();
        foreach (var leg in raw)
            counts[leg.Chapter] = counts.TryGetValue(leg.Chapter, out var count) ? count + 1 : 1;
        var seen = new Dictionary<int, int>();
        var legs = new List<ChartLeg>(raw.Count);
        for (var i = 0; i < raw.Count; i++)
        {
            var leg = raw[i];
            var step = seen.TryGetValue(leg.Chapter, out var used) ? used : 0;
            seen[leg.Chapter] = step + 1;
            var total = counts[leg.Chapter];
            var hue = Hue(last == 0 ? 0.5 : leg.Chapter / (double)last);
            var distance = Distance(leg.From, leg.To);
            legs.Add(new ChartLeg(
                i.ToString(),
                leg.Chapter,
                leg.Title,
                leg.From.Id,
                leg.To.Id,
                Spoken(leg.From, stories),
                Spoken(leg.To, stories),
                distance,
                Band(distance),
                leg.Lane,
                Shade(hue, step / (double)total),
                Shade(hue, (step + 1) / (double)total),
                leg.Date));
        }

        return legs;
    }

    static string Spoken(ChartStar star, IReadOnlyDictionary<string, StarStory> stories)
    {
        if (stories.TryGetValue(star.Id, out var story) && !string.IsNullOrWhiteSpace(story.Fiction))
            return star.Name + " · " + story.Fiction;
        return star.Name;
    }

    static List<ChartPoint> Points(
        List<ChartStar> placed,
        Dictionary<string, List<string>> places,
        Dictionary<string, List<string>> chapters,
        IReadOnlyDictionary<string, StarStory> stories,
        ChartStar? here,
        List<ChartStar> neighbors)
    {
        var points = new List<ChartPoint>();
        foreach (var star in placed)
            points.Add(Point(star, places, chapters, stories, here, referenced: true));
        foreach (var star in neighbors)
            points.Add(Point(star, places, chapters, stories, here, referenced: false));
        return points;
    }

    static ChartPoint Point(
        ChartStar star,
        Dictionary<string, List<string>> places,
        Dictionary<string, List<string>> chapters,
        IReadOnlyDictionary<string, StarStory> stories,
        ChartStar? here,
        bool referenced)
    {
        stories.TryGetValue(star.Id, out var story);
        var fiction = string.IsNullOrWhiteSpace(story.Fiction) ? null : story.Fiction;
        var label = !referenced ? null : fiction is null ? star.Name : star.Name + " · " + fiction;
        places.TryGetValue(star.Id, out var onStar);
        chapters.TryGetValue(star.Id, out var titles);
        var fromHere = here is null ? 0 : Distance(here.Value, star);
        return new ChartPoint(
            star.Id,
            star.Name,
            label,
            onStar is null ? null : string.Join(", ", onStar),
            titles is null ? null : string.Join(", ", titles),
            star.X,
            star.Z,
            referenced,
            fromHere);
    }

    static List<RawLeg> Expand(
        List<RawLeg> raw,
        IReadOnlyList<ChartStar> stars,
        List<ChartStar> placed,
        HashSet<string> seen)
    {
        var index = new Dictionary<string, int>(stars.Count, StringComparer.Ordinal);
        for (var i = 0; i < stars.Count; i++)
            index.TryAdd(stars[i].Id, i);
        var links = Links(stars);
        var legs = new List<RawLeg>(raw.Count);
        foreach (var leg in raw)
        {
            if (Distance(leg.From, leg.To) <= JourneyChartModel.CeilingLy)
            {
                legs.Add(leg);
                continue;
            }

            var path = Route(leg.From, leg.To, stars, index, links);
            if (path is null || path.Count < 2)
            {
                legs.Add(leg);
                continue;
            }

            for (var i = 1; i < path.Count; i++)
            {
                var star = path[i];
                if (seen.Add(star.Id))
                    placed.Add(star);
                legs.Add(new RawLeg(leg.Chapter, leg.Title, path[i - 1], star, Date: leg.Date));
            }
        }

        return legs;
    }

    static List<ChartStar>? Route(
        ChartStar from,
        ChartStar to,
        IReadOnlyList<ChartStar> stars,
        Dictionary<string, int> index,
        List<int>[] links)
    {
        if (!index.TryGetValue(from.Id, out var start) || !index.TryGetValue(to.Id, out var goal))
            return null;

        var came = new int[stars.Count];
        var best = new double[stars.Count];
        Array.Fill(came, -1);
        Array.Fill(best, double.PositiveInfinity);
        best[start] = 0;
        var open = new PriorityQueue<int, double>();
        open.Enqueue(start, Distance(stars[start], stars[goal]));
        while (open.TryDequeue(out var node, out _))
        {
            if (node == goal)
                return WalkBack(came, stars, start, goal);
            foreach (var next in links[node])
            {
                var step = best[node] + Distance(stars[node], stars[next]);
                if (step >= best[next])
                    continue;
                best[next] = step;
                came[next] = node;
                open.Enqueue(next, step + Distance(stars[next], stars[goal]));
            }
        }

        return null;
    }

    static List<int>[] Links(IReadOnlyList<ChartStar> stars)
    {
        var links = new List<int>[stars.Count];
        for (var i = 0; i < stars.Count; i++)
            links[i] = [];
        for (var i = 0; i < stars.Count; i++)
        {
            for (var j = i + 1; j < stars.Count; j++)
            {
                if (Distance(stars[i], stars[j]) > JourneyChartModel.CeilingLy)
                    continue;
                links[i].Add(j);
                links[j].Add(i);
            }
        }

        return links;
    }

    static List<ChartStar> WalkBack(int[] came, IReadOnlyList<ChartStar> stars, int start, int goal)
    {
        var path = new List<ChartStar>();
        for (var node = goal; node != start; node = came[node])
        {
            if (node < 0)
                return [];
            path.Add(stars[node]);
        }

        path.Add(stars[start]);
        path.Reverse();
        return path;
    }

    static List<ChartStar> Within(
        IReadOnlyList<ChartStar> stars,
        ChartStar? here,
        List<ChartStar> placed,
        HashSet<string> seen)
    {
        var neighbors = new List<ChartStar>();
        if (here is null)
            return neighbors;
        foreach (var star in stars)
        {
            if (seen.Contains(star.Id) || star.Id == here.Value.Id)
                continue;
            var fromHere = Distance(here.Value, star);
            if (fromHere > JourneyChartModel.CeilingLy || fromHere <= 0.4)
                continue;
            if (Stacked(star, placed) || Stacked(star, neighbors))
                continue;
            neighbors.Add(star);
        }

        return neighbors;
    }

    static bool Stacked(ChartStar star, List<ChartStar> others)
    {
        foreach (var other in others)
        {
            if (Distance(star, other) <= 0.4)
                return true;
        }

        return false;
    }

    static void Remember(Dictionary<string, List<string>> lists, string id, string value)
    {
        if (!lists.TryGetValue(id, out var list))
        {
            list = [];
            lists[id] = list;
        }

        if (!list.Contains(value, StringComparer.Ordinal))
            list.Add(value);
    }

    static void Note(List<string> unplaced, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return;
        if (!unplaced.Contains(name, StringComparer.OrdinalIgnoreCase))
            unplaced.Add(name);
    }

    static string Band(double distance) =>
        distance <= JourneyChartModel.RoutineLy ? "short" : distance <= JourneyChartModel.CeilingLy ? "long" : "beyond";

    static string Summary(
        IReadOnlyList<ChartVisit> visits,
        List<ChartLeg> legs,
        List<ChartStar> placed,
        bool neighbors)
    {
        var past = 0;
        foreach (var leg in legs)
        {
            if (leg.Band == "beyond")
                past++;
        }

        var text = $"{placed.Count} referenced stars, {visits.Count} chapters. Color runs from the first chapter to the last, and brightens in the direction of travel.";
        if (past > 0)
            text += $" {past} hop{(past == 1 ? "" : "s")} {(past == 1 ? "is" : "are")} longer than 12 ly.";
        if (!neighbors)
            text += " Neighbors within one jump are hidden.";
        return text;
    }

    static ChartColor Hue(double t)
    {
        var hue = 205 - (175 * Math.Clamp(t, 0, 1));
        return FromHsv(hue, 0.62, 0.98);
    }

    static ChartColor Shade(ChartColor color, double t)
    {
        var scale = 0.78 + (0.22 * Math.Clamp(t, 0, 1));
        return new ChartColor((byte)(color.R * scale), (byte)(color.G * scale), (byte)(color.B * scale));
    }

    static ChartColor FromHsv(double hue, double saturation, double value)
    {
        var c = value * saturation;
        var h = hue / 60;
        var x = c * (1 - Math.Abs((h % 2) - 1));
        var (r, g, b) = h switch
        {
            < 1 => (c, x, 0d),
            < 2 => (x, c, 0d),
            < 3 => (0d, c, x),
            < 4 => (0d, x, c),
            < 5 => (x, 0d, c),
            _ => (c, 0d, x),
        };
        var m = value - c;
        return new ChartColor(Byte(r + m), Byte(g + m), Byte(b + m));
    }

    static byte Byte(double channel) => (byte)Math.Clamp(channel * 255, 0, 255);

    internal static List<int>[] CivilianLinks(IReadOnlyList<ChartStar> stars) => Links(stars);

    /// <summary>Shortest chain of hops that each stay within the civilian ceiling. Null when no such chain exists.</summary>
    internal static IReadOnlyList<ChartStar>? CivilianPath(
        IReadOnlyList<ChartStar> stars,
        List<int>[] links,
        ChartStar from,
        ChartStar to)
    {
        if (string.Equals(from.Id, to.Id, StringComparison.Ordinal))
            return [from];
        if (Distance(from, to) <= JourneyChartModel.CeilingLy)
            return [from, to];
        var index = new Dictionary<string, int>(stars.Count, StringComparer.Ordinal);
        for (var i = 0; i < stars.Count; i++)
            index.TryAdd(stars[i].Id, i);
        var path = Route(from, to, stars, index, links);
        return path is { Count: >= 2 } ? path : null;
    }

    internal static double Distance(ChartStar a, ChartStar b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        var dz = a.Z - b.Z;
        return Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
    }

    readonly record struct RawLeg(int Chapter, string Title, ChartStar From, ChartStar To, double Lane = 0, string? Date = null);
}
