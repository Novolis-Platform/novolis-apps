using BooksWriterStudio.Services;
using Novolis.Manuscript;

namespace BooksWriterStudio.Unit;

public sealed class BookContentTests
{
    [Test]
    public async Task Editing_uses_live_source_and_does_not_reread_the_other_chapters()
    {
        var root = Directory.CreateTempSubdirectory("writer-content-");
        try
        {
            var one = new ChapterInfo("01", "First", ChapterKind.Chapter, 1, Path.Combine(root.FullName, "01.md"));
            var two = new ChapterInfo("02", "Second", ChapterKind.Chapter, 2, Path.Combine(root.FullName, "02.md"));
            var book = new BookInfo("book", "Book", null, null, root.FullName, null, [one, two], false, false, []);
            File.WriteAllText(two.FilePath, "# Second\n\nTwo words.");
            using var session = new WriterSession();
            session.SelectStandaloneBook(book);
            session.LoadChapterText("# First\n\nOriginal.");
            var content = new BookContent(session, new SpellService());
            content.UpdateSource(session.EditorText);
            var rail = content.ChapterLines(one);
            await Assert.That(rail.Select(row => row.SourcePath).SequenceEqual(new[] { one.FilePath, two.FilePath })).IsTrue();
            await Assert.That(rail[0].Active && rail[1].CanInsert).IsTrue();

            using var locked = File.Open(two.FilePath, FileMode.Open, FileAccess.Read, FileShare.None);
            const string draft = "---\nunsupported: x\n---\n# First\n\nNew draft words.";
            content.UpdateSource(draft);
            await Assert.That(session.EditorText).IsEqualTo(draft);
            await Assert.That(session.IsDirty).IsTrue();
            await Assert.That(content.ChapterWords).IsEqualTo(3);
            await Assert.That(content.BookWords).IsEqualTo(5);
            await Assert.That(content.ChapterNotes().Any(note => note.Contains("unsupported"))).IsTrue();
            var packet = content.PacketMarkdown([one], includeDateline: false);
            await Assert.That(packet.Contains("New draft words.")).IsTrue();
            await Assert.That(packet.Contains("unsupported")).IsFalse();
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
