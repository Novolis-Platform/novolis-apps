using BooksWriterStudio.Services;

namespace BooksWriterStudio.Unit;

public sealed class JourneyChartTests
{
    static readonly Dictionary<string, StarStory> Stories = new(StringComparer.Ordinal)
    {
        ["a"] = new StarStory("Alpha Centauri", "Greth / Orunai"),
        ["b"] = new StarStory("Keid", "Talbert system"),
        ["d"] = new StarStory(null, "Far port"),
    };

    static readonly ChartStar[] Stars =
    [
        new("a", "Alp Cen", 0, 0, 0),
        new("b", "40Omi2Eri", 8, 0, 0),
        new("c", "Far", 0, 0, 14),
        new("d", "Farther", 8, 0, 13),
        new("e", "Side", 0, 6, 0),
    ];

    static readonly ChartVisit[] Visits =
    [
        new(0, "One", [new ChartAnchor("greth", "a", "Alpha Centauri", "Greth"), new ChartAnchor("talbert", "b", "Keid", "Talbert system")], false),
        new(1, "Two", [new ChartAnchor("talbert", "b", "Keid", "Talbert system"), new ChartAnchor("orunai", "a", "Alpha Centauri", "Orunai")], true),
        new(2, "Three", [new ChartAnchor("home", "a", null, null), new ChartAnchor("far", "d", null, "Far port"), new ChartAnchor("agar", null, null, "Agar")], false),
    ];

    static readonly ChartPin[] Pins = [new("b", "Bridge", "Two")];

    [Test]
    public async Task Chapters_are_separate_lines_and_a_return_trip_sits_beside_the_first()
    {
        var chart = JourneyChart.Build(Stars, Visits, Pins, Stories, neighbors: false);

        await Assert.That(chart.HereId).IsEqualTo("a");
        await Assert.That(chart.Legs.Count).IsEqualTo(2);
        await Assert.That(chart.Legs[0].Lane).IsEqualTo(-0.5);
        await Assert.That(chart.Legs[1].Lane).IsEqualTo(0.5);
        await Assert.That(chart.Legs[0].FromId).IsEqualTo("a");
        await Assert.That(chart.Legs[1].FromId).IsEqualTo("b");
        await Assert.That(chart.Legs[1].ToId).IsEqualTo("a");
        await Assert.That(Brightness(chart.Legs[0].To)).IsGreaterThan(Brightness(chart.Legs[0].From));
        await Assert.That(chart.Legs[0].From.B).IsGreaterThan(chart.Legs[0].From.R);
        await Assert.That(chart.Legs[1].To.R).IsGreaterThan(chart.Legs[0].To.R);

        var shared = chart.Points.Single(point => point.Id == "a");
        await Assert.That(shared.Label).IsEqualTo("Alpha Centauri · Greth / Orunai");
        await Assert.That(shared.Chapters).IsEqualTo("One, Two");

        var talbert = chart.Points.Single(point => point.Id == "b");
        await Assert.That(talbert.Places).IsEqualTo("Bridge");
        await Assert.That(chart.AboutStar("b")).Contains("Bridge");
        await Assert.That(chart.Points.Any(point => point.Id == "d")).IsFalse();
        await Assert.That(chart.Points.Any(point => point.Id == "e")).IsFalse();
        await Assert.That(chart.Unplaced.Count).IsEqualTo(0);
        await Assert.That(chart.Summary.Contains("Unplaced")).IsFalse();
    }

    [Test]
    public async Task Neighbors_within_one_jump_appear_only_when_asked()
    {
        var hidden = JourneyChart.Build(Stars, Visits, Pins, Stories, neighbors: false);
        var shown = JourneyChart.Build(Stars, Visits, Pins, Stories, neighbors: true);

        await Assert.That(hidden.Points.Any(point => point.Id == "e")).IsFalse();
        var neighbor = shown.Points.Single(point => point.Id == "e");
        await Assert.That(neighbor.Referenced).IsFalse();
        await Assert.That(neighbor.Label).IsNull();
        await Assert.That(neighbor.FromHereLy).IsEqualTo(6);
        await Assert.That(shown.Points.Count(point => point.Id == "c")).IsEqualTo(0);
        await Assert.That(shown.AboutStar("e")).Contains("routine");
    }

    [Test]
    public async Task A_system_change_between_chapters_is_a_hop()
    {
        ChartVisit[] visits =
        [
            new(0, "Leave", [new ChartAnchor("a", "a", null, "Start")], false),
            new(1, "Arrive", [new ChartAnchor("b", "b", null, "Next")], true),
        ];

        var chart = JourneyChart.Build(Stars, visits, [], Stories, neighbors: false);

        await Assert.That(chart.Legs.Count).IsEqualTo(1);
        await Assert.That(chart.Legs[0].FromId).IsEqualTo("a");
        await Assert.That(chart.Legs[0].ToId).IsEqualTo("b");
        await Assert.That(chart.Legs[0].ChapterIndex).IsEqualTo(1);
    }

    [Test]
    public async Task A_hop_past_the_ceiling_follows_catalog_stars()
    {
        ChartStar[] stars =
        [
            new("a", "Start", 0, 0, 0),
            new("f", "Mid", 0, 0, 6),
            new("c", "Far", 0, 0, 14),
            new("side", "Side", 8, 0, 0),
        ];
        ChartVisit[] visits =
        [
            new(0, "Out", [new ChartAnchor("a", "a", null, "Start"), new ChartAnchor("c", "c", null, "Far")], true),
        ];

        var chart = JourneyChart.Build(stars, visits, [], new Dictionary<string, StarStory>(), neighbors: false);

        await Assert.That(chart.Legs.Count).IsEqualTo(2);
        await Assert.That(chart.Legs[0].ToId).IsEqualTo("f");
        await Assert.That(chart.Legs[0].Band).IsNotEqualTo("beyond");
        await Assert.That(chart.Legs[1].FromId).IsEqualTo("f");
        await Assert.That(chart.Legs[1].ToId).IsEqualTo("c");
        await Assert.That(chart.Points.Any(point => point.Id == "side")).IsFalse();
    }

    static int Brightness(ChartColor color) => color.R + color.G + color.B;
}
