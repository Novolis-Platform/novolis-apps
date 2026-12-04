using Novolis.Manuscript;

namespace BooksWriterStudio.Services;

internal sealed record ReferenceHit(string Title, string SetTitle, string Excerpt, string FilePath);

/// <summary>Search over the book's reference sets.</summary>
internal static class ReferenceLookup
{
    public static IReadOnlyList<ReferenceHit> Search(BookInfo? book, string query)
    {
        if (book is null || string.IsNullOrWhiteSpace(query))
            return [];

        var hits = new List<ReferenceHit>();
        foreach (var set in book.References)
        {
            foreach (var file in set.Files)
            {
                if (!File.Exists(file.FilePath))
                    continue;
                string text;
                try
                {
                    text = File.ReadAllText(file.FilePath);
                }
                catch
                {
                    continue;
                }

                var index = text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
                if (index < 0)
                    continue;
                hits.Add(new ReferenceHit(file.Title, set.Title, Excerpt(text, index), file.FilePath));
            }
        }

        return hits;
    }

    public static string Read(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch
        {
            return string.Empty;
        }
    }

    static string Excerpt(string text, int index)
    {
        var start = Math.Max(0, index - 40);
        var length = Math.Min(text.Length - start, 160);
        var slice = text.Substring(start, length).Replace('\n', ' ').Replace('\r', ' ').Trim();
        return slice;
    }
}
