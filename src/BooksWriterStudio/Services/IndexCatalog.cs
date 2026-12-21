using System.Globalization;
using System.Text;
using Novolis.Manuscript;
using Novolis.Manuscript.Metrics;

namespace BooksWriterStudio.Services;

/// <summary>Book-level lenses: problems, people, places, and story time.</summary>
internal static class IndexCatalog
{
    public static bool HasOpenProblems(BookInfo book) =>
        Build(book, IndexLens.Problems).Any(row => row.Detail != "No open problems");

    public static IReadOnlyList<StudioIndexRow> Build(
        BookInfo book,
        IndexLens lens,
        IReadOnlyList<string>? unplaced = null)
    {
        var chapters = ReadChapters(book);
        return lens switch
        {
            IndexLens.People => People(book, chapters),
            IndexLens.Places => Places(book, chapters, unplaced),
            IndexLens.Time => Time(book, chapters),
            IndexLens.Chart => [],
            _ => Problems(book, chapters),
        };
    }

    static List<ChapterFacts> ReadChapters(BookInfo book)
    {
        var facts = new List<ChapterFacts>();
        var number = 0;
        var appendix = 0;
        foreach (var chapter in book.Chapters)
        {
            var text = File.Exists(chapter.FilePath) ? File.ReadAllText(chapter.FilePath) : string.Empty;
            var (meta, _, _) = ManuscriptMetadata.Parse(text);
            var title = string.IsNullOrWhiteSpace(meta.Title) ? chapter.Title : meta.Title;
            title = ChapterNumbering.WithTitle(ChapterNumbering.Label(chapter, ref number, ref appendix), title);
            facts.Add(new ChapterFacts(chapter.Id, Path.GetFileName(chapter.FilePath), title, meta, text));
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

        foreach (var hop in FtlContinuity.ForBook(book))
            rows.Add(hop);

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
            catalog.TryGetPage(ReferencePointerKind.Character, pair.Key, out var page);
            var counts = $"POV in {pair.Value.Pov.Count.ToString(CultureInfo.InvariantCulture)} · appears in {pair.Value.Appear.Count.ToString(CultureInfo.InvariantCulture)}";
            var synopsis = page is null ? "" : Synopsis(page.FilePath);
            var detail = string.IsNullOrWhiteSpace(synopsis) ? counts : synopsis + "\n" + counts;
            rows.Add(new StudioIndexRow(pair.Value.Label, detail, null, page?.FilePath));
        }

        if (rows.Count == 0)
            rows.Add(new StudioIndexRow(book.Title, "No people in the datelines yet", null));
        return rows;
    }

    static List<StudioIndexRow> Places(BookInfo book, List<ChapterFacts> chapters, IReadOnlyList<string>? unplaced)
    {
        var rows = new List<StudioIndexRow>();
        var catalog = ReferencePointerCatalog.Load(ReferencePointerCatalog.ContainersFor(book));
        foreach (var group in GroupPlaces(chapters, catalog, ReferencePointerKind.Location, static meta => ReferencePointerCatalog.LocationPointers(meta.Location)))
            rows.Add(new StudioIndexRow(group.Label, ChapterSpan(group.Chapters), null, group.PagePath));

        foreach (var group in GroupPlaces(
            chapters,
            catalog,
            ReferencePointerKind.System,
            static meta => ReferencePointerCatalog.PlacePointers(meta.System).Concat(ReferencePointerCatalog.RoutePointers(meta.EnRoute))))
            rows.Add(new StudioIndexRow(group.Label, "System · " + ChapterSpan(group.Chapters), null, group.PagePath));

        if (unplaced is not null)
        {
            foreach (var name in unplaced)
            {
                if (!string.IsNullOrWhiteSpace(name))
                    rows.Add(new StudioIndexRow(name, "No catalog star", null));
            }
        }

        if (rows.Count == 0)
            rows.Add(new StudioIndexRow("Places", "No locations in the datelines yet", null));
        return rows;
    }

