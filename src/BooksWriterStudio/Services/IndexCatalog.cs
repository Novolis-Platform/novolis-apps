using System.Globalization;
using Novolis.Manuscript;
using Novolis.Manuscript.Metrics;

namespace BooksWriterStudio.Services;

/// <summary>Book-level lenses: problems, people, places, and story time.</summary>
internal static class IndexCatalog
{
    public static IReadOnlyList<StudioIndexRow> Build(BookInfo book, IndexLens lens)
    {
        var chapters = ReadChapters(book);
        return lens switch
        {
            IndexLens.People => People(book, chapters),
            IndexLens.Places => Places(book, chapters),
            IndexLens.Time => Time(chapters),
            _ => Problems(book, chapters),
        };
    }

    static List<ChapterFacts> ReadChapters(BookInfo book)
    {
        var facts = new List<ChapterFacts>();
        foreach (var chapter in book.Chapters)
        {
            var text = File.Exists(chapter.FilePath) ? File.ReadAllText(chapter.FilePath) : string.Empty;
            var (meta, _, _) = ManuscriptMetadata.Parse(text);
            facts.Add(new ChapterFacts(chapter.Id, Path.GetFileName(chapter.FilePath), chapter.Title, meta, text));
        }

        return facts;
    }

    static List<StudioIndexRow> Problems(BookInfo book, List<ChapterFacts> chapters)
    {
        var rows = new List<StudioIndexRow>();
        try
        {
            foreach (var finding in ContinuityDiagnostics.RunDoctorAndDebt(book))
            {
                var chapter = chapters.FirstOrDefault(c =>
                    finding.Path is not null
                    && finding.Path.Contains(c.FileName, StringComparison.OrdinalIgnoreCase));
                rows.Add(new StudioIndexRow(chapter?.Title ?? finding.Code, finding.Message, chapter?.Id));
            }
        }
        catch
        {
            // A doctor failure stays off the writing page.
        }

        try
        {
            var slices = ManuscriptCharacterSlices.Build(book);
            foreach (var missing in slices.MissingPov)
                rows.Add(new StudioIndexRow(missing.Title, "POV is missing", ChapterId(chapters, missing.FileName)));
        }
        catch
        {
            // Character slices are optional on a thin book.
        }

        foreach (var chapter in chapters)
        {
            var lineNo = 0;
            foreach (var line in chapter.Text.Replace("\r\n", "\n").Split('\n'))
            {
                lineNo++;
                if (line.Contains("TK", StringComparison.Ordinal) || line.Contains("TODO", StringComparison.Ordinal))
                    rows.Add(new StudioIndexRow(chapter.Title, $"Line {lineNo.ToString(CultureInfo.InvariantCulture)}: TK", chapter.Id));
            }
        }

        if (rows.Count == 0)
            rows.Add(new StudioIndexRow(book.Title, "No open problems", null));
        return rows;
    }

    static List<StudioIndexRow> People(BookInfo book, List<ChapterFacts> chapters)
    {
        var rows = new List<StudioIndexRow>();
        var catalog = ReferencePointerCatalog.Load(ReferencePointerCatalog.ContainersFor(book));
        var people = new Dictionary<string, (string Label, HashSet<string> Pov, HashSet<string> Appear)>(StringComparer.OrdinalIgnoreCase);
        foreach (var chapter in chapters)
        {
            foreach (var token in ReferencePointerCatalog.CharacterPointers(chapter.Meta.Pov))
                NotePerson(people, catalog, token, chapter, pov: true);
            foreach (var token in ReferencePointerCatalog.CharacterPointers(chapter.Meta.Characters))
                NotePerson(people, catalog, token, chapter, pov: false);
        }

        foreach (var pair in people.OrderBy(p => p.Value.Label, StringComparer.OrdinalIgnoreCase))
        {
            rows.Add(new StudioIndexRow(
                pair.Value.Label,
                $"POV in {pair.Value.Pov.Count.ToString(CultureInfo.InvariantCulture)} · appears in {pair.Value.Appear.Count.ToString(CultureInfo.InvariantCulture)}",
                null));
            foreach (var chapter in chapters)
            {
                var pov = ReferencePointerCatalog.CharacterPointers(chapter.Meta.Pov)
                    .Any(token => catalog.Identity(ReferencePointerKind.Character, token).Equals(pair.Key, StringComparison.OrdinalIgnoreCase));
                var appears = ReferencePointerCatalog.CharacterPointers(chapter.Meta.Characters)
                    .Any(token => catalog.Identity(ReferencePointerKind.Character, token).Equals(pair.Key, StringComparison.OrdinalIgnoreCase));
                if (!pov && !appears)
                    continue;
                rows.Add(new StudioIndexRow(chapter.Title, pov ? "POV" : "Appears", chapter.Id));
            }
        }

        if (rows.Count == 0)
            rows.Add(new StudioIndexRow(book.Title, "No people in the datelines yet", null));
        return rows;
    }

