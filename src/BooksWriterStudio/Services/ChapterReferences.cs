using Novolis.Manuscript;

namespace BooksWriterStudio.Services;

/// <summary>Frontmatter pointers for the open chapter. The info box is rendered, never rewritten.</summary>
internal static class ChapterReferences
{
    static ReferencePointerCatalog? _catalog;
    static string _key = "";

    public static ReferencePointerCatalog Open(WriterSession session)
    {
        var roots = Roots(session);
        var key = string.Join("|", roots);
        if (_catalog is null || !string.Equals(_key, key, StringComparison.OrdinalIgnoreCase))
        {
            _key = key;
            _catalog = ReferencePointerCatalog.Load(roots);
        }

        return _catalog;
    }

    public static void Invalidate() => _catalog = null;

    public static void EnsureStubs(WriterSession session, ManuscriptChapterMetadata meta, string? infoBox)
    {
        Open(session).Bind(meta, infoBox, writeStubs: true);
        Invalidate();
    }

    public static IReadOnlyList<ReferenceHit> Hits(WriterSession session, ManuscriptChapterMetadata meta, string? infoBox)
    {
        var bound = Open(session).Bind(meta, infoBox, writeStubs: false);
        var hits = new List<ReferenceHit>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var reference in bound.References)
        {
            var key = string.IsNullOrWhiteSpace(reference.FilePath)
                ? reference.Kind + ":" + reference.Token
                : reference.FilePath;
            if (!seen.Add(key))
                continue;
            hits.Add(new ReferenceHit(
                reference.Label,
                reference.Kind.ToString(),
                reference.Resolved ? reference.Token : "Unresolved",
                reference.FilePath ?? ""));
        }

        foreach (var note in bound.Notes)
        {
            if (note.StartsWith("Unresolved ", StringComparison.Ordinal))
                continue;
            hits.Add(new ReferenceHit(note, "Check", "", ""));
        }

        return hits;
    }

    public static string Dateline(WriterSession session, ManuscriptChapterMetadata meta, string? infoBox)
    {
        var catalog = Open(session);
        var lines = QuoteClock.ReaderLines(infoBox, meta, (kind, token) => catalog.Label(kind, token));
        return string.Join(" · ", lines);
    }

    static IReadOnlyList<string> Roots(WriterSession session)
    {
        var book = session.SelectedBook;
        if (book is null)
            return [];
        return ReferencePointerCatalog.ContainersFor(book).ToArray();
    }
}
