using TUnit.Assertions;
using TUnit.Core;

namespace StellarCartography.Unit;

public sealed class UniverseFeatureTests
{
    [Test]
    public async Task Orbit_turns_a_star_off_the_starting_axis()
    {
        var anchor = new CartographyStar("0", "Sol", 0, 0, 0);
        var star = new CartographyStar("1", "Out", 10, 0, 0);
        var flat = CartographyProjectionMath.Orient(star, anchor, 0, 0);
        var turned = CartographyProjectionMath.Orient(star, anchor, Math.PI / 2, 0);

        await Assert.That(flat.X).IsEqualTo(10);
        await Assert.That(Math.Abs(turned.X)).IsLessThan(0.0001);
        await Assert.That(turned.Depth).IsEqualTo(10);
    }

    [Test]
    public async Task Isometric_keeps_both_the_plane_and_galactic_north()
    {
        var anchor = new CartographyStar("0", "Sol", 0, 0, 0);
        var alongPlane = CartographyProjectionMath.Orient(
            new CartographyStar("1", "Plane", 10, 0, 0),
            anchor,
            Math.PI / 4,
            CartographyProjectionMath.IsometricPitch);
        var north = CartographyProjectionMath.Orient(
            new CartographyStar("2", "North", 0, 0, 10),
            anchor,
            Math.PI / 4,
            CartographyProjectionMath.IsometricPitch);

        await Assert.That(Math.Abs(alongPlane.X)).IsGreaterThan(1);
        await Assert.That(Math.Abs(north.Y)).IsGreaterThan(1);
    }

    [Test]
    public async Task A_nearer_star_grows_under_perspective()
    {
        var near = CartographyProjectionMath.Perspective(10, 0, 80, 200);
        var far = CartographyProjectionMath.Perspective(10, 0, -80, 200);

        await Assert.That(near.X).IsGreaterThan(far.X);
    }

    [Test]
    public async Task Ctrl_click_keeps_the_other_star()
    {
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        UniverseSelection.Apply(selected, "19799", extend: false);
        UniverseSelection.Apply(selected, "15471", extend: true);

        await Assert.That(selected.Count).IsEqualTo(2);
        UniverseSelection.Apply(selected, "19799", extend: true);
        await Assert.That(selected.Contains("19799")).IsFalse();
        await Assert.That(selected.Contains("15471")).IsTrue();
    }

    [Test]
    public async Task A_system_page_names_the_catalog_star_and_an_existing_decision_stays()
    {
        var imported = ImportSample(inhabited: "0", seedExisting: true);

        await Assert.That(imported.Kept).IsEqualTo(1);
        await Assert.That(imported.Document.Find("19799")!.FictionName).IsEqualTo("Already");
    }

    [Test]
    public async Task An_unclaimed_route_star_is_imported_under_its_fiction_label()
    {
        var imported = ImportSample(inhabited: "1", seedExisting: false);
        var place = imported.Document.Find("19799");

        await Assert.That(imported.Imported).IsEqualTo(1);
        await Assert.That(place!.FictionName).IsEqualTo("Talbert / SunSpear");
        await Assert.That(place.Kind).IsEqualTo(nameof(CartographyStarKind.Hub));
        await Assert.That(place.Note).IsEqualTo("Keid");
    }

    static (UniverseDocument Document, int Imported, int Kept) ImportSample(string inhabited, bool seedExisting)
    {
        var root = WriteCheckout(inhabited);
        var document = UniverseDocument.Empty();
        document.Catalog = "150pc";
        var project = UniverseChart.Open(document);
        if (seedExisting)
            Seed(document, project);
        var result = UniverseBookImport.Import(document, project, root);
        Directory.Delete(root, recursive: true);
        return (document, result.Imported, result.Kept);
    }

    static string WriteCheckout(string inhabited)
    {
        var root = Path.Combine(Path.GetTempPath(), "universe-import-" + Guid.NewGuid().ToString("N"));
        var systems = Path.Combine(root, "src", "Fiction", "galactic-confederation", "the-calypso-cycle", "References", "places", "systems");
        Directory.CreateDirectory(Path.Combine(systems, "catalog"));
        File.WriteAllText(
            Path.Combine(systems, "f99210.md"),
            """
            ---
            kind: system
            name: "Talbert system"
            catalog-star: Keid
            star-id: 19799
            ---
            """);
        File.WriteAllText(
            Path.Combine(systems, "catalog", "calypso-route-stars.tsv"),
            "fiction_key\tstar_id\tfiction_label\tcatalog_name\tinhabited\nF99210\t19799\tTalbert / SunSpear\tKeid\t" + inhabited + "\n");
        return root;
    }

    static void Seed(UniverseDocument document, CartographyProject project) =>
        document.Upsert(UniverseChart.Capture(
            project.Stars.First(star => star.Id == "19799"),
            "Already",
            CartographyStarKind.Capital,
            "keep",
            waypoint: false));
}
