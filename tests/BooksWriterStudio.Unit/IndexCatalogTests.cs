using BooksWriterStudio.Services;
using Novolis.Manuscript;

namespace BooksWriterStudio.Unit;

public sealed class IndexCatalogTests
{
    [Test]
    public async Task Places_lists_a_room_with_no_catalog_star()
    {
        var root = Directory.CreateTempSubdirectory("writer-places-");
        try
        {
            var bookDir = Directory.CreateDirectory(Path.Combine(root.FullName, "book"));
            var book = new BookInfo("book", "Book", null, null, bookDir.FullName, null, [], false, false, []);
            var rows = IndexCatalog.Build(book, IndexLens.Places, ["Agar"]);
            var unplaced = rows.Single(row => row.Title == "Agar");
            await Assert.That(unplaced.Detail).IsEqualTo("No catalog star");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Test]
    public async Task People_shows_the_reference_description()
    {
        var root = Directory.CreateTempSubdirectory("writer-people-");
        try
        {
            var bookDir = Directory.CreateDirectory(Path.Combine(root.FullName, "book"));
            Directory.CreateDirectory(Path.Combine(bookDir.FullName, "References", "characters"));
            File.WriteAllText(
                Path.Combine(bookDir.FullName, "References", "characters", "ryn.md"),
                """
                ---
                kind: character
                name: Ryn
                ---

                # Ryn

                Marsh's estimate on the page is ten to eleven.
                """);
            var chapter = Path.Combine(bookDir.FullName, "001.md");
            File.WriteAllText(
                chapter,
                """
                ---
                pov: ryn
                characters: ryn
                ---

                # One
                """);
            var book = new BookInfo(
                "book",
                "Book",
                null,
                null,
                bookDir.FullName,
                null,
                [new ChapterInfo("001", "One", ChapterKind.Chapter, 1, chapter)],
                false,
                false,
                []);
            var rows = IndexCatalog.Build(book, IndexLens.People);
            await Assert.That(rows.Count).IsEqualTo(1);
            await Assert.That(rows[0].Title).IsEqualTo("Ryn");
            await Assert.That(rows[0].Detail).Contains("ten to eleven");
            await Assert.That(rows[0].Detail).Contains("POV in 1");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Test]
    public async Task Time_counts_the_days_between_chapters()
    {
        var root = Directory.CreateTempSubdirectory("writer-time-");
        try
        {
            var bookDir = Directory.CreateDirectory(Path.Combine(root.FullName, "book"));
            var first = Path.Combine(bookDir.FullName, "001.md");
            var second = Path.Combine(bookDir.FullName, "002.md");
            File.WriteAllText(first, "---\ndate: \"2495.233\"\n---\n\n# Leave\n");
            File.WriteAllText(second, "---\ndate: \"2495.255\"\n---\n\n# Arrive\n");
            var book = new BookInfo(
                "book",
                "Book",
                null,
                null,
                bookDir.FullName,
                null,
                [
                    new ChapterInfo("001", "Leave", ChapterKind.Chapter, 1, first),
                    new ChapterInfo("002", "Arrive", ChapterKind.Chapter, 2, second),
                ],
                false,
                false,
                []);
            var rows = IndexCatalog.Build(book, IndexLens.Time);
            await Assert.That(rows[0].Title).IsEqualTo("2495.233");
            await Assert.That(rows[0].Detail).Contains("01  Leave");
            await Assert.That(rows[1].Title).IsEqualTo("2495.255");
            await Assert.That(rows[1].Detail).Contains("02  Arrive");
            await Assert.That(rows[1].Detail).Contains("22 days later");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Test]
    public async Task A_same_day_hop_is_shorter_than_design_cruise()
    {
        ChartStar[] stars = [new("a", "Start", 0, 0, 0), new("b", "Next", 10, 0, 0)];
        FtlChapter[] chapters =
        [
            new("1", "Leave", "2495.100", null, "a", null),
            new("2", "Arrive", "2495.100", null, "b", null),
        ];

        var rows = FtlContinuity.Check(chapters, catalog: null, stars);

        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0].ChapterId).IsEqualTo("2");
        await Assert.That(rows[0].Skewable).IsTrue();
        await Assert.That(rows[0].SkewDays).IsGreaterThan(0);
        await Assert.That(rows[0].Detail).Contains("Design cruise");
    }

    [Test]
    public async Task A_hop_with_no_civilian_route_is_a_problem()
    {
        ChartStar[] stars = [new("a", "Start", 0, 0, 0), new("b", "Far", 40, 0, 0)];
        FtlChapter[] chapters =
        [
            new("1", "Leave", "2495.100", null, "a", null),
            new("2", "Arrive", "2495.200", null, "b", null),
        ];

        var rows = FtlContinuity.Check(chapters, catalog: null, stars);

        await Assert.That(rows.Single().Detail).Contains("12 ly");
        await Assert.That(rows[0].Skewable).IsFalse();
    }

    [Test]
    public async Task Adding_days_rolls_the_story_year_and_rewrites_only_the_date()
    {
        const string chapter = """
            ---
            date: "2495.365"
            system: a
            ---

            # Leave

            date: "2495.365"
            """;

        var next = FtlTransit.ShiftFrontmatter(chapter, 1);

        await Assert.That(next).Contains("date: \"2496.001\"");
        await Assert.That(next).Contains("# Leave");
        await Assert.That(next).EndsWith("date: \"2495.365\"");
        await Assert.That(FtlTransit.AddDays("2496.001", -1)).IsEqualTo("2495.365");
    }

    [Test]
    public async Task A_date_range_moves_both_ends()
    {
        const string chapter = """
            ---
            date: "2496.046-2496.057"
            ---

            # Stay
            """;

        var next = FtlTransit.ShiftFrontmatter(chapter, -5);

        await Assert.That(next).Contains("date: \"2496.041-2496.052\"");
    }

    [Test]
    public async Task An_arrival_dated_before_departure_names_both_chapters()
    {
        ChartStar[] stars = [new("a", "Start", 0, 0, 0), new("b", "Next", 10, 0, 0)];
        FtlChapter[] chapters =
        [
            new("39", "39  The Papers", "2496.044", null, "a", null),
            new("40", "40  Movie Night", "2496.039", null, "b", null),
        ];

        var rows = FtlContinuity.Check(chapters, catalog: null, stars);

        await Assert.That(rows.Single().Detail).Contains("5 days before 39  The Papers (2496.044)");
        await Assert.That(rows[0].Detail).DoesNotContain("-96");
    }
}
