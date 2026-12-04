using Novolis.Manuscript;

namespace BooksWriterStudio.Services;

/// <summary>Keeps the callout block out of the writing column and puts it back on save.</summary>
internal static class ChapterDraft
{
    public static (ManuscriptChapterMetadata Meta, string Body) Open(string diskText)
    {
        var text = diskText ?? string.Empty;
        var (meta, _, _) = ManuscriptMetadata.Parse(text);
        return (meta, Prose(text));
    }

    /// <summary>Text before the prose: YAML fence, heading, and dateline quotes. Empty when the file is already prose.</summary>
    public static string Preamble(string diskText)
    {
        var normalized = (diskText ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal);
        var body = Prose(normalized);
        if (body.Length == 0)
            return normalized;
        var index = normalized.LastIndexOf(body, StringComparison.Ordinal);
        return index < 0 ? string.Empty : normalized[..index];
    }

    public static string Compose(string editorBody, ManuscriptChapterMetadata meta) =>
        ManuscriptMetadata.ApplyCallouts(editorBody ?? string.Empty, meta);

    /// <summary>Reading and print text: author notes, status, and tags stay out.</summary>
    public static string ForReading(string composed)
    {
        var lines = (composed ?? string.Empty).Replace("\r\n", "\n").Split('\n');
        return string.Join(
            '\n',
            lines.Where(static line =>
            {
                var trimmed = line.Trim();
                return !trimmed.StartsWith("> [!notes]", StringComparison.OrdinalIgnoreCase)
                    && !trimmed.StartsWith("> [!status]", StringComparison.OrdinalIgnoreCase)
                    && !trimmed.StartsWith("> [!tags]", StringComparison.OrdinalIgnoreCase);
            }));
    }

    public static string Dateline(ManuscriptChapterMetadata meta)
    {
        var parts = new[] { meta.Pov, meta.Location, meta.Date, meta.Time }
            .Where(static part => !string.IsNullOrWhiteSpace(part))
            .Select(static part => part!.Trim());
        return string.Join(" · ", parts);
    }

    static string Prose(string text)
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
