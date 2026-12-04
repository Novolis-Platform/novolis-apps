using Avalonia.Threading;
using BooksWriterStudio.Services;
using BooksWriterStudio.Ui;

namespace BooksWriterStudio;

internal sealed partial class MainWindow
{
    readonly ReadAnythingPane _readAnything = new();
    readonly DispatcherTimer _refsTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    bool _readAnythingMode;
    bool _refsOpen;
    IndexLens _indexLens = IndexLens.Problems;
    string _lookupQuery = "";

    void WireReading()
    {
        _surface.SpeakRequested += async (_, _) => await SpeakAsync();
        _surface.LookupRequested += (_, _) => ToggleReferences();
        _surface.LookupQueryRequested += (_, query) => ShowLookup(query);
        _surface.ReferenceChosen += (_, hit) => ShowLookup(_lookupQuery, ReferenceLookup.Read(hit.FilePath));
        _surface.ReadAnythingRequested += (_, _) => SetReadAnythingMode(true);
        _readAnything.CloseRequested += (_, _) => SetReadAnythingMode(false);
        _readAnything.SpeakRequested += async (_, _) => await SpeakAsync();
        _refsTimer.Tick += (_, _) =>
        {
            _refsTimer.Stop();
            if (_refsOpen && _place == StudioPlace.Page)
                _surface.UpdateReferences(LookupHits(PassageQuery()), null);
        };
        _surface.IndexRequested += (_, _) => ShowIndex();
        _surface.LensRequested += (_, lens) =>
        {
            _indexLens = lens;
            ShowIndex();
        };
        _surface.IndexRowChosen += async (_, row) =>
        {
            if (row.ChapterId is not null && _session.SelectedBook?.Chapters.FirstOrDefault(c => c.Id == row.ChapterId) is { } chapter)
            {
                _checkOpen = _indexLens == IndexLens.Problems;
                await LoadChapterAsync(chapter, skipSavePrompt: false);
            }
        };
    }

    async Task SpeakAsync()
    {
        var text = _readAnythingMode ? _readAnything.DocumentText : _editor.SelectedText;
        if (string.IsNullOrWhiteSpace(text))
        {
            _feedback.FlashWarning(_readAnythingMode ? "Paste or open text to speak." : "Select text to speak.");
            return;
        }
        try
        {
            await _speech.SpeakAsync(text);
            _feedback.Flash(_readAnythingMode ? "Speaking read-anything document…" : "Speaking selection…");
        }
        catch (Exception ex)
        {
            _feedback.FlashError(ex.Message);
        }
    }

    void SetReadAnythingMode(bool enabled)
    {
        _readAnythingMode = enabled;
        if (enabled)
            ShowLookup(_lookupQuery, readAnything: true);
        else
            ShowLookup(_lookupQuery);
    }

    void ToggleReferences()
    {
        if (_session.SelectedBook is null)
        {
            _feedback.FlashWarning("Enter a book first.");
            return;
        }

        _refsOpen = !_refsOpen;
        if (_refsOpen)
        {
            _previewOpen = false;
            DismissFlags();
        }

        ShowPage();
    }

    void ScheduleReferences()
    {
        if (!_refsOpen || _place != StudioPlace.Page)
            return;
        _refsTimer.Stop();
        _refsTimer.Start();
    }

    IReadOnlyList<ReferenceHit> LookupHits(string query) =>
        string.IsNullOrWhiteSpace(query) ? [] : ReferenceLookup.Search(_session.SelectedBook, query);

    string PassageQuery()
    {
        var selected = _editor.SelectedText.Trim();
        if (selected.Length > 0)
        {
            var token = selected.Split([' ', '\n', '\r', '\t', '“', '”', '"'], StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(token) && token.Length >= 4)
                return token;
        }

        var word = WordAt(_editor.Text ?? string.Empty, _editor.CaretOffset);
        if (word.Length >= 4)
            return word;
        return _content.Metadata.Location?.Trim() ?? string.Empty;
    }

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

    void ShowLookup(string query, string? reading = null, bool readAnything = false)
    {
        _lookupQuery = query;
        _place = StudioPlace.Lookup;
        var hits = LookupHits(query);
        var prose = _editor.Text ?? string.Empty;
        if (prose.Length > 280)
            prose = prose[..280];
        _surface.ShowLookup(new LookupPresentation
        {
            Query = query,
            Prose = prose,
            Hits = hits,
            Reading = reading,
            ReadAnything = readAnything,
        }, readAnything ? _readAnything : null);
    }

    void ShowIndex()
    {
        if (_session.SelectedBook is null)
        {
            _feedback.FlashWarning("Enter a book first.");
            return;
        }

        var rows = IndexCatalog.Build(_session.SelectedBook, _indexLens);
        _place = StudioPlace.Index;
        _surface.ActiveMenu = "Index";
        DismissFlags();
        _surface.ShowIndex(_session.SelectedBook.Title, _indexLens, rows);
    }
}
