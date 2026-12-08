using Avalonia.Threading;
using BooksWriterStudio.Services;
using BooksWriterStudio.Ui;
using Novolis.Manuscript;

namespace BooksWriterStudio.Shell;

internal sealed class ReadingScreen
{
    readonly WriterShell _shell;
    readonly DispatcherTimer _refs = new() { Interval = TimeSpan.FromMilliseconds(250) };
    IndexLens _lens = IndexLens.People;
    string _query = "";
    string? _canonPage;

    public ReadingScreen(WriterShell shell)
    {
        _shell = shell;
        Pane = new ReadAnythingPane();
    }

    public ReadAnythingPane Pane { get; }

    /// <summary>Chapter page open in the editor's room. Empty until a name is chosen.</summary>
    public string? OpenPath { get; private set; }

    public string? OpenReading { get; private set; }

    public IndexLens Lens => _lens;

    public string? CanonReading { get; private set; }

    public void ClearReading()
    {
        OpenPath = null;
        OpenReading = null;
    }

    public void Wire()
    {
        _shell.Surface.SpeakRequested += async (_, _) => await SpeakAsync();
        _shell.Surface.LookupRequested += (_, _) => ToggleChapterPage();
        _shell.Surface.ChartRequested += (_, _) => ToggleJourney();
        _shell.Surface.CanonProblemsRequested += (_, _) =>
        {
            _lens = IndexLens.Problems;
            ShowIndex();
        };
        _shell.Surface.ChartNeighborsRequested += (_, _) =>
        {
            _shell.View.ChartNeighbors = !_shell.View.ChartNeighbors;
            _shell.Pages.Show();
        };
        _shell.Surface.LookupQueryRequested += (_, query) => ShowLookup(query);
        _shell.Surface.ReferenceChosen += (_, hit) =>
        {
            if (string.IsNullOrWhiteSpace(hit.FilePath))
                return;
            var sheet = ReferenceLookup.ReadForPreview(hit.FilePath);
            if (_shell.View.Place == StudioPlace.Lookup)
            {
                ShowLookup(_query, sheet);
                return;
            }

            OpenPath = hit.FilePath;
            OpenReading = sheet;
            _shell.View.Room = EditorRoom.ChapterPage;
            _shell.View.JourneyFact = "";
            _shell.View.Place = StudioPlace.Page;
            _shell.Pages.Show();
        };
        _shell.Surface.ReadAnythingRequested += (_, _) => SetReadAnything(true);
        Pane.CloseRequested += (_, _) => SetReadAnything(false);
        Pane.SpeakRequested += async (_, _) => await SpeakAsync();
        _refs.Tick += (_, _) =>
        {
            _refs.Stop();
            if (_shell.View.Place == StudioPlace.Page && !_shell.View.FocusMode)
                _shell.Surface.UpdateReferences(ChapterHits(), OpenPath);
        };
        _shell.Surface.IndexRequested += (_, _) =>
        {
            if (_shell.View.Room == EditorRoom.Canon)
            {
                _shell.View.Room = EditorRoom.Draft;
                _shell.Pages.Show();
                return;
            }

            _lens = IndexLens.People;
            _canonPage = null;
            CanonReading = null;
            ShowIndex();
        };
        _shell.Surface.LensRequested += (_, lens) =>
        {
            _lens = lens;
            _canonPage = null;
            CanonReading = null;
            ShowIndex();
        };
        _shell.Surface.DatesSkewed += (_, request) => SkewDates(request);
        _shell.Surface.IndexRowChosen += (_, row) =>
        {
            if (string.IsNullOrWhiteSpace(row.PagePath))
                return;
            if (string.Equals(_canonPage, row.PagePath, StringComparison.OrdinalIgnoreCase))
            {
                _canonPage = null;
                CanonReading = null;
            }
            else
            {
                _canonPage = row.PagePath;
                CanonReading = ReferenceLookup.ReadForPreview(row.PagePath);
            }

            _shell.View.Room = EditorRoom.Canon;
            _shell.Pages.Show();
        };
    }

    public async Task SpeakAsync()
    {
        var text = _shell.View.ReadAnything ? Pane.DocumentText : _shell.Editor.Control.SelectedText;
        if (string.IsNullOrWhiteSpace(text))
        {
            _shell.Feedback.FlashWarning(_shell.View.ReadAnything ? "Paste or open text to speak." : "Select text to speak.");
            return;
        }

        try
        {
            await _shell.Speech.SpeakAsync(text);
            _shell.Feedback.Flash(_shell.View.ReadAnything ? "Speaking read-anything document…" : "Speaking selection…");
        }
        catch (Exception ex)
        {
            _shell.Feedback.FlashError(ex.Message);
        }
    }

    public void SetReadAnything(bool enabled)
    {
        _shell.View.ReadAnything = enabled;
        if (enabled)
            ShowLookup(_query, readAnything: true);
        else
            ShowLookup(_query);
    }

    public void ToggleChapterPage()
    {
        if (_shell.Session.SelectedBook is null)
        {
            _shell.Feedback.FlashWarning("Enter a book first.");
            return;
        }

        if (_shell.View.Room == EditorRoom.ChapterPage)
        {
            _shell.View.Room = EditorRoom.Draft;
            ClearReading();
            _shell.Pages.Show();
            return;
        }

        if (string.IsNullOrWhiteSpace(OpenReading))
            return;

        _shell.View.Room = EditorRoom.ChapterPage;
        _shell.View.JourneyFact = "";
        _shell.Pages.DismissOverlays();
        _shell.Pages.Show();
    }

