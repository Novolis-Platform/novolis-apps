using Novolis.Manuscript;

namespace BooksWriterStudio.Services;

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

    /// <summary>The page body for the column, with local pictures pointed at their files.</summary>
    public static string ReadForPreview(string path)
    {
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch
        {
            return string.Empty;
        }

        var body = StripFrontMatter(text).Trim();
        var directory = Path.GetDirectoryName(path);
        if (string.IsNullOrWhiteSpace(directory))
            return body;
        return ImageLink.Replace(body, match => LocalImage(directory, match));
    }

    static string StripFrontMatter(string text)
    {
        var normalized = text.TrimStart('\uFEFF').Replace("\r\n", "\n");
        if (!normalized.StartsWith("---\n", StringComparison.Ordinal))
            return text;
        var end = normalized.IndexOf("\n---", 3, StringComparison.Ordinal);
        return end < 0 ? text : normalized[(end + 4)..];
    }

    static string LocalImage(string directory, System.Text.RegularExpressions.Match match)
    {
        var target = match.Groups[2].Value.Trim().Trim('<', '>');
        if (target.Contains("://", StringComparison.Ordinal) || target.StartsWith('#') || Path.IsPathRooted(target))
            return match.Value;
        var full = Path.GetFullPath(Path.Combine(directory, target.Replace('/', Path.DirectorySeparatorChar)));
        if (!File.Exists(full))
            return match.Value;
        return match.Groups[1].Value + new Uri(full).AbsoluteUri + match.Groups[3].Value;
    }

    static readonly System.Text.RegularExpressions.Regex ImageLink = new(@"(!\[[^\]]*\]\()([^)\s]+)(\))", System.Text.RegularExpressions.RegexOptions.Compiled);

    static string Excerpt(string text, int index)
    {
        var start = Math.Max(0, index - 40);
        var length = Math.Min(text.Length - start, 160);
        var slice = text.Substring(start, length).Replace('\n', ' ').Replace('\r', ' ').Trim();
        return slice;
    }
}
