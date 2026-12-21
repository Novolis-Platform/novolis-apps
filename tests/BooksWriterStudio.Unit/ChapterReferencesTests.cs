using BooksWriterStudio.Services;
using Novolis.Manuscript;

namespace BooksWriterStudio.Unit;

public sealed class ChapterReferencesTests
{
    [Test]
    public async Task Places_and_chapter_hits_open_the_calypso_ship()
    {
        var root = Directory.CreateTempSubdirectory("writer-ship-rooms-");
        try
        {
            var bookDir = Directory.CreateDirectory(Path.Combine(root.FullName, "book"));
            WriteShipRooms(bookDir.FullName);
            var chapter = Path.Combine(bookDir.FullName, "062.md");
            File.WriteAllText(
                chapter,
                """
                ---
                location: "Calypso, Bridge, Pilots Console"
                ---

                # After the Breach
                """);
            var book = Book(bookDir.FullName, chapter);
            using var session = new WriterSession();
            session.SelectStandaloneBook(book);
            ChapterReferences.Invalidate();

            var hits = ChapterReferences.Hits(session, ManuscriptMetadata.Read(File.ReadAllText(chapter)).Meta, infoBox: null);
            var ship = hits.Single(hit => hit.Title == "Calypso");
            await Assert.That(ship.Excerpt).IsEqualTo("");
            await Assert.That(ship.FilePath.Replace('\\', '/')).Contains("ships/calypso/ship-calypso.md");

            var rows = IndexCatalog.Build(book, IndexLens.Places);
            var place = rows.Single(row => row.Title == "Calypso");
            await Assert.That(place.PagePath!.Replace('\\', '/')).Contains("ships/calypso/ship-calypso.md");
        }
        finally
        {
            ChapterReferences.Invalidate();
            root.Delete(recursive: true);
        }
    }

