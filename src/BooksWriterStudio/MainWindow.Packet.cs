using Avalonia.Platform.Storage;
using BooksWriterStudio.Ui;
using Novolis.Manuscript;

namespace BooksWriterStudio;

internal sealed partial class MainWindow
{
    readonly HashSet<string> _packetChapterIds = new(StringComparer.OrdinalIgnoreCase);
    string _packetReader = "";
    bool _packetChosen;
    bool _packetWhole;
    bool _sendOpen;

    void WirePacket()
    {
        _surface.SendRequested += (_, _) => OpenSend();
        _surface.PacketThisChapterRequested += (_, _) =>
        {
            _packetChosen = false;
            _packetWhole = false;
            ShowPacket();
        };
        _surface.PacketChosenRequested += (_, _) =>
        {
            _packetChosen = true;
            _packetWhole = false;
            if (_packetChapterIds.Count == 0 && _session.SelectedChapter is not null)
                _packetChapterIds.Add(_session.SelectedChapter.Id);
            ShowPacket();
        };
        _surface.PacketWholeBookRequested += (_, _) =>
        {
            _packetWhole = true;
            _packetChosen = false;
            ShowPacket();
        };
        _surface.PacketChapterToggled += (_, id) =>
        {
            if (!_packetChapterIds.Add(id))
                _packetChapterIds.Remove(id);
            ShowPacket();
        };
        _surface.ReaderChanged += (_, name) => _packetReader = name;
        _surface.CreatePacketRequested += (_, _) => CreatePacket();
        _surface.OpenPacketRequested += async (_, _) => await OpenPacketAsync();
    }

    void OpenSend()
    {
        _createdPacket = null;
        ShowPacket();
    }

    PacketPresentation? CurrentPacket()
    {
        var book = _session.SelectedBook;
        if (book is null)
            return null;
        if (_createdPacket is { } packet)
            return packet.View;
        return new PacketPresentation
        {
            BookTitle = book.Title,
            ThisChapter = !_packetChosen && !_packetWhole,
            ChosenChapters = _packetChosen,
            WholeBook = _packetWhole,
            Chapters = book.Chapters.Select(ch => (ch.Id, ch.Title, _packetChapterIds.Contains(ch.Id))).ToList(),
            Reader = _packetReader,
            IncludeCover = _printSettings.IncludeCover,
        };
    }

    void ShowPacket()
    {
        if (_session.SelectedBook is null)
        {
            _feedback.FlashWarning("Enter a book first.");
            return;
        }

        _sendOpen = true;
        _checkOpen = false;
        _pushOpen = false;
        ShowPage();
    }

    void CreatePacket()
    {
        var book = _session.SelectedBook;
        if (book is null)
            return;

        try
        {
            var markdown = _content.PacketMarkdown(PacketChapters(book), _printSettings.IncludePublicDateline);
            var dir = Path.Combine(_session.WriterRoot, "out");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"{book.Id}-packet.pdf");
            WritePreviewPacket(markdown, book.Title, path);
            ShowPacket();
            _feedback.Flash("PDF written.");
        }
        catch (Exception ex)
        {
            _feedback.FlashError(ex.Message);
        }
    }

    IEnumerable<ChapterInfo> PacketChapters(BookInfo book)
    {
        if (_packetWhole)
            return book.Chapters;
        if (_packetChosen)
            return book.Chapters.Where(ch => _packetChapterIds.Contains(ch.Id));
        return _session.SelectedChapter is { } chapter ? [chapter] : book.Chapters;
    }

    async Task OpenPacketAsync()
    {
        if (_createdPacket?.View.OutputPath is not { } path)
            return;
        try
        {
            if (!await Launcher.LaunchFileInfoAsync(new FileInfo(path)))
                _feedback.FlashWarning("No application opened the packet.");
        }
        catch (Exception ex)
        {
            _feedback.FlashError(ex.Message);
        }
    }
}
