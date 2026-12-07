using System.Text.RegularExpressions;
using Novolis.Manuscript;

namespace BooksWriterStudio.Services;

/// <summary>
/// Rewrites issue Markdown so book/chapter/reference titles become in-app targets
/// the writer can open while editing in parallel.
/// </summary>
internal static partial class WorkIssueLinks
{
    public const string ChapterScheme = "novolis-chapter:";
    public const string ReferenceScheme = "novolis-reference:";

    [GeneratedRegex(@"\[([^\]]+)\]\(([^)]*)\)", RegexOptions.Compiled)]
    private static partial Regex MarkdownLink();

    /// <summary>
    /// Turns chapter/reference titles in Markdown links into <c>novolis-chapter:</c> /
    /// <c>novolis-reference:</c> targets against the open book.
    /// </summary>
    public static string Rewrite(string? markdown, BookInfo? book)
    {
        if (string.IsNullOrWhiteSpace(markdown) || book is null)
            return markdown ?? "";

        // Prefer resolving by link text (often the chapter/book title) even when href is a dead URL.
        return MarkdownLink().Replace(markdown, match =>
        {
            var text = match.Groups[1].Value.Trim();
            var href = match.Groups[2].Value.Trim();
            if (href.StartsWith(ChapterScheme, StringComparison.OrdinalIgnoreCase)
                || href.StartsWith(ReferenceScheme, StringComparison.OrdinalIgnoreCase))
                return match.Value;

            if (TryResolve(book, text, out var scheme, out var path)
                || TryResolve(book, href, out scheme, out path)
                || TryResolve(book, CandidateFromHref(href), out scheme, out path))
                return $"[{text}]({scheme}{Uri.EscapeDataString(path)})";

            return match.Value;
        });
    }

    public static bool TryParse(string? href, out string kind, out string path)
    {
        kind = "";
        path = "";
        if (string.IsNullOrWhiteSpace(href))
            return false;
        if (href.StartsWith(ChapterScheme, StringComparison.OrdinalIgnoreCase))
        {
            kind = "chapter";
            path = Uri.UnescapeDataString(href[ChapterScheme.Length..]);
            return path.Length > 0;
        }

        if (href.StartsWith(ReferenceScheme, StringComparison.OrdinalIgnoreCase))
        {
            kind = "reference";
            path = Uri.UnescapeDataString(href[ReferenceScheme.Length..]);
            return path.Length > 0;
        }

        return false;
    }

    /// <summary>
    /// Resolves a raw click target (scheme, URL, or title) against the open book.
    /// </summary>
    public static bool TryResolveTarget(BookInfo book, string? href, out string kind, out string path)
    {
        kind = "";
        path = "";
        if (TryParse(href, out kind, out path))
            return true;
        if (!TryResolve(book, href, out var scheme, out path)
            && !TryResolve(book, CandidateFromHref(href), out scheme, out path))
            return false;
        kind = scheme.StartsWith(ChapterScheme, StringComparison.OrdinalIgnoreCase) ? "chapter" : "reference";
        return true;
    }

    static string? CandidateFromHref(string? href)
    {
        if (string.IsNullOrWhiteSpace(href))
            return null;
        var raw = href.Trim();
        try
        {
            if (Uri.TryCreate(raw, UriKind.Absolute, out var uri))
            {
                var leaf = Path.GetFileNameWithoutExtension(uri.AbsolutePath.Replace('/', Path.DirectorySeparatorChar));
                if (!string.IsNullOrWhiteSpace(leaf))
                    return Uri.UnescapeDataString(leaf);
                if (!string.IsNullOrWhiteSpace(uri.Fragment))
                    return uri.Fragment.TrimStart('#').Replace('-', ' ');
            }
        }
        catch
        {
            // Fall through to path-like parsing.
        }

        var name = Path.GetFileNameWithoutExtension(raw.Replace('\\', '/'));
        return string.IsNullOrWhiteSpace(name) ? raw : name;
    }

    static bool TryResolve(BookInfo book, string? name, out string scheme, out string path)
    {
        scheme = "";
        path = "";
        if (string.IsNullOrWhiteSpace(name))
            return false;
        var needle = Normalize(name);

        foreach (var chapter in book.Chapters)
        {
            if (TitleMatches(chapter.Title, needle) || TitleMatches(chapter.Id, needle))
            {
                scheme = ChapterScheme;
                path = chapter.FilePath;
                return true;
            }
        }

        foreach (var set in book.References)
        {
            foreach (var file in set.Files)
            {
                if (TitleMatches(file.Title, needle)
                    || TitleMatches(Path.GetFileNameWithoutExtension(file.FilePath), needle))
                {
                    scheme = ReferenceScheme;
                    path = file.FilePath;
                    return true;
                }
            }
        }

        if (TitleMatches(book.Title, needle) && book.Chapters.Count > 0)
        {
            scheme = ChapterScheme;
            path = book.Chapters[0].FilePath;
            return true;
        }

        return false;
    }

    static bool TitleMatches(string? title, string needle)
    {
        if (string.IsNullOrWhiteSpace(title))
            return false;
        var a = Normalize(title);
        return a.Equals(needle, StringComparison.OrdinalIgnoreCase)
            || a.Contains(needle, StringComparison.OrdinalIgnoreCase)
            || needle.Contains(a, StringComparison.OrdinalIgnoreCase);
    }

    static string Normalize(string value) =>
        value.Trim().Replace('_', ' ').Replace('-', ' ');
}
