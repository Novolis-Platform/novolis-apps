using Avalonia.Platform.Storage;
using BooksWriterStudio.Services;
using BooksWriterStudio.Ui;
using Novolis.Manuscript;

namespace BooksWriterStudio.Shell;

internal sealed class PacketScreen
{
    readonly WriterShell _shell;
    readonly HashSet<string> _chapterIds = new(StringComparer.OrdinalIgnoreCase);
    string _reader = "";
    bool _chosen;
    bool _whole;

    public PacketScreen(WriterShell shell) => _shell = shell;

    public void Wire()
    {
        _shell.Surface.SendRequested += (_, _) => Open();
        _shell.Surface.PacketThisChapterRequested += (_, _) =>
        {
            _chosen = false;
            _whole = false;
            Show();
        };
        _shell.Surface.PacketChosenRequested += (_, _) =>
        {
            _chosen = true;
            _whole = false;
            if (_chapterIds.Count == 0 && _shell.Session.SelectedChapter is not null)
                _chapterIds.Add(_shell.Session.SelectedChapter.Id);
            Show();
        };
        _shell.Surface.PacketWholeBookRequested += (_, _) =>
        {
            _whole = true;
            _chosen = false;
            Show();
        };
        _shell.Surface.PacketChapterToggled += (_, id) =>
        {
            if (!_chapterIds.Add(id))
                _chapterIds.Remove(id);
            Show();
        };
        _shell.Surface.ReaderChanged += (_, name) => _reader = name;
        _shell.Surface.CreatePacketRequested += (_, _) => Create();
        _shell.Surface.OpenPacketRequested += async (_, _) => await OpenFileAsync();
    }

    public void Open()
    {
        _shell.Pdf.Clear();
        Show();
    }

    public PacketPresentation? Current()
    {
        var book = _shell.Session.SelectedBook;
        if (book is null)
            return null;
        if (_shell.Pdf.Created is { } packet)
            return packet.View;
        return new PacketPresentation
        {
            BookTitle = book.Title,
            ThisChapter = !_chosen && !_whole,
            ChosenChapters = _chosen,
            WholeBook = _whole,
            Chapters = book.Chapters.Select(ch => (ch.Id, ch.Title, _chapterIds.Contains(ch.Id))).ToList(),
            Reader = _reader,
            IncludeCover = _shell.View.PrintSettings.IncludeCover,
        };
    }

    public void Show()
    {
        if (_shell.Session.SelectedBook is null)
        {
            _shell.Feedback.FlashWarning("Enter a book first.");
            return;
        }

        _shell.View.SendOpen = true;
        _shell.View.CheckOpen = false;
        _shell.View.PushOpen = false;
        _shell.Work.Close();
        _shell.Pages.Show();
    }

    public void Create()
    {
        var book = _shell.Session.SelectedBook;
        if (book is null)
            return;
        try
        {
            var markdown = _shell.Content.PacketMarkdown(Chapters(book), _shell.View.PrintSettings.IncludePublicDateline);
            var dir = Path.Combine(_shell.Session.WriterRoot, "out");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"{book.Id}-packet.pdf");
            _shell.Pdf.WritePacket(markdown, book.Title, path, _reader);
            Show();
            _shell.Feedback.Flash("PDF written.");
        }
        catch (Exception ex)
        {
            _shell.Feedback.FlashError(ex.Message);
        }
    }

    public void Remap(IReadOnlyDictionary<string, string> renamedPaths) =>
        ChapterInsertionService.RemapChapterIds(_chapterIds, renamedPaths);

    public async Task OpenFileAsync()
    {
        if (_shell.Pdf.Created?.View.OutputPath is not { } path)
            return;
        try
        {
            if (!await _shell.Window.Launcher.LaunchFileInfoAsync(new FileInfo(path)))
                _shell.Feedback.FlashWarning("No application opened the packet.");
        }
        catch (Exception ex)
        {
            _shell.Feedback.FlashError(ex.Message);
        }
    }

    IEnumerable<ChapterInfo> Chapters(BookInfo book)
    {
        if (_whole)
            return book.Chapters;
        if (_chosen)
            return book.Chapters.Where(ch => _chapterIds.Contains(ch.Id));
        return _shell.Session.SelectedChapter is { } chapter ? [chapter] : book.Chapters;
    }
}
