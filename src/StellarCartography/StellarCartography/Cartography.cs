using System.Globalization;
using Novolis.Astro.Abstractions;
using Novolis.Astro.Catalog;
using Novolis.Astro.Catalog.Data;

namespace StellarCartography;

/// <summary>Projection used by the independent stellar cartography workspace.</summary>
internal enum CartographyProjection
{
    GalacticPlane,
    LocalPlane,
    CorewardElevation,
    SpinwardElevation,
}

/// <summary>Code-generated HYG volume exposed by the cartography workspace.</summary>
internal enum CartographyCatalogVolume
{
    HygFull150pc,
    HygFull250pc,
    HygFull500pc,
}

internal static class CartographyCatalogVolumes
{
    public static IReadOnlyList<StarSystem> Pack(CartographyCatalogVolume volume) => volume switch
    {
        CartographyCatalogVolume.HygFull150pc => CatalogPacks.HygFull150pc,
        CartographyCatalogVolume.HygFull250pc => CatalogPacks.HygFull250pc,
        CartographyCatalogVolume.HygFull500pc => CatalogPacks.HygFull500pc,
        _ => throw new ArgumentOutOfRangeException(nameof(volume), volume, "Unknown cartography catalog volume."),
    };

    public static int RadiusPc(CartographyCatalogVolume volume) => volume switch
    {
        CartographyCatalogVolume.HygFull150pc => 150,
        CartographyCatalogVolume.HygFull250pc => 250,
        CartographyCatalogVolume.HygFull500pc => 500,
        _ => throw new ArgumentOutOfRangeException(nameof(volume), volume, "Unknown cartography catalog volume."),
    };

    public static string DisplayLabel(CartographyCatalogVolume volume) =>
        $"{RadiusPc(volume)} pc · {Pack(volume).Count.ToString("N0", CultureInfo.InvariantCulture)} systems";
}

/// <summary>Visual role for a cartography point. It has no manuscript meaning.</summary>
internal enum CartographyStarKind
{
    Star,
    Relay,
    Hub,
    Capital,
}

/// <summary>A galactocentric star/system point in light-year units.</summary>
internal sealed record CartographyStar(
    string Id,
    string Name,
    double X,
    double Y,
    double Z,
    CartographyStarKind Kind = CartographyStarKind.Star,
    SpectralClass SpectralClass = SpectralClass.Unknown,
    double? LuminositySolar = null,
    double? AbsoluteMagnitude = null)
{
    /// <summary>Planar distance from the galactic centre, in light-years.</summary>
    public double RadialDistanceLy => Math.Sqrt((X * X) + (Y * Y));
}

/// <summary>Broad spectral groups exposed by the cartography filter panel.</summary>
internal enum CartographySpectralFilter
{
    All,
    HotAndBlueWhite,
    G,
    K,
    M,
    CoolDwarfs,
    CompactObjects,
    Unknown,
}

