using System.Text;
using BooksWriterStudio.Ui;
using Novolis.Manuscript;
using Novolis.Manuscript.Protocol;

namespace BooksWriterStudio.Services;

/// <summary>Derives rail, status, editorial notes and packet content from the same raw draft.</summary>
internal sealed class BookContent(WriterSession session, SpellService spell)
{
    sealed record SavedChapter(long Length, DateTime ModifiedUtc, ManuscriptChapterMetadata Metadata, int Words);
    readonly Dictionary<string, SavedChapter> _saved = new(StringComparer.Ordinal);
    BookInfo? _cachedBook;
    int _otherChapterWords;
    public int ChapterWords { get; private set; }
    public int BookWords => session.SelectedBook is null ? 0 : _otherChapterWords + ChapterWords;
    public ManuscriptChapterMetadata Metadata { get; private set; } = new();

    /// <summary>Quote block under the heading. Not part of <see cref="Metadata"/>.</summary>
    public string InfoBox { get; private set; } = "";

    public IReadOnlyList<string> Issues { get; private set; } = [];

    public void LoadDictionary(string? path) => spell.TryLoad(path);

    public void UpdateSource(string source)
    {
        session.EditorText = source;
        session.MarkDirty();
        var read = ManuscriptMetadata.Read(source.ReplaceLineEndings("\n"));
        Metadata = read.Meta;
        InfoBox = read.InfoBox;
        Issues = ChapterSourceValidation.Validate(source);
        ChapterWords = ManuscriptMetadata.CountWords(source);
    }

    public IReadOnlyList<string> ChapterNotes()
    {
        var notes = new List<string>(Issues);
        var lineNo = 0;
        foreach (var line in session.EditorText.Replace("\r\n", "\n").Split('\n'))
        {
            lineNo++;
            if (line.Contains("TK", StringComparison.Ordinal) || line.Contains("TODO", StringComparison.Ordinal))
                notes.Add($"Line {lineNo}: TK");
        }
        foreach (var word in spell.FindMisspellings(session.EditorText).Take(6))
            notes.Add($"Unfamiliar word · {word}");
        return notes;
    }

    // Visit other files when presenting a page, never when the writer types.
    public List<ChapterLine> ChapterLines(ChapterInfo? current)
    {
        if (!ReferenceEquals(_cachedBook, session.SelectedBook))
        {
            _cachedBook = session.SelectedBook;
            _saved.Clear();
        }
        var rows = new List<ChapterLine>();
        _otherChapterWords = 0;
        var number = 0;
        var appendix = 0;
        foreach (var chapter in session.SelectedBook?.Chapters ?? [])
        {
            var active = chapter.FilePath == current?.FilePath;
            var meta = Metadata;
            if (!active)
            {
                var saved = Saved(chapter.FilePath);
                _otherChapterWords += saved.Words;
                meta = saved.Metadata;
            }
            var when = string.Join(" · ", new[] { meta.Date, meta.Time }.Where(part => !string.IsNullOrWhiteSpace(part)));
            var numbered = ChapterInsertionService.IsNumberedChapter(chapter);
            var label = numbered ? (++number).ToString("00") : chapter.Kind == ChapterKind.Appendix ? $"A{++appendix:00}" : "";
            rows.Add(new ChapterLine(label, string.IsNullOrWhiteSpace(meta.Title) ? chapter.Title : meta.Title,
                chapter.Id, active, meta.Pov ?? "", meta.Location ?? "", when.Length == 0 ? "No date" : when,
                meta.Status ?? "", chapter.FilePath, numbered));
        }
        return rows;
    }

    SavedChapter Saved(string path)
    {
        _saved.TryGetValue(path, out var cached);
        try
        {
            var file = new FileInfo(path);
            if (file.Exists)
            {
                if (cached is not null && cached.Length == file.Length && cached.ModifiedUtc == file.LastWriteTimeUtc)
                    return cached;
                var source = File.ReadAllText(path);
                return _saved[path] = new(file.Length, file.LastWriteTimeUtc,
                    ChapterDraft.Open(source).Meta, ManuscriptMetadata.CountWords(source));
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        // A temporarily inaccessible neighbor must not block editing. Retry on the next visit.
        return cached ?? new(0, default, new(), 0);
    }

    public string PacketMarkdown(IEnumerable<ChapterInfo> chapters, bool includeDateline)
    {
        var builder = new StringBuilder();
        var catalog = ChapterReferences.Open(session);
        foreach (var chapter in chapters)
        {
            if (session.SelectedChapter?.FilePath == chapter.FilePath)
                builder.AppendLine(ChapterDraft.ForReading(session.EditorText, includeDateline, catalog));
            else if (File.Exists(chapter.FilePath))
                builder.AppendLine(ChapterDraft.ForReading(File.ReadAllText(chapter.FilePath), includeDateline, catalog));
            builder.AppendLine();
        }
        var markdown = builder.ToString().Trim();
        return markdown.Length == 0 ? "# Empty\n" : markdown;
    }
}
