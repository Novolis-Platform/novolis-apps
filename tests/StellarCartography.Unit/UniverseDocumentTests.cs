using TUnit.Assertions;
using TUnit.Core;

namespace StellarCartography.Unit;

public sealed class UniverseDocumentTests
{
    [Test]
    public async Task A_decision_renames_the_catalog_star_and_round_trips()
    {
        var document = UniverseDocument.Empty();
        document.Catalog = "150pc";
        document.Upsert(UniverseChart.Capture(
            UniverseChart.Open(document).Stars.First(star => star.Id == "19799"),
            "Talbert",
            CartographyStarKind.Hub,
            "SunSpear",
            waypoint: false));
        var named = UniverseChart.Open(document).Stars.First(star => star.Id == "19799");

        await Assert.That(named.Name).IsEqualTo("Talbert");
        await Assert.That(named.Kind).IsEqualTo(CartographyStarKind.Hub);
        var loaded = UniverseDocument.FromJson(document.ToJson());
        await Assert.That(loaded.Find("19799")!.FictionName).IsEqualTo("Talbert");
        await Assert.That(loaded.Find("19799")!.Note).IsEqualTo("SunSpear");
    }

    [Test]
    public async Task A_waypoint_is_kept_when_it_is_not_in_the_catalog()
    {
        var document = UniverseDocument.Empty();
        document.Upsert(new UniversePlace
        {
            Id = "relay-north",
            FictionName = "North Relay",
            Kind = nameof(CartographyStarKind.Relay),
            Note = "Invented",
            Waypoint = true,
            X = 1,
            Y = 2,
            Z = 3,
        });

        var star = UniverseChart.Open(document).Stars.First(candidate => candidate.Id == "relay-north");

        await Assert.That(star.Name).IsEqualTo("North Relay");
        await Assert.That(star.Kind).IsEqualTo(CartographyStarKind.Relay);
        await Assert.That(star.Z).IsEqualTo(3);
    }
}