/// <summary>
/// Presentation-only filters for a cartography view. They never mutate the
/// generated catalog and do not constrain route planning.
/// </summary>
internal sealed record CartographyFilter(
    string SearchText = "",
    CartographySpectralFilter Spectral = CartographySpectralFilter.All,
    double? MaximumLocalDistanceLy = null,
    double? MinimumRadialDistanceLy = null,
    double? MaximumRadialDistanceLy = null,
    double? MinimumNorthLy = null,
    double? MaximumNorthLy = null,
    double? MinimumLuminositySolar = null,
    double? MaximumAbsoluteMagnitude = null,
    string SectorCode = "",
    bool NamedOnly = false,
    bool SolSectorOnly = false)
{
    public bool IsActive => !string.IsNullOrWhiteSpace(SearchText)
        || Spectral != CartographySpectralFilter.All
        || MaximumLocalDistanceLy is not null
        || MinimumRadialDistanceLy is not null
        || MaximumRadialDistanceLy is not null
        || MinimumNorthLy is not null
        || MaximumNorthLy is not null
        || MinimumLuminositySolar is not null
        || MaximumAbsoluteMagnitude is not null
        || !string.IsNullOrWhiteSpace(SectorCode)
        || NamedOnly
        || SolSectorOnly;

    public bool Matches(CartographyStar star, CartographyStar anchor, CartographyProject project)
    {
        var query = SearchText.Trim();
        if (query.Length > 0
            && !star.Id.Contains(query, StringComparison.OrdinalIgnoreCase)
            && !star.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!MatchesSpectral(star.SpectralClass))
            return false;

        if (NamedOnly
            && (string.IsNullOrWhiteSpace(star.Name)
                || string.Equals(star.Name, star.Id, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (MaximumLocalDistanceLy is { } maximumLocalDistance
            && DistanceLy(star, anchor) > maximumLocalDistance)
        {
            return false;
        }

        if (MinimumRadialDistanceLy is { } minimumRadialDistance
            && star.RadialDistanceLy < minimumRadialDistance)
        {
            return false;
        }

        if (MaximumRadialDistanceLy is { } maximumRadialDistance
            && star.RadialDistanceLy > maximumRadialDistance)
        {
            return false;
        }

        if (MinimumNorthLy is { } minimumNorth && star.Z < minimumNorth)
            return false;

        if (MaximumNorthLy is { } maximumNorth && star.Z > maximumNorth)
            return false;

        if (MinimumLuminositySolar is { } minimumLuminosity
            && (star.LuminositySolar is not { } luminosity || luminosity < minimumLuminosity))
        {
            return false;
        }

        if (MaximumAbsoluteMagnitude is { } maximumMagnitude
            && (star.AbsoluteMagnitude is not { } magnitude || magnitude > maximumMagnitude))
        {
            return false;
        }

        var sectorQuery = SectorCode.Trim();
        if (sectorQuery.Length > 0)
        {
            var sector = CartographySectors.Describe(star, project).Code;
            if (!string.Equals(sector, sectorQuery, StringComparison.OrdinalIgnoreCase)
                && !sector.StartsWith(sectorQuery + "-", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return !SolSectorOnly || CartographySectors.IsSolSector(star, project);
    }

    static double DistanceLy(CartographyStar left, CartographyStar right)
    {
        var dx = left.X - right.X;
        var dy = left.Y - right.Y;
        var dz = left.Z - right.Z;
        return Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
    }

    bool MatchesSpectral(SpectralClass spectralClass) => Spectral switch
    {
        CartographySpectralFilter.All => true,
        CartographySpectralFilter.HotAndBlueWhite => spectralClass is SpectralClass.O
            or SpectralClass.B
            or SpectralClass.A
            or SpectralClass.F,
        CartographySpectralFilter.G => spectralClass == SpectralClass.G,
        CartographySpectralFilter.K => spectralClass == SpectralClass.K,
        CartographySpectralFilter.M => spectralClass == SpectralClass.M,
        CartographySpectralFilter.CoolDwarfs => spectralClass is SpectralClass.L
            or SpectralClass.T
            or SpectralClass.Y,
        CartographySpectralFilter.CompactObjects => spectralClass is SpectralClass.WD
            or SpectralClass.NS
            or SpectralClass.BH,
        CartographySpectralFilter.Unknown => spectralClass == SpectralClass.Unknown,
        _ => true,
    };
}

internal static class CartographyVisuals
{
    public static double Radius(CartographyStar star)
    {
        var baseRadius = star.Kind switch
        {
            CartographyStarKind.Capital => 6,
            CartographyStarKind.Hub => 4,
            CartographyStarKind.Relay => 2.5,
            _ => 1.5,
        };
        var luminosityBoost = star.LuminositySolar is > 0
            ? Math.Clamp(Math.Log10(star.LuminositySolar.Value + 1) * 0.9, 0, 1.8)
            : 0;
        return Math.Min(6, Math.Max(baseRadius, baseRadius + luminosityBoost));
    }

    public static string ColorHex(SpectralClass spectralClass) => spectralClass switch
    {
        SpectralClass.O or SpectralClass.B => "#8ea9d8",
        SpectralClass.A or SpectralClass.F => "#b9c8df",
        SpectralClass.G => "#d7c98b",
        SpectralClass.K => "#d6ad78",
        SpectralClass.M => "#cf8e7d",
        SpectralClass.L or SpectralClass.T or SpectralClass.Y => "#b28fb8",
        SpectralClass.WD => "#adbfdf",
        _ => "#c5c9d1",
    };
}

/// <summary>A routable edge between two cartography points.</summary>
internal sealed record CartographyRouteEdge(
    string Id,
    string FromId,
    string ToId,
    double DistanceLy,
    string BandTag);

/// <summary>Shortest-path result for a selected cartography route.</summary>
internal sealed record CartographyRouteResult(
    IReadOnlyList<CartographyStar> Points,
    IReadOnlyList<CartographyRouteEdge> Edges,
    double DistanceLy);

/// <summary>
/// Session-only stellar cartography data. It deliberately has no book, manuscript,
/// chapter, or canon dependency.
/// </summary>
internal sealed class CartographyProject
{
    public string Title { get; set; } = "Untitled stellar field";

    /// <summary>Galactocentric +X is rimward on the fixed reference ray.</summary>
    public double PrimeReferenceDegrees { get; set; }

    public string PrimeReferenceLabel { get; set; } = "Galactic reference ray";

    public double GalaxyRadiusLy { get; set; } = CartographySectors.DefaultGalaxyRadiusLy;

    public double SectorBandLy { get; set; } = CartographySectors.DefaultRadialBandLy;

    public int SectorAngularSlices { get; set; } = CartographySectors.DefaultAngularSlices;

    /// <summary>Point used as the local map origin. Sector codes remain galactocentric.</summary>
    public string AnchorId { get; set; } = "sol";

    public List<CartographyStar> Stars { get; } = [];

    readonly HashSet<string> _knownIds = new(StringComparer.OrdinalIgnoreCase);

    public CartographyStar? Anchor => Stars.FirstOrDefault(star =>
        string.Equals(star.Id, AnchorId, StringComparison.OrdinalIgnoreCase));

    public void AddStar(CartographyStar star)
    {
        ArgumentNullException.ThrowIfNull(star);
        if (!_knownIds.Add(star.Id))
            throw new ArgumentException($"A cartography point named '{star.Id}' already exists.", nameof(star));
        Stars.Add(star);
    }

    public void ReplaceStar(CartographyStar star)
    {
        ArgumentNullException.ThrowIfNull(star);
        var index = Stars.FindIndex(candidate => string.Equals(candidate.Id, star.Id, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            AddStar(star);
            return;
        }

        Stars[index] = star;
    }

    public string AllocateId(string name)
    {
        var slug = new string(name
            .Trim()
            .ToLowerInvariant()
            .Select(ch => char.IsLetterOrDigit(ch) ? ch : '-')
            .ToArray())
            .Trim('-');
        if (string.IsNullOrWhiteSpace(slug))
            slug = "point";

        var candidate = slug;
        var suffix = 2;
        while (_knownIds.Contains(candidate))
            candidate = slug + "-" + suffix++;
        return candidate;
    }

    /// <summary>
    /// Loads a code-generated full HYG volume into the cartography frame.
    /// The source pack is Sol-centered with +X coreward; this map stores
    /// galactocentric +X rimward so sector shells are direct.
    /// </summary>
    public static CartographyProject CreateGeneratedCatalog(
        CartographyCatalogVolume volume = CartographyCatalogVolume.HygFull500pc)
    {
        var radiusPc = CartographyCatalogVolumes.RadiusPc(volume);
        var project = new CartographyProject
        {
            Title = $"HYG {radiusPc} pc code-generated full volume",
            AnchorId = "0",
        };

        foreach (var system in CartographyCatalogVolumes.Pack(volume))
        {
            var id = system.Id.Value;
            var name = string.IsNullOrWhiteSpace(system.Name) ? id : system.Name.Trim();
            var kind = string.Equals(id, "0", StringComparison.OrdinalIgnoreCase)
                ? CartographyStarKind.Capital
                : CartographyStarKind.Star;
            var global = ToGalactocentric(system.Coords.X, system.Coords.Y);
            project.AddStar(new CartographyStar(
                id,
                name,
                global.X,
                global.Y,
                system.Coords.Z,
                kind,
                system.SpectralClass,
                system.LuminositySolar,
                system.AbsoluteMagnitude));
        }

        return project;
    }

    /// <summary>
    /// Creates the galactocentric sector containing Sol from the same generated
    /// source catalog. This is a derived view, not a Sol-centered re-generation.
    /// </summary>
    public static CartographyProject CreateGeneratedSolSector(
        CartographyCatalogVolume volume = CartographyCatalogVolume.HygFull500pc)
    {
        var source = CreateGeneratedCatalog(volume);
        var radiusPc = CartographyCatalogVolumes.RadiusPc(volume);
        var sector = new CartographyProject
        {
            Title = $"HYG {radiusPc} pc code-generated field · {CartographySectors.SolSectorCode} Sol sector",
            AnchorId = source.AnchorId,
            PrimeReferenceDegrees = source.PrimeReferenceDegrees,
            PrimeReferenceLabel = source.PrimeReferenceLabel,
            GalaxyRadiusLy = source.GalaxyRadiusLy,
            SectorBandLy = source.SectorBandLy,
            SectorAngularSlices = source.SectorAngularSlices,
        };

        foreach (var star in source.Stars.Where(star => CartographySectors.IsSolSector(star, source)))
            sector.AddStar(star);

        return sector;
    }

    public static CartographyProject CreateDemo()
    {
        var project = new CartographyProject
        {
            Title = "Local reference field",
            AnchorId = "sol",
        };

        // Global galactocentric frame: +X is rimward, +Y is spinward, +Z is galactic north.
        // Sol is deliberately placed at the centre of AZ02 rather than on the reference ray.
        AddLocal(project, "sol", "Sol", 0, 0, 0, CartographyStarKind.Capital);
        AddLocal(project, "aster-01", "Aster 01", 4.3, 0.5, -0.2, CartographyStarKind.Relay);
        AddLocal(project, "aster-02", "Aster 02", 9.8, 2.2, 0.6);
        AddLocal(project, "boreal", "Boreal", 15.4, 6.5, 0, CartographyStarKind.Hub);
        AddLocal(project, "cinder", "Cinder", 21.0, 10.5, 1.0);
        AddLocal(project, "drift", "Drift", 26.5, 14.5, -1.5, CartographyStarKind.Relay);
        AddLocal(project, "ember", "Ember", 32.5, 19.0, 0.5);
        AddLocal(project, "fallow", "Fallow", 39.0, 24.0, -0.5, CartographyStarKind.Hub);
        AddLocal(project, "gannet", "Gannet", 46.0, 28.0, 2.0);
        AddLocal(project, "horizon", "Horizon", 54.0, 34.0, -2.0, CartographyStarKind.Relay);
        AddLocal(project, "ion", "Ion", 63.0, 40.0, 1.0);
        AddLocal(project, "javelin", "Javelin", 73.0, 47.0, 4.0, CartographyStarKind.Hub);

        return project;

        static void AddLocal(
            CartographyProject project,
            string id,
            string name,
            double coreward,
            double spinward,
            double north,
            CartographyStarKind kind = CartographyStarKind.Star)
        {
            var global = ToGalactocentric(coreward, spinward);
            project.AddStar(new CartographyStar(
                id,
                name,
                global.X,
                global.Y,
                north,
                kind));
        }
    }

    static (double X, double Y) ToGalactocentric(double coreward, double spinward)
    {
        var angle = CartographySectors.SolGalactocentricAzimuthDegrees * Math.PI / 180;
        var radial = CartographySectors.SolGalactocentricRadiusLy - coreward;
        var cos = Math.Cos(angle);
        var sin = Math.Sin(angle);
        return (
            (radial * cos) - (spinward * sin),
            (radial * sin) + (spinward * cos));
    }
}

/// <summary>
/// Direction and sector rules for the independent cartography workspace.
/// The code uses zero-based numeric azimuth slices of 3.6 degrees and 1,000 ly radial shells.
/// </summary>
internal static class CartographySectors
{
    public const double DefaultGalaxyRadiusLy = 50_000;
    public const double DefaultRadialBandLy = 1_000;
    public const int DefaultAngularSlices = 100;
    // The Sun is about 8.2 kpc from the Galactic Core, not 8,200 ly.
    // 8.2 kpc × 3.26156 ly/pc ≈ 26,750 ly.
    public const double SolGalactocentricRadiusLy = 26_750;
    public const double SolGalactocentricAzimuthDegrees = 7.2;
    public const int SolAngularSlice = 2;
    public static int SolRadialBand => (int)Math.Floor(SolGalactocentricRadiusLy / DefaultRadialBandLy);
    public static string SolSectorCode => $"AZ{SolAngularSlice:00}-R{SolRadialBand:00}";

    public static CartographySector Describe(CartographyStar star, CartographyProject project)
    {
        ArgumentNullException.ThrowIfNull(star);
        ArgumentNullException.ThrowIfNull(project);

        var slices = Math.Max(1, project.SectorAngularSlices);
        var radialBand = Math.Max(1, project.SectorBandLy);
        var radius = star.RadialDistanceLy;
        var theta = NormalizeDegrees(
            Math.Atan2(star.Y, star.X) * 180 / Math.PI - project.PrimeReferenceDegrees);
        var angleWidth = 360 / (double)slices;
        var halfWidth = angleWidth / 2;
        var shiftedTheta = NormalizeDegrees(theta + halfWidth);
        var angularIndex = Math.Min(slices - 1, (int)Math.Floor(shiftedTheta / angleWidth));
        var radialIndex = Math.Max(0, (int)Math.Floor(radius / radialBand));
        var angleStart = (angularIndex * angleWidth) - halfWidth;

        return new CartographySector(
            $"AZ{angularIndex:00}-R{radialIndex:00}",
            angularIndex,
            radialIndex,
            angleStart,
            angleStart + angleWidth,
            radialIndex * radialBand,
            (radialIndex + 1) * radialBand,
            radius,
            theta);
    }

    public static double NormalizeDegrees(double degrees)
    {
        var normalized = degrees % 360;
        return normalized < 0 ? normalized + 360 : normalized;
    }

    public static bool IsSolSector(CartographyStar star, CartographyProject project) =>
        string.Equals(Describe(star, project).Code, SolSectorCode, StringComparison.OrdinalIgnoreCase);

    /// <summary>Returns the sector's global angular bounds in degrees.</summary>
    public static (double StartDegrees, double EndDegrees) GlobalAngularBounds(
        CartographyProject project,
        int angularSlice)
    {
        ArgumentNullException.ThrowIfNull(project);
        var slices = Math.Max(1, project.SectorAngularSlices);
        var index = Math.Clamp(angularSlice, 0, slices - 1);
        var width = 360 / (double)slices;
        var halfWidth = width / 2;
        var start = project.PrimeReferenceDegrees + (index * width) - halfWidth;
        return (start, start + width);
    }

    /// <summary>Returns global Cartesian coordinates for a galactocentric polar point.</summary>
    public static (double X, double Y) PolarToCartesian(double radiusLy, double angleDegrees)
    {
        var angle = angleDegrees * Math.PI / 180;
        return (radiusLy * Math.Cos(angle), radiusLy * Math.Sin(angle));
    }

    /// <summary>
    /// Returns the four corners of a sector in winding order: inner/start,
    /// inner/end, outer/end, outer/start.
    /// </summary>
    public static IReadOnlyList<(double RadiusLy, double AngleDegrees)> SectorCorners(
        CartographyProject project,
        int angularSlice,
        int radialBand)
    {
        ArgumentNullException.ThrowIfNull(project);
        var (start, end) = GlobalAngularBounds(project, angularSlice);
        var band = Math.Max(1, project.SectorBandLy);
        var inner = Math.Max(0, radialBand) * band;
        var outer = (Math.Max(0, radialBand) + 1) * band;
        return
        [
            (inner, start),
            (inner, end),
            (outer, end),
            (outer, start),
        ];
    }
}

internal sealed record CartographySector(
    string Code,
    int AngularSlice,
    int RadialBand,
    double AngleStartDegrees,
    double AngleEndDegrees,
    double RadiusStartLy,
    double RadiusEndLy,
    double RadiusLy,
    double AngleDegrees)
{
    public string Detail =>
        $"{Code} · {RadiusStartLy:0}-{RadiusEndLy:0} ly from core · " +
        $"{AngleStartDegrees:0.0}-{AngleEndDegrees:0.0}° spinward from reference ray";
}

internal static class CartographyProjectionMath
{
    public static (double X, double Y) Project(
        CartographyStar star,
        CartographyStar anchor,
        CartographyProjection projection)
    {
        var deltaX = star.X - anchor.X;
        var deltaY = star.Y - anchor.Y;
        var deltaZ = star.Z - anchor.Z;
        var anchorAngle = Math.Atan2(anchor.Y, anchor.X);
        var outwardX = Math.Cos(anchorAngle);
        var outwardY = Math.Sin(anchorAngle);
        var spinwardX = -outwardY;
        var spinwardY = outwardX;
        var coreward = -((deltaX * outwardX) + (deltaY * outwardY));
        var spinward = (deltaX * spinwardX) + (deltaY * spinwardY);

        return projection switch
        {
            // Display basis is deliberately radial: coreward is up, spinward is right.
            // The stored star coordinates remain galactocentric Cartesian coordinates.
            CartographyProjection.GalacticPlane => (spinward, coreward),
            CartographyProjection.LocalPlane => (coreward, spinward),
            CartographyProjection.CorewardElevation => (coreward, deltaZ),
            CartographyProjection.SpinwardElevation => (spinward, deltaZ),
            _ => (coreward, spinward),
        };
    }

    /// <summary>Elevation where the three galactic axes foreshorten equally. About 35.26°.</summary>
    public const double IsometricPitch = 0.6154797086703873;

    /// <summary>Yaw around galactic north, then pitch toward the viewer. Depth is toward the camera.</summary>
    public static (double X, double Y, double Depth) Orient(
        CartographyStar star,
        CartographyStar anchor,
        double yaw,
        double pitch)
    {
        var x = star.X - anchor.X;
        var y = star.Y - anchor.Y;
        var z = star.Z - anchor.Z;
        var cosYaw = Math.Cos(yaw);
        var sinYaw = Math.Sin(yaw);
        var turnedX = (x * cosYaw) - (y * sinYaw);
        var turnedY = (x * sinYaw) + (y * cosYaw);
        var cosPitch = Math.Cos(pitch);
        var sinPitch = Math.Sin(pitch);
        var screenY = (z * cosPitch) - (turnedY * sinPitch);
        var depth = (z * sinPitch) + (turnedY * cosPitch);
        return (turnedX, screenY, depth);
    }

    /// <summary>Perspective divide. A nearer depth (toward the camera) grows on the screen.</summary>
    public static (double X, double Y) Perspective(double x, double y, double depth, double cameraDistance)
    {
        var distance = cameraDistance < 1 ? 1 : cameraDistance;
        var denominator = distance - depth;
        var nearest = distance * 0.08;
        if (denominator < nearest)
            denominator = nearest;
        var scale = distance / denominator;
        return (x * scale, y * scale);
    }

    public static string Title(CartographyProjection projection) => projection switch
    {
        CartographyProjection.GalacticPlane => "Galactocentric plane · core up",
        CartographyProjection.LocalPlane => "Local galactic plane",
        CartographyProjection.CorewardElevation => "Coreward elevation",
        CartographyProjection.SpinwardElevation => "Spinward elevation",
        _ => "Cartography",
    };

    public static string HorizontalAxis(CartographyProjection projection) => projection switch
    {
        CartographyProjection.GalacticPlane => "+spinward · ly",
        CartographyProjection.LocalPlane or CartographyProjection.CorewardElevation => "+coreward · ly",
        CartographyProjection.SpinwardElevation => "+spinward · ly",
        _ => "x · ly",
    };

    public static string VerticalAxis(CartographyProjection projection) => projection switch
    {
        CartographyProjection.GalacticPlane => "+coreward · ly",
        CartographyProjection.LocalPlane => "+spinward · ly",
        CartographyProjection.CorewardElevation or CartographyProjection.SpinwardElevation => "+galactic north · ly",
        _ => "y · ly",
    };
}

internal static class CartographyRoutePlanner
{
    public static IReadOnlyList<CartographyRouteEdge> BuildNetwork(
        CartographyProject project,
        double maximumHopLy)
    {
        var edges = new List<CartographyRouteEdge>();
        var hop = Math.Max(0.01, maximumHopLy);
        var cells = new Dictionary<CellKey, List<int>>();
        for (var i = 0; i < project.Stars.Count; i++)
        {
            var cell = CellFor(project.Stars[i], hop);
            if (!cells.TryGetValue(cell, out var contents))
            {
                contents = [];
                cells[cell] = contents;
            }
            contents.Add(i);
        }

        for (var i = 0; i < project.Stars.Count; i++)
        {
            var cell = CellFor(project.Stars[i], hop);
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    for (var dz = -1; dz <= 1; dz++)
                    {
                        if (!cells.TryGetValue(new CellKey(cell.X + dx, cell.Y + dy, cell.Z + dz), out var candidates))
                            continue;
                        foreach (var j in candidates)
                        {
                            if (j <= i)
                                continue;
                            var distance = Distance(project.Stars[i], project.Stars[j]);
                            if (distance <= hop + 1e-9)
                                edges.Add(CreateEdge(project.Stars[i], project.Stars[j], distance));
                        }
                    }
                }
            }
        }
        return edges;
    }

    public static CartographyRouteResult? FindRoute(
        CartographyProject project,
        string fromId,
        string toId,
        double maximumHopLy)
    {
        if (string.Equals(fromId, toId, StringComparison.OrdinalIgnoreCase))
        {
            var same = project.Stars.FirstOrDefault(star =>
                string.Equals(star.Id, fromId, StringComparison.OrdinalIgnoreCase));
            return same is null ? null : new CartographyRouteResult([same], [], 0);
        }

        var start = project.Stars.FindIndex(star =>
            string.Equals(star.Id, fromId, StringComparison.OrdinalIgnoreCase));
        var goal = project.Stars.FindIndex(star =>
            string.Equals(star.Id, toId, StringComparison.OrdinalIgnoreCase));
        if (start < 0 || goal < 0)
            return null;

        var neighbors = new List<(int Index, CartographyRouteEdge Edge)>[project.Stars.Count];
        for (var i = 0; i < neighbors.Length; i++)
            neighbors[i] = [];
        var indexes = project.Stars
            .Select((star, index) => (star.Id, index))
            .ToDictionary(item => item.Id, item => item.index, StringComparer.OrdinalIgnoreCase);
        foreach (var edge in BuildNetwork(project, maximumHopLy))
        {
            if (!indexes.TryGetValue(edge.FromId, out var a)
                || !indexes.TryGetValue(edge.ToId, out var b))
                continue;
            neighbors[a].Add((b, edge));
            neighbors[b].Add((a, edge with { FromId = edge.ToId, ToId = edge.FromId }));
        }

        var best = new double[project.Stars.Count];
        var cameFrom = new int[project.Stars.Count];
        var cameEdge = new CartographyRouteEdge?[project.Stars.Count];
        Array.Fill(best, double.PositiveInfinity);
        Array.Fill(cameFrom, -1);
        best[start] = 0;
        var open = new PriorityQueue<int, double>();
        open.Enqueue(start, 0);

        while (open.TryDequeue(out var current, out _))
        {
            if (current == goal)
                break;
            foreach (var neighbor in neighbors[current])
            {
                var candidate = best[current] + neighbor.Edge.DistanceLy;
                if (candidate >= best[neighbor.Index] - 1e-9)
                    continue;
                best[neighbor.Index] = candidate;
                cameFrom[neighbor.Index] = current;
                cameEdge[neighbor.Index] = neighbor.Edge;
                open.Enqueue(neighbor.Index, candidate);
            }
        }

        if (double.IsPositiveInfinity(best[goal]))
            return null;

        var pointIndexes = new List<int>();
        var edges = new List<CartographyRouteEdge>();
        for (var node = goal; node >= 0; node = cameFrom[node])
        {
            pointIndexes.Add(node);
            if (cameEdge[node] is { } edge)
                edges.Add(edge);
            if (node == start)
                break;
        }
        pointIndexes.Reverse();
        edges.Reverse();

        return new CartographyRouteResult(
            pointIndexes.Select(index => project.Stars[index]).ToArray(),
            edges,
            best[goal]);
    }

    public static double Distance(CartographyStar from, CartographyStar to)
    {
        var dx = from.X - to.X;
        var dy = from.Y - to.Y;
        var dz = from.Z - to.Z;
        return Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
    }

    static CartographyRouteEdge CreateEdge(CartographyStar from, CartographyStar to, double distance) =>
        new(
            $"edge:{from.Id}:{to.Id}",
            from.Id,
            to.Id,
            distance,
            distance <= 8 ? "primary" : distance <= 10 ? "trade" : "secondary");

    static CellKey CellFor(CartographyStar star, double size) => new(
        (int)Math.Floor(star.X / size),
        (int)Math.Floor(star.Y / size),
        (int)Math.Floor(star.Z / size));

    readonly record struct CellKey(int X, int Y, int Z);
}
