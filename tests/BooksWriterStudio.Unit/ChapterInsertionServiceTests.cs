using BooksWriterStudio.Services;
using Novolis.Manuscript;

namespace BooksWriterStudio.Unit;

public sealed class ChapterInsertionServiceTests
{
    [Test]
    public async Task Packet_selection_follows_chapters_across_overlapping_renames()
    {
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "02", "03", "index" };
        ChapterInsertionService.RemapChapterIds(selected, new Dictionary<string, string>
        {
            ["02.md"] = "03.md",
            ["03.md"] = "04.md",
        });
        await Assert.That(selected.SetEquals(["03", "04", "index"])).IsTrue();
    }

    [Test]
    [Arguments(true, "First,Added,Second")]
    [Arguments(false, "First,Second,Added")]
    public async Task Inserts_relative_to_clicked_chapter_and_leaves_other_document_kinds_alone(bool before, string expected)
    {
        var root = Directory.CreateTempSubdirectory("studio-insert-");
        try
        {
            var book = Path.Combine(root.FullName, "src", "Fiction", "harbor", "sample");
            var chapters = Directory.CreateDirectory(Path.Combine(book, "Chapters")).FullName;
            var appendices = Directory.CreateDirectory(Path.Combine(book, "Appendices")).FullName;
            File.WriteAllText(Path.Combine(root.FullName, "manuscript.yaml"), "protocol: novolis.manuscript\nversion: 1");
            File.WriteAllText(Path.Combine(book, "book.yaml"), "title: Harbor");
            const string untouched = "# Other\n\nLeave the source unchanged.\n";
            var front = Path.Combine(chapters, "00-frontmatter.md");
            var appendix = Path.Combine(appendices, "1-index.md");
            File.WriteAllText(front, untouched);
            File.WriteAllText(appendix, untouched);
            var first = Path.Combine(chapters, "10-first.md");
            var second = Path.Combine(chapters, "30-second.md");
            File.WriteAllText(first, "# First\n");
            File.WriteAllText(second, "# Second\n");
            if (!ManuscriptWorkspace.TryOpen(root.FullName, out var workspace) || workspace is null)
                throw new InvalidOperationException("Could not open test workspace.");
            using var session = new WriterSession();
            session.OpenWorkspace(workspace);
            session.SelectStandaloneBook(session.StandaloneBooks.Single());
            session.SelectChapter(session.SelectedBook!.Chapters.Single(c => c.FilePath == first));
            session.RecoveryStore!.WriteSnapshot(second, "# Second\n\nUnsaved draft\n");
            var result = new ChapterInsertionService(session).Insert(second, before, "Added");

            var updated = session.SelectedBook!.Chapters.Where(ChapterInsertionService.IsNumberedChapter).ToList();
            await Assert.That(string.Join(",", updated.Select(c => c.Title))).IsEqualTo(expected);
            await Assert.That(updated.Select(c => c.SortKey).SequenceEqual(new double[] { 1, 2, 3 })).IsTrue();
            await Assert.That(File.Exists(result.Chapter.FilePath)).IsTrue();
            var moved = result.RenamedPaths[second];
            await Assert.That(session.GetRecovery(moved, File.ReadAllText(moved))?.Content).IsEqualTo("# Second\n\nUnsaved draft\n");
            await Assert.That(File.ReadAllText(front)).IsEqualTo(untouched);
            await Assert.That(File.ReadAllText(appendix)).IsEqualTo(untouched);
        }
        finally
        {
            root.Delete(true);
        }
    }
}