    static List<StudioIndexRow> Places(BookInfo book, List<ChapterFacts> chapters)
    {
        var rows = new List<StudioIndexRow>();
        var catalog = ReferencePointerCatalog.Load(ReferencePointerCatalog.ContainersFor(book));
        foreach (var group in GroupPlaces(chapters, catalog, ReferencePointerKind.Location, static meta => ReferencePointerCatalog.PlacePointers(meta.Location)))
        {
            var titles = string.Join(", ", group.Chapters.Select(c => c.Title));
            rows.Add(new StudioIndexRow(group.Label, titles, group.Chapters[0].Id));
        }

        foreach (var group in GroupPlaces(
            chapters,
            catalog,
            ReferencePointerKind.System,
            static meta => ReferencePointerCatalog.PlacePointers(meta.System).Concat(ReferencePointerCatalog.RoutePointers(meta.EnRoute))))
            rows.Add(new StudioIndexRow(group.Label, "System", group.Chapters[0].Id));

        if (rows.Count == 0)
            rows.Add(new StudioIndexRow("Places", "No locations in the datelines yet", null));
        return rows;
    }

    static List<StudioIndexRow> Time(List<ChapterFacts> chapters)
    {
        var rows = new List<StudioIndexRow>();
        double? previous = null;
        foreach (var chapter in chapters)
        {
            if (string.IsNullOrWhiteSpace(chapter.Meta.Date))
            {
                rows.Add(new StudioIndexRow(chapter.Title, "No story date", chapter.Id));
                continue;
            }

            var label = string.IsNullOrWhiteSpace(chapter.Meta.Time)
                ? chapter.Meta.Date
                : $"{chapter.Meta.Date} · {chapter.Meta.Time}";
            var detail = chapter.Title;
            if (double.TryParse(chapter.Meta.Date, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                && previous is { } prior
                && value < prior)
                detail += " · earlier than the previous chapter";
            if (double.TryParse(chapter.Meta.Date, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
                previous = parsed;
            rows.Add(new StudioIndexRow(label!, detail, chapter.Id));
        }

        if (rows.Count == 0)
            rows.Add(new StudioIndexRow("Time", "No chapters", null));
        return rows;
    }

    static void NotePerson(
        Dictionary<string, (string Label, HashSet<string> Pov, HashSet<string> Appear)> people,
        ReferencePointerCatalog catalog,
        string token,
        ChapterFacts chapter,
        bool pov)
    {
        var key = catalog.Identity(ReferencePointerKind.Character, token);
        if (!people.TryGetValue(key, out var row))
            row = (catalog.Label(ReferencePointerKind.Character, token), new HashSet<string>(StringComparer.OrdinalIgnoreCase), new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        row.Appear.Add(chapter.Id);
        if (pov)
            row.Pov.Add(chapter.Id);
        people[key] = row;
    }

    static List<(string Label, List<ChapterFacts> Chapters)> GroupPlaces(
        List<ChapterFacts> chapters,
        ReferencePointerCatalog catalog,
        ReferencePointerKind kind,
        Func<ManuscriptChapterMetadata, IEnumerable<string>> tokens)
    {
        var groups = new Dictionary<string, (string Label, List<ChapterFacts> Chapters)>(StringComparer.OrdinalIgnoreCase);
        foreach (var chapter in chapters)
        {
            foreach (var token in tokens(chapter.Meta))
            {
                var key = catalog.Identity(kind, token);
                if (!groups.TryGetValue(key, out var row))
                    row = (catalog.Label(kind, token), []);
                if (!row.Chapters.Contains(chapter))
                    row.Chapters.Add(chapter);
                groups[key] = row;
            }
        }

        return groups.Values.ToList();
    }

    static string? ChapterId(List<ChapterFacts> chapters, string fileName) =>
        chapters.FirstOrDefault(c => c.FileName.Equals(fileName, StringComparison.OrdinalIgnoreCase))?.Id;

    sealed record ChapterFacts(string Id, string FileName, string Title, ManuscriptChapterMetadata Meta, string Text);
}
