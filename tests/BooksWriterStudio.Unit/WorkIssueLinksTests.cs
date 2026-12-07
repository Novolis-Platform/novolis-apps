using BooksWriterStudio.Services;
using Novolis.Manuscript;

namespace BooksWriterStudio.Unit;

public sealed class WorkIssueLinksTests
{
    [Test]
    public async Task Rewrite_maps_title_links_onto_chapters_even_when_href_is_external()
    {
        var chapter = new ChapterInfo(
            "24",
            "Trouble in Paradise",
            ChapterKind.Chapter,
            24,
            @"D:\books\calypso\24-trouble-in-paradise.md");
        var book = new BookInfo(
            "calypso",
            "Calypso",
            null,
            null,
            @"D:\books\calypso",
            null,
            [chapter],
            false,
            false,
            []);

        var rewritten = WorkIssueLinks.Rewrite(
            "In [Trouble in Paradise](https://example.com/other), James offers her a cabin.",
            book);

        await Assert.That(rewritten).Contains($"({WorkIssueLinks.ChapterScheme}");
        await Assert.That(rewritten).Contains(Uri.EscapeDataString(chapter.FilePath));
        await Assert.That(WorkIssueLinks.TryResolveTarget(
            book,
            $"{WorkIssueLinks.ChapterScheme}{Uri.EscapeDataString(chapter.FilePath)}",
            out var kind,
            out var path)).IsTrue();
        await Assert.That(kind).IsEqualTo("chapter");
        await Assert.That(path).IsEqualTo(chapter.FilePath);
    }

    [Test]
    public async Task TryResolveTarget_accepts_raw_titles_and_url_leaves()
    {
        var chapter = new ChapterInfo(
            "album",
            "Album",
            ChapterKind.Chapter,
            1,
            @"D:\books\calypso\album.md");
        var book = new BookInfo(
            "calypso",
            "Calypso",
            null,
            null,
            @"D:\books\calypso",
            null,
            [chapter],
            false,
            false,
            []);

        await Assert.That(WorkIssueLinks.TryResolveTarget(book, "Album", out var kind, out var path)).IsTrue();
        await Assert.That(kind).IsEqualTo("chapter");
        await Assert.That(path).IsEqualTo(chapter.FilePath);

        await Assert.That(WorkIssueLinks.TryResolveTarget(
            book,
            "https://example.com/wiki/Album",
            out kind,
            out path)).IsTrue();
        await Assert.That(kind).IsEqualTo("chapter");
        await Assert.That(path).IsEqualTo(chapter.FilePath);
    }
}
