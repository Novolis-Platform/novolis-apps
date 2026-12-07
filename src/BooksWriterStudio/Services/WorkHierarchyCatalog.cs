using Novolis.Manuscript;

namespace BooksWriterStudio.Services;

/// <summary>
/// Hierarchy label candidates inferred from the manuscript domain in the selected library.
/// Nothing is stored locally — GitHub is updated only when Labels admin confirms upsert.
/// </summary>
internal static class WorkHierarchyCatalog
{
    public const string UniversePrefix = "Universe - ";
    public const string SeriesPrefix = "Series - ";
    public const string BookPrefix = "Book";

    public static WorkHierarchyCandidates Infer(WriterSession session)
    {
        var universes = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var series = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var books = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in session.Series)
        {
            series.Add(SeriesLabel(entry.Title));
            if (TryUniverseTitle(entry.DirectoryPath, out var universe))
                universes.Add(UniverseLabel(universe));
            var index = 1;
            foreach (var book in entry.Books)
            {
                books.Add(BookLabel(book.Title, index));
                index++;
            }
        }

        foreach (var book in session.StandaloneBooks)
            books.Add(BookLabel(book.Title, number: null));

        return new WorkHierarchyCandidates(universes.ToArray(), series.ToArray(), books.ToArray());
    }

    public static string? BookLabelFor(BookInfo book, SeriesInfo? series)
    {
        if (series is not null)
        {
            var index = 1;
            foreach (var entry in series.Books)
            {
                if (string.Equals(entry.Id, book.Id, StringComparison.OrdinalIgnoreCase))
                    return BookLabel(book.Title, index);
                index++;
            }
        }

        return BookLabel(book.Title, number: null);
    }

    public static string SeriesLabelFor(SeriesInfo series) => SeriesLabel(series.Title);

    public static string? UniverseLabelFor(SeriesInfo? series)
    {
        if (series is null || !TryUniverseTitle(series.DirectoryPath, out var title))
            return null;
        return UniverseLabel(title);
    }

    public static string UniverseLabel(string title) => UniversePrefix + title.Trim();

    public static string SeriesLabel(string title) => SeriesPrefix + title.Trim();

    public static string BookLabel(string title, int? number)
    {
        var name = string.IsNullOrWhiteSpace(title) ? "Book" : title.Trim();
        return number is > 0 ? $"Book {number}: {name}" : $"Book: {name}";
    }

    public static IReadOnlyList<WorkLabelSyncRow> UpsertPlan(WorkHierarchyCandidates candidates) =>
        candidates.Universes.Select(label => new WorkLabelSyncRow(label, "Upsert hierarchy"))
            .Concat(candidates.Series.Select(label => new WorkLabelSyncRow(label, "Upsert hierarchy")))
            .Concat(candidates.Books.Select(label => new WorkLabelSyncRow(label, "Upsert hierarchy")))
            .ToArray();

    static bool TryUniverseTitle(string seriesDirectory, out string title)
    {
        title = "";
        try
        {
            var parent = Directory.GetParent(seriesDirectory);
            if (parent is null)
                return false;
            var yaml = Path.Combine(parent.FullName, "universe.yaml");
            if (!File.Exists(yaml))
            {
                // Fiction/{universeId}/{seriesId} — use folder name when yaml is absent.
                if (parent.Parent is { Name: "Fiction" })
                {
                    title = parent.Name;
                    return !string.IsNullOrWhiteSpace(title);
                }

                return false;
            }

            foreach (var line in File.ReadLines(yaml))
            {
                var trimmed = line.Trim();
                if (!trimmed.StartsWith("title:", StringComparison.OrdinalIgnoreCase))
                    continue;
                title = trimmed["title:".Length..].Trim().Trim('"', '\'');
                return title.Length > 0;
            }

            title = parent.Name;
            return title.Length > 0;
        }
        catch
        {
            return false;
        }
    }
}

internal sealed record WorkHierarchyCandidates(
    IReadOnlyList<string> Universes,
    IReadOnlyList<string> Series,
    IReadOnlyList<string> Books);