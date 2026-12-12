using BooksWriterStudio.Services;
using Novolis.Astro.Abstractions;

namespace BooksWriterStudio.Unit;

public sealed class CartographyTests
{
    [Test]
    public async Task Default_field_is_backed_by_the_code_generated_500_pc_catalog()
    {
        var project = CartographyProject.CreateGeneratedCatalog();

        await Assert.That(project.Stars.Count).IsEqualTo(97_779);
        await Assert.That(project.Anchor?.Id).IsEqualTo("0");
        await Assert.That(project.Anchor?.Name).IsEqualTo("Sol");
        await Assert.That(Math.Abs(project.Anchor!.RadialDistanceLy - CartographySectors.SolGalactocentricRadiusLy))
            .IsLessThan(1e-9);

        var solSector = CartographySectors.Describe(project.Anchor, project);
        await Assert.That(solSector.Code).IsEqualTo(CartographySectors.SolSectorCode);
        await Assert.That(Math.Abs(solSector.AngleStartDegrees - 5.4)).IsLessThan(1e-9);
        await Assert.That(Math.Abs(solSector.AngleEndDegrees - 9.0)).IsLessThan(1e-9);

        var local = project.Stars
            .Select(star => CartographyProjectionMath.Project(star, project.Anchor!, CartographyProjection.LocalPlane))
            .ToArray();
        await Assert.That(local.Min(point => point.X)).IsLessThan(-100);
        await Assert.That(local.Max(point => point.X)).IsGreaterThan(100);
        await Assert.That(local.Min(point => point.Y)).IsLessThan(-100);
        await Assert.That(local.Max(point => point.Y)).IsGreaterThan(100);
    }

    [Test]
    public async Task Generated_catalog_volume_choices_load_the_matching_code_generated_packs()
    {
        var choices = new[]
        {
            (CartographyCatalogVolume.HygFull150pc, 41_629),
            (CartographyCatalogVolume.HygFull250pc, 68_324),
            (CartographyCatalogVolume.HygFull500pc, 97_779),
        };

        foreach (var (volume, expectedCount) in choices)
        {
            var project = CartographyProject.CreateGeneratedCatalog(volume);

            await Assert.That(project.Stars.Count).IsEqualTo(expectedCount);
            await Assert.That(project.Title)
                .Contains($"HYG {CartographyCatalogVolumes.RadiusPc(volume)} pc");
        }
    }

    [Test]
    public async Task Catalog_filters_combine_search_spectral_and_spatial_constraints()
    {
        var project = new CartographyProject { AnchorId = "sol" };
        var anchor = new CartographyStar(
            "sol",
            "Sol",
            1_000,
            0,
            0,
            CartographyStarKind.Capital,
            SpectralClass.G,
            1,
            4.83);
        var red = new CartographyStar(
            "red-giant",
            "Red giant",
            1_005,
            10,
            5,
            CartographyStarKind.Star,
            SpectralClass.M,
            0.2,
            10);
        var blue = new CartographyStar(
            "blue-star",
            "Blue star",
            1_050,
            10,
            5,
            CartographyStarKind.Star,
            SpectralClass.B,
            20,
            -2);
        project.AddStar(anchor);
        project.AddStar(red);
        project.AddStar(blue);

        var filter = new CartographyFilter(
            SearchText: "red",
            Spectral: CartographySpectralFilter.M,
            MaximumLocalDistanceLy: 20,
            MinimumRadialDistanceLy: 900,
            MaximumRadialDistanceLy: 1_100,
            MinimumNorthLy: 0,
            MaximumNorthLy: 10,
            MinimumLuminositySolar: 0.1,
            MaximumAbsoluteMagnitude: 12,
            NamedOnly: true);

        await Assert.That(filter.Matches(red, anchor, project)).IsTrue();
        await Assert.That(filter.Matches(blue, anchor, project)).IsFalse();
    }

