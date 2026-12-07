using Novolis.Manuscript;

namespace BooksWriterStudio.Services;

/// <summary>Source stays intact. Only reader-facing projections strip authoring markup.</summary>
internal static class ChapterDraft
{
    public static (ManuscriptChapterMetadata Meta, string Source) Open(string source)
    {
        var (meta, _, _) = ManuscriptMetadata.Parse(source.ReplaceLineEndings("\n"));
        return (meta, source);
    }

    // Older Studio versions only wrote prose to the recovery store. Reattach
    // that version's prefix once; new source snapshots use a separate store.
    public static string RestoreLegacySnapshot(string diskText, string snapshot)
    {
        if (snapshot == diskText)
            return diskText;
        var normalized = diskText.ReplaceLineEndings("\n");
        var body = LegacyProse(normalized);
        if (body == snapshot.ReplaceLineEndings("\n"))
            return diskText;
        var cut = normalized.Length - body.Length;
        var originalCut = 0;
        for (var i = 0; i < cut; i++)
        {
            if (diskText[originalCut++] == '\r' && originalCut < diskText.Length && diskText[originalCut] == '\n')
                originalCut++;
        }
        return diskText[..originalCut] + snapshot;
    }

    public static string ForReading(
        string source,
        bool includeDateline = true,
        ReferencePointerCatalog? catalog = null)
    {
        Func<ReferencePointerKind, string, string?>? names = catalog is null
            ? null
            : (kind, token) => catalog.Label(kind, token);
        var chapter = BookPrintAssembler.FromChapterMarkdown(source.ReplaceLineEndings("\n"), names: names);
        chapter = chapter with { BodyMarkdown = WithoutAuthorBoxes(chapter.BodyMarkdown) };
        var book = new BookPrintDocument(chapter.Id, new BookPrintCover(chapter.Title, null, null, null, null), [chapter], false);
        return BookPrintAssembler.AssembleMarkdown(book, includePublicDateline: includeDateline);
    }

    static string WithoutAuthorBoxes(string body)
    {
        var lines = new List<string>();
        var omitQuote = false;
        var fence = "";
        foreach (var line in body.Split('\n'))
        {
            var text = line.TrimStart(' ');
            var marker = text.Length > 0 && text[0] is '`' or '~'
                ? text[..(text.Length - text.TrimStart(text[0]).Length)]
                : "";
            if (fence.Length > 0)
            {
                if (text.TrimEnd() == marker && marker.StartsWith(fence, StringComparison.Ordinal))
                    fence = "";
                lines.Add(line);
                continue;
            }
            if (line.Length - text.Length < 4 && marker.Length >= 3)
                fence = marker;
            if (line.Length - text.Length < 4 && text.StartsWith('>'))
            {
                var quote = text[1..].TrimStart(' ');
                if (quote.StartsWith("[!", StringComparison.Ordinal))
                {
                    var end = quote.IndexOf(']');
                    omitQuote = end > 2 && quote[2..end].ToLowerInvariant() is "notes" or "tags" or "status" or "editors-notes";
                }
                if (omitQuote)
                    continue;
            }
            else
            {
                omitQuote = false;
            }
            lines.Add(line);
        }
        return string.Join('\n', lines);
    }

    public static string Dateline(ManuscriptChapterMetadata meta)
    {
        var parts = new[] { meta.Pov, meta.Location, meta.Date, meta.Time }
            .Where(static part => !string.IsNullOrWhiteSpace(part))
            .Select(static part => part!.Trim());
        return string.Join(" · ", parts);
    }

    static string LegacyProse(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var i = 0;
        while (i < lines.Length && string.IsNullOrWhiteSpace(lines[i]))
            i++;
        if (i < lines.Length && lines[i].Trim() == "---")
        {
            i++;
            while (i < lines.Length && lines[i].Trim() != "---")
                i++;
            if (i < lines.Length)
                i++;
        }

        while (i < lines.Length && string.IsNullOrWhiteSpace(lines[i]))
            i++;
        if (i < lines.Length && lines[i].TrimStart().StartsWith('#'))
        {
            i++;
            if (i < lines.Length && lines[i].Length == 0)
                i++;
        }

        while (i < lines.Length && lines[i].TrimStart().StartsWith('>'))
            i++;
        while (i < lines.Length && lines[i].Length == 0)
            i++;
        return string.Join('\n', lines.Skip(i));
    }
}