    public void ToggleJourney()
    {
        if (_shell.Session.SelectedBook is null)
        {
            _shell.Feedback.FlashWarning("Enter a book first.");
            return;
        }

        if (_shell.View.Room == EditorRoom.Journey)
        {
            _shell.View.Room = EditorRoom.Draft;
            _shell.View.JourneyFact = "";
        }
        else
        {
            _shell.View.Room = EditorRoom.Journey;
            _shell.View.JourneyFact = "";
            _shell.Pages.DismissOverlays();
        }

        _shell.Pages.Show();
    }

    public void Schedule()
    {
        if (_shell.View.Place != StudioPlace.Page || _shell.View.FocusMode)
            return;
        _refs.Stop();
        _refs.Start();
    }

    public IReadOnlyList<ReferenceHit> Hits(string query) =>
        string.IsNullOrWhiteSpace(query) ? [] : ReferenceLookup.Search(_shell.Session.SelectedBook, query);

    public IReadOnlyList<ReferenceHit> ChapterHits() =>
        ChapterReferences.Hits(_shell.Session, _shell.Content.Metadata, _shell.Content.InfoBox);

    public string PassageQuery()
    {
        var selected = _shell.Editor.Control.SelectedText.Trim();
        if (selected.Length > 0)
        {
            var token = selected.Split([' ', '\n', '\r', '\t', '“', '”', '"'], StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(token) && token.Length >= 4)
                return token;
        }

        var word = WordAt(_shell.Editor.Control.Text ?? string.Empty, _shell.Editor.Control.CaretOffset);
        if (word.Length >= 4)
            return word;
        return _shell.Content.Metadata.Location?.Trim() ?? string.Empty;
    }

    public void ShowLookup(string query, string? reading = null, bool readAnything = false)
    {
        _query = query;
        _shell.View.Place = StudioPlace.Lookup;
        var prose = _shell.Editor.Control.Text ?? string.Empty;
        if (prose.Length > 280)
            prose = prose[..280];
        _shell.Surface.ShowLookup(new LookupPresentation
        {
            Query = query,
            Prose = prose,
            Hits = Hits(query),
            Reading = reading,
            ReadAnything = readAnything,
        }, readAnything ? Pane : null);
    }

    void SkewDates(DateSkewRequest request)
    {
        var book = _shell.Session.SelectedBook;
        if (book is null || request.Days == 0)
            return;
        var start = -1;
        for (var i = 0; i < book.Chapters.Count; i++)
        {
            if (book.Chapters[i].Id == request.ChapterId)
            {
                start = i;
                break;
            }
        }

        if (start < 0)
            return;
        if (request.BeforeChapter && start == 0)
        {
            _shell.Feedback.Flash("Nothing sits before this chapter.");
            return;
        }

        var from = request.BeforeChapter ? 0 : start;
        var until = request.BeforeChapter ? start : book.Chapters.Count;
        _shell.Session.FileWatcher.Stop();
        try
        {
            for (var i = from; i < until; i++)
            {
                var chapter = book.Chapters[i];
                var open = string.Equals(_shell.Session.SelectedChapter?.FilePath, chapter.FilePath, StringComparison.OrdinalIgnoreCase);
                var source = open ? _shell.Session.EditorText : File.ReadAllText(chapter.FilePath);
                var next = FtlTransit.ShiftFrontmatter(source, request.Days);
                if (next == source)
                    continue;
                File.WriteAllText(chapter.FilePath, next);
                if (open)
                    _shell.Editor.LoadSource(next, next);
            }
        }
        finally
        {
            if (_shell.Session.SelectedChapter is { } current)
                _shell.Session.FileWatcher.Watch(current.FilePath);
        }

        var count = Math.Abs(request.Days);
        var word = count == 1 ? "day" : "days";
        var number = count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var direction = request.Days > 0 ? "forward " : "back ";
        var where = request.BeforeChapter
            ? "Earlier chapters moved " + direction + number + " " + word + ". This chapter stayed."
            : "This chapter and later dates moved " + direction + number + " " + word + ".";
        _shell.Feedback.Flash(where);
        ShowIndex();
    }

    public IReadOnlyList<StudioIndexRow> Rows(BookInfo book)
    {
        IReadOnlyList<string>? unplaced = null;
        if (_lens == IndexLens.Places && _shell.Session.SelectedChapter is not null)
            unplaced = JourneyChartSource.For(_shell.Session, neighbors: false).Unplaced;
        return IndexCatalog.Build(book, _lens, unplaced);
    }

    public void ShowIndex()
    {
        if (_shell.Session.SelectedBook is null)
        {
            _shell.Feedback.FlashWarning("Enter a book first.");
            return;
        }

        _shell.View.Room = EditorRoom.Canon;
        _shell.View.Place = StudioPlace.Page;
        _shell.Pages.DismissOverlays();
        _shell.Pages.Show();
    }

    public void StopTimer() => _refs.Stop();

    static string WordAt(string text, int offset)
    {
        if (text.Length == 0)
            return string.Empty;
        offset = Math.Clamp(offset, 0, text.Length);
        var start = Math.Min(offset, text.Length - 1);
        while (start > 0 && char.IsLetterOrDigit(text[start - 1]))
            start--;
        var end = start;
        while (end < text.Length && char.IsLetterOrDigit(text[end]))
            end++;
        return text[start..end];
    }
}