    [Test]
    public async Task Sol_slice_filter_uses_the_same_zero_based_sector_addressing()
    {
        var project = new CartographyProject { AnchorId = "sol" };
        var angle = CartographySectors.SolGalactocentricAzimuthDegrees * Math.PI / 180;
        var anchor = new CartographyStar(
            "sol",
            "Sol",
            CartographySectors.SolGalactocentricRadiusLy * Math.Cos(angle),
            CartographySectors.SolGalactocentricRadiusLy * Math.Sin(angle),
            0,
            CartographyStarKind.Capital,
            SpectralClass.G,
            1,
            4.83);
        var inSlice = new CartographyStar(
            "in-slice",
            "In slice",
            anchor.X + 10 * Math.Cos(angle),
            anchor.Y + 10 * Math.Sin(angle),
            0,
            CartographyStarKind.Star,
            SpectralClass.K,
            0.5,
            6);
        var outside = new CartographyStar(
            "outside",
            "Outside",
            -anchor.X,
            -anchor.Y,
            0,
            CartographyStarKind.Star,
            SpectralClass.K,
            0.5,
            6);
        project.AddStar(anchor);
        project.AddStar(inSlice);
        project.AddStar(outside);

        var filter = new CartographyFilter(SolSectorOnly: true);

        await Assert.That(filter.Matches(inSlice, anchor, project)).IsTrue();
        await Assert.That(filter.Matches(outside, anchor, project)).IsFalse();
    }

    [Test]
    public async Task Sol_sector_is_a_real_galactocentric_slice_of_the_generated_catalog()
    {
        var project = CartographyProject.CreateGeneratedSolSector();

        await Assert.That(project.Title).Contains(CartographySectors.SolSectorCode);
        await Assert.That(project.Stars.Count).IsEqualTo(64_806);
        await Assert.That(project.Anchor?.Name).IsEqualTo("Sol");
        await Assert.That(project.Stars.All(star => CartographySectors.IsSolSector(star, project))).IsTrue();
        await Assert.That(project.Stars.Any(star => star.Id == project.AnchorId)).IsTrue();
    }

    [Test]
    public async Task Sector_codes_use_zero_based_numeric_azimuth_and_radial_indices()
    {
        var project = new CartographyProject();
        var sector = CartographySectors.Describe(new CartographyStar("test", "Test", 3_500, 0, 0), project);

        await Assert.That(sector.Code).IsEqualTo("AZ00-R03");
        await Assert.That(Math.Abs(sector.AngleStartDegrees + 1.8)).IsLessThan(1e-9);
        await Assert.That(Math.Abs(sector.AngleEndDegrees - 1.8)).IsLessThan(1e-9);
        await Assert.That(sector.RadiusStartLy).IsEqualTo(3_000);
        await Assert.That(sector.RadiusEndLy).IsEqualTo(4_000);
    }

    [Test]
    public async Task Further_out_slice_keeps_galactocentric_addressing()
    {
        var project = new CartographyProject();
        var radius = 20_500d;
        var angle = 43.2 * Math.PI / 180;
        var point = new CartographyStar(
            "outer-slice-test",
            "Outer slice test",
            radius * Math.Cos(angle),
            radius * Math.Sin(angle),
            0);

        var sector = CartographySectors.Describe(point, project);
        var projected = CartographyProjectionMath.Project(
            point,
            new CartographyStar("sol", "Sol", CartographySectors.SolGalactocentricRadiusLy, 0, 0),
            CartographyProjection.GalacticPlane);

        await Assert.That(sector.Code).IsEqualTo("AZ12-R20");
        await Assert.That(sector.RadiusStartLy).IsEqualTo(20_000);
        await Assert.That(sector.RadiusEndLy).IsEqualTo(21_000);
        await Assert.That(Math.Abs(projected.X - point.Y)).IsLessThan(1e-9);
        await Assert.That(Math.Abs(projected.Y - (CartographySectors.SolGalactocentricRadiusLy - point.X)))
            .IsLessThan(1e-9);
    }

    [Test]
    public async Task Galactic_plane_places_the_core_up_on_the_centerline()
    {
        var anchorAngle = 7.2 * Math.PI / 180;
        var anchor = new CartographyStar(
            "sol",
            "Sol",
            CartographySectors.SolGalactocentricRadiusLy * Math.Cos(anchorAngle),
            CartographySectors.SolGalactocentricRadiusLy * Math.Sin(anchorAngle),
            0);
        var core = new CartographyStar("core", "Galactic core", 0, 0, 0);

        var projected = CartographyProjectionMath.Project(core, anchor, CartographyProjection.GalacticPlane);

        await Assert.That(Math.Abs(projected.X)).IsLessThan(1e-9);
        await Assert.That(projected.Y).IsGreaterThan(0);
    }