    static List<StudioIndexRow> Time(BookInfo book, List<ChapterFacts> chapters)
    {
        var rows = new List<StudioIndexRow>();
        var catalog = ReferencePointerCatalog.Load(ReferencePointerCatalog.ContainersFor(book));
        int? previous = null;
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
            if (catalog is not null && !string.IsNullOrWhiteSpace(chapter.Meta.System))
            {
                var system = catalog.Label(ReferencePointerKind.System, chapter.Meta.System);
                if (!string.IsNullOrWhiteSpace(system))
                    detail += " · " + system;
            }

            if (StoryDay(chapter.Meta.Date) is { } day)
            {
                if (previous is { } prior)
                    detail += " · " + Gap(prior, day);
                previous = day;
            }

            rows.Add(new StudioIndexRow(label!, detail, chapter.Id, Skewable: true));
        }

        if (rows.Count == 0)
            rows.Add(new StudioIndexRow("Time", "No chapters", null));
        return rows;
    }

    static string ChapterSpan(List<ChapterFacts> chapters) =>
        chapters.Count == 1
            ? chapters[0].Title
            : chapters.Count.ToString(CultureInfo.InvariantCulture) + " chapters";

    static int? StoryDay(string date)
    {
        var dot = date.IndexOf('.');
        if (dot <= 0 || dot >= date.Length - 1)
            return null;
        if (!int.TryParse(date[..dot], NumberStyles.Integer, CultureInfo.InvariantCulture, out var year))
            return null;
        if (!int.TryParse(date[(dot + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var day))
            return null;
        return (year * 365) + day;
    }

    static string Gap(int from, int to)
    {
        var days = to - from;
        if (days == 0)
            return "same day";
        if (days == 1)
            return "1 day later";
        if (days == -1)
            return "1 day earlier";
        if (days > 1)
            return days.ToString(CultureInfo.InvariantCulture) + " days later";
        return (-days).ToString(CultureInfo.InvariantCulture) + " days earlier";
    }

    static string Synopsis(string path)
    {
        if (!File.Exists(path))
            return "";
        string text;
        try
        {
            text = File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal);
        }
        catch
        {
            return "";
        }

        if (text.StartsWith("---", StringComparison.Ordinal))
        {
            var end = text.IndexOf("\n---", 3, StringComparison.Ordinal);
            if (end > 0)
                text = text[(end + 4)..];
        }

        var paragraph = new StringBuilder();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0)
            {
                if (paragraph.Length > 0)
                    break;
                continue;
            }

            if (line.StartsWith('#') || line.StartsWith('!') || line.StartsWith('|') || line.StartsWith('-') || line.StartsWith('*') || line.StartsWith('>'))
            {
                if (paragraph.Length > 0)
                    break;
                continue;
            }

            if (paragraph.Length > 0)
                paragraph.Append(' ');
            paragraph.Append(line);
            if (paragraph.Length > 280)
                break;
        }

        var value = paragraph.ToString();
        return value.Length > 280 ? value[..277] + "…" : value;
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

    static List<(string Label, List<ChapterFacts> Chapters, string? PagePath)> GroupPlaces(
        List<ChapterFacts> chapters,
        ReferencePointerCatalog catalog,
        ReferencePointerKind kind,
        Func<ManuscriptChapterMetadata, IEnumerable<string>> tokens)
    {
        var groups = new Dictionary<string, (string Label, List<ChapterFacts> Chapters, string? PagePath)>(StringComparer.OrdinalIgnoreCase);
        foreach (var chapter in chapters)
        {
            foreach (var token in tokens(chapter.Meta))
            {
                var key = catalog.Identity(kind, token);
                if (!groups.TryGetValue(key, out var row))
                {
                    catalog.TryGetPage(kind, token, out var page);
                    row = (catalog.Label(kind, token), [], page?.FilePath);
                }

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