    [Test]
    public async Task Lookup_finds_a_moved_galley_page_and_its_local_picture()
    {
        var root = Directory.CreateTempSubdirectory("writer-ship-lookup-");
        try
        {
            var bookDir = Directory.CreateDirectory(Path.Combine(root.FullName, "book"));
            WriteShipRooms(bookDir.FullName);
            var assets = Directory.CreateDirectory(Path.Combine(bookDir.FullName, "References", "ships", "calypso", "rooms", "assets"));
            var picture = Path.Combine(assets.FullName, "galley-view-from-hatch-reference.png");
            File.WriteAllBytes(picture, [0x89, 0x50, 0x4E, 0x47]);
            var galley = Path.Combine(bookDir.FullName, "References", "ships", "calypso", "rooms", "galley.md");
            File.WriteAllText(
                galley,
                """
                ---
                kind: location
                place: compartment
                name: Galley
                parent: calypso
                ---

                # Galley

                ![Galley reference board](assets/galley-view-from-hatch-reference.png). View from Hatch.
                """);
            var files = Directory.GetFiles(Path.Combine(bookDir.FullName, "References"), "*.md", SearchOption.AllDirectories)
                .Select(path => new ReferenceFileInfo(Path.GetFileNameWithoutExtension(path), Path.GetFileNameWithoutExtension(path), path))
                .ToArray();
            var book = new BookInfo(
                "book",
                "Book",
                null,
                null,
                bookDir.FullName,
                null,
                [],
                false,
                false,
                [new ReferenceSetInfo("references", "References", Path.Combine(bookDir.FullName, "References"), files)]);

            var hits = ReferenceLookup.Search(book, "View from Hatch");
            await Assert.That(hits.Count).IsEqualTo(1);
            await Assert.That(hits[0].FilePath.Replace('\\', '/')).Contains("ships/calypso/rooms/galley.md");
            var preview = ReferenceLookup.ReadForPreview(hits[0].FilePath);
            await Assert.That(preview).Contains(new Uri(picture).AbsoluteUri);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Test]
    public async Task Live_calypso_chapter_opens_the_ship_when_the_book_is_present()
    {
        const string repo = @"D:\repos\books";
        if (!Directory.Exists(repo) || !ManuscriptWorkspace.TryOpen(repo, out var workspace) || workspace is null)
            return;

        var series = workspace.Catalog.Load(workspace.ContentRoot)
            .FirstOrDefault(item => item.Books.Any(book => book.Id.Equals("calypso", StringComparison.OrdinalIgnoreCase)));
        var book = series?.Books.FirstOrDefault(item => item.Id.Equals("calypso", StringComparison.OrdinalIgnoreCase));
        if (series is null || book is null)
            return;

        var chapter = book.Chapters.FirstOrDefault(item =>
            Path.GetFileName(item.FilePath).Equals("062-after-the-breach.md", StringComparison.OrdinalIgnoreCase));
        if (chapter is null)
            return;

        using var session = new WriterSession();
        session.SelectStandaloneBook(book);
        ChapterReferences.Invalidate();
        try
        {
            var read = ManuscriptMetadata.Read(File.ReadAllText(chapter.FilePath));
            var hits = ChapterReferences.Hits(session, read.Meta, read.InfoBox);
            var ship = hits.Single(hit => hit.Title == "Calypso");
            await Assert.That(ship.Excerpt).IsEqualTo("");
            await Assert.That(ship.FilePath.Replace('\\', '/')).Contains("ships/calypso/ship-calypso.md");

            var files = series.References.Concat(book.References).SelectMany(set => set.Files).ToArray();
            var rooms = files
                .Where(file => file.FilePath.Replace('\\', '/').Contains("ships/calypso/rooms/", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            await Assert.That(rooms.Length).IsGreaterThanOrEqualTo(12);
            await Assert.That(files.Any(file => file.FilePath.Replace('\\', '/').Contains("places/ships/", StringComparison.OrdinalIgnoreCase))).IsFalse();

            var battlecruiserChapter = book.Chapters.FirstOrDefault(item =>
                Path.GetFileName(item.FilePath).Equals("140-buchanan-s-bridge.md", StringComparison.OrdinalIgnoreCase));
            if (battlecruiserChapter is not null)
            {
                var battlecruiserRead = ManuscriptMetadata.Read(File.ReadAllText(battlecruiserChapter.FilePath));
                var battlecruiserHits = ChapterReferences.Hits(session, battlecruiserRead.Meta, battlecruiserRead.InfoBox);
                var battlecruiser = battlecruiserHits.Single(hit => hit.Title == "Earth Fleet battlecruiser");
                await Assert.That(battlecruiser.Excerpt).IsEqualTo("");
                await Assert.That(battlecruiser.FilePath.Replace('\\', '/')).Contains("ships/named/earth-fleet-battlecruiser.md");
            }
        }
        finally
        {
            ChapterReferences.Invalidate();
        }
    }

    static BookInfo Book(string directory, string chapter) =>
        new(
            "book",
            "Book",
            null,
            null,
            directory,
            null,
            [new ChapterInfo("062", "After the Breach", ChapterKind.Chapter, 62, chapter)],
            false,
            false,
            []);

    static void WriteShipRooms(string bookDir)
    {
        var rooms = Path.Combine(bookDir, "References", "ships", "calypso", "rooms");
        Directory.CreateDirectory(rooms);
        File.WriteAllText(
            Path.Combine(bookDir, "References", "ships", "calypso", "ship-calypso.md"),
            """
            ---
            kind: location
            name: Calypso
            aliases: ["Calypso"]
            ---

            # Calypso
            """);
        File.WriteAllText(
            Path.Combine(rooms, "bridge.md"),
            """
            ---
            kind: location
            place: compartment
            name: Bridge
            parent: calypso
            ---

            # Bridge
            """);
        File.WriteAllText(
            Path.Combine(rooms, "galley.md"),
            """
            ---
            kind: location
            place: compartment
            name: Galley
            parent: calypso
            ---

            # Galley
            """);
    }
}