    [Test]
    public async Task Code_generated_field_builds_a_bounded_hop_network()
    {
        var project = CartographyProject.CreateGeneratedCatalog();
        var edges = CartographyRoutePlanner.BuildNetwork(project, 10);

        await Assert.That(edges.Count).IsGreaterThan(0);
        await Assert.That(edges.All(edge => edge.DistanceLy <= 10.000001)).IsTrue();
    }

    [Test]
    public async Task Local_projections_make_coreward_positive_and_preserve_elevation_axes()
    {
        var anchor = new CartographyStar("sol", "Sol", 1_000, 0, 0);
        var point = new CartographyStar("test", "Test", 990, 5, 2);

        await Assert.That(CartographyProjectionMath.Project(point, anchor, CartographyProjection.GalacticPlane))
            .IsEqualTo((5d, 10d));
        await Assert.That(CartographyProjectionMath.Project(point, anchor, CartographyProjection.LocalPlane))
            .IsEqualTo((10d, 5d));
        await Assert.That(CartographyProjectionMath.Project(point, anchor, CartographyProjection.CorewardElevation))
            .IsEqualTo((10d, 2d));
        await Assert.That(CartographyProjectionMath.Project(point, anchor, CartographyProjection.SpinwardElevation))
            .IsEqualTo((5d, 2d));
    }

    [Test]
    public async Task Route_planner_prefers_valid_intermediate_hops()
    {
        var project = new CartographyProject();
        project.AddStar(new CartographyStar("a", "A", 0, 0, 0));
        project.AddStar(new CartographyStar("b", "B", 6, 0, 0));
        project.AddStar(new CartographyStar("c", "C", 12, 0, 0));

        var network = CartographyRoutePlanner.BuildNetwork(project, 10);
        var route = CartographyRoutePlanner.FindRoute(project, "a", "c", 10);

        await Assert.That(network.Any(edge =>
            (edge.FromId == "a" && edge.ToId == "c") ||
            (edge.FromId == "c" && edge.ToId == "a"))).IsFalse();
        await Assert.That(route).IsNotNull();
        await Assert.That(route!.Points.Select(point => point.Id).ToArray()).IsEquivalentTo(["a", "b", "c"]);
        await Assert.That(route.Edges.Count).IsEqualTo(2);
        await Assert.That(route.DistanceLy).IsEqualTo(12);
    }

    [Test]
    public async Task Route_planner_reports_disconnected_points()
    {
        var project = new CartographyProject();
        project.AddStar(new CartographyStar("a", "A", 0, 0, 0));
        project.AddStar(new CartographyStar("c", "C", 25, 0, 0));

        await Assert.That(CartographyRoutePlanner.FindRoute(project, "a", "c", 10)).IsNull();
    }

    [Test]
    public async Task Svg_export_contains_directionality_projection_and_sector_labels()
    {
        var project = CartographyProject.CreateDemo();
        var network = CartographyRoutePlanner.BuildNetwork(project, 10);
        var svg = CartographySvgExporter.Compose(
            project,
            CartographyProjection.LocalPlane,
            network,
            [],
            800,
            600);

        await Assert.That(svg.StartsWith("<svg ", StringComparison.Ordinal)).IsTrue();
        await Assert.That(svg).Contains("+X rimward");
        await Assert.That(svg).Contains("Local galactic plane");
        await Assert.That(svg).Contains("Sol <tspan");
        await Assert.That(svg).Contains($"[{CartographySectors.SolSectorCode}]");

        var unlabeledSvg = CartographySvgExporter.Compose(
            project,
            CartographyProjection.LocalPlane,
            [],
            [],
            800,
            600,
            showLabels: false);
        await Assert.That(unlabeledSvg).Contains("Sol <tspan");
        await Assert.That(unlabeledSvg).Contains("#ffb088");

        var galacticSvg = CartographySvgExporter.Compose(
            project,
            CartographyProjection.GalacticPlane,
            [],
            [],
            800,
            600);
        await Assert.That(galacticSvg).Contains("Galactic core");

        var solSectorSvg = CartographySvgExporter.Compose(
            CartographyProject.CreateGeneratedCatalog(),
            CartographyProjection.GalacticPlane,
            [],
            [],
            800,
            600,
            solSectorView: true);
        await Assert.That(solSectorSvg).Contains(CartographySectors.SolSectorCode);
        await Assert.That(solSectorSvg).Contains("Sol-containing 3.6° slice");
    }
}
