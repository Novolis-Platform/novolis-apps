using System.Globalization;
using Novolis.Manuscript;
using Novolis.Manuscript.Metrics;

namespace BooksWriterStudio.Services;

internal enum IndexLens
{
    Problems,
    People,
    Places,
    Time,
}

internal sealed record StudioIndexRow(string Title, string Detail, string? ChapterId);

/// <summary>Book-level lenses: problems, people, places, and story time.</summary>
internal static class IndexCatalog
{
    public static IReadOnlyList<StudioIndexRow> Build(BookInfo book, IndexLens lens)
    {
        var chapters = ReadChapters(book);
        return lens switch
        {
            IndexLens.People => People(book, chapters),
            IndexLens.Places => Places(chapters),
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
        CharacterSliceReport? report = null;
        try
        {
            report = ManuscriptCharacterSlices.Build(book);
        }
        catch
        {
            report = null;
        }

        if (report is not null)
        {
            foreach (var pair in report.Characters.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
            {
                var appearances = pair.Value.Pov.Concat(pair.Value.Characters)
                    .Select(static appearance => appearance.FileName)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();
                var pov = pair.Value.Pov
                    .Select(static appearance => appearance.FileName)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();
                rows.Add(new StudioIndexRow(
                    pair.Key,
                    $"POV in {pov.ToString(CultureInfo.InvariantCulture)} · appears in {appearances.ToString(CultureInfo.InvariantCulture)}",
                    null));
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var appearance in pair.Value.Pov.Concat(pair.Value.Characters))
                {
                    if (!seen.Add(appearance.FileName + "\n" + pair.Key))
                        continue;
                    rows.Add(new StudioIndexRow(
                        appearance.Title,
                        appearance.PovNames.Contains(pair.Key, StringComparer.OrdinalIgnoreCase) ? "POV" : "Appears",
                        ChapterId(chapters, appearance.FileName)));
                }
            }
        }

        if (rows.Count == 0)
            rows.Add(new StudioIndexRow(book.Title, "No people in the datelines yet", null));
        return rows;
    }

    static List<StudioIndexRow> Places(List<ChapterFacts> chapters)
    {
        var rows = new List<StudioIndexRow>();
        foreach (var group in chapters
                     .Where(c => !string.IsNullOrWhiteSpace(c.Meta.Location))
                     .GroupBy(c => c.Meta.Location!.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            var titles = string.Join(", ", group.Select(c => c.Title));
            rows.Add(new StudioIndexRow(group.Key, titles, group.First().Id));
        }

        foreach (var system in chapters
                     .Where(c => !string.IsNullOrWhiteSpace(c.Meta.System))
                     .GroupBy(c => c.Meta.System!.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            rows.Add(new StudioIndexRow(system.Key, "System", system.First().Id));
        }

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

    static string? ChapterId(List<ChapterFacts> chapters, string fileName) =>
        chapters.FirstOrDefault(c => c.FileName.Equals(fileName, StringComparison.OrdinalIgnoreCase))?.Id;

    sealed record ChapterFacts(string Id, string FileName, string Title, ManuscriptChapterMetadata Meta, string Text);
}
