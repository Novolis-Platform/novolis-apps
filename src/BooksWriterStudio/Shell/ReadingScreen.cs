using Avalonia.Threading;
using BooksWriterStudio.Services;
using BooksWriterStudio.Ui;
using Novolis.Manuscript;

namespace BooksWriterStudio.Shell;

internal sealed class ReadingScreen
{
    readonly WriterShell _shell;
    readonly DispatcherTimer _refs = new() { Interval = TimeSpan.FromMilliseconds(250) };
    IndexLens _lens = IndexLens.Problems;
    string _query = "";

    public ReadingScreen(WriterShell shell)
    {
        _shell = shell;
        Pane = new ReadAnythingPane();
    }

    public ReadAnythingPane Pane { get; }

    /// <summary>Sheet shown in the chapter references column. Empty until a row is chosen.</summary>
    public string? OpenReading { get; private set; }

    public void ClearReading() => OpenReading = null;

    public void Wire()
    {
        _shell.Surface.SpeakRequested += async (_, _) => await SpeakAsync();
        _shell.Surface.LookupRequested += (_, _) => ToggleReferences();
        _shell.Surface.LookupQueryRequested += (_, query) => ShowLookup(query);
        _shell.Surface.ReferenceChosen += (_, hit) =>
        {
            if (string.IsNullOrWhiteSpace(hit.FilePath))
                return;
            var sheet = ReferenceLookup.Read(hit.FilePath);
            if (_shell.View.Place == StudioPlace.Page && _shell.View.RefsOpen)
            {
                OpenReading = sheet;
                _shell.Pages.Show();
                return;
            }

            ShowLookup(_query, sheet);
        };
        _shell.Surface.ReadAnythingRequested += (_, _) => SetReadAnything(true);
        Pane.CloseRequested += (_, _) => SetReadAnything(false);
        Pane.SpeakRequested += async (_, _) => await SpeakAsync();
        _refs.Tick += (_, _) =>
        {
            _refs.Stop();
            if (_shell.View.RefsOpen && _shell.View.Place == StudioPlace.Page)
                _shell.Surface.UpdateReferences(ChapterHits(), OpenReading);
        };
        _shell.Surface.IndexRequested += (_, _) => ShowIndex();
        _shell.Surface.LensRequested += (_, lens) =>
        {
            _lens = lens;
            ShowIndex();
        };
        _shell.Surface.IndexRowChosen += async (_, row) =>
        {
            if (row.ChapterId is not null && _shell.Session.SelectedBook?.Chapters.FirstOrDefault(c => c.Id == row.ChapterId) is { } chapter)
            {
                _shell.View.CheckOpen = _lens == IndexLens.Problems;
                await _shell.Editor.LoadAsync(chapter, skipSavePrompt: false);
            }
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

    public void ToggleReferences()
    {
        if (_shell.Session.SelectedBook is null)
        {
            _shell.Feedback.FlashWarning("Enter a book first.");
            return;
        }

        _shell.View.RefsOpen = !_shell.View.RefsOpen;
        if (!_shell.View.RefsOpen)
            ClearReading();
        if (_shell.View.RefsOpen)
        {
            _shell.View.PreviewOpen = false;
            _shell.Pages.DismissOverlays();
            ChapterReferences.EnsureStubs(_shell.Session, _shell.Content.Metadata, _shell.Content.InfoBox);
        }

        _shell.Pages.Show();
    }

    public void Schedule()
    {
        if (!_shell.View.RefsOpen || _shell.View.Place != StudioPlace.Page)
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

    public void ShowIndex()
    {
        if (_shell.Session.SelectedBook is null)
        {
            _shell.Feedback.FlashWarning("Enter a book first.");
            return;
        }

        var rows = IndexCatalog.Build(_shell.Session.SelectedBook, _lens);
        _shell.View.Place = StudioPlace.Index;
        _shell.Surface.ActiveMenu = "Index";
        _shell.Pages.DismissOverlays();
        _shell.Surface.ShowIndex(_shell.Session.SelectedBook.Title, _lens, rows);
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
