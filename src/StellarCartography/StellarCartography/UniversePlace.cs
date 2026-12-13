namespace StellarCartography;

/// <summary>One decided place. Coordinates are kept so a waypoint can live outside the catalog.</summary>
public sealed class UniversePlace
{
    public string Id { get; set; } = "";

    public string FictionName { get; set; } = "";

    public string Kind { get; set; } = nameof(CartographyStarKind.Star);

    public string Note { get; set; } = "";

    public bool Waypoint { get; set; }

    public double X { get; set; }

    public double Y { get; set; }

    public double Z { get; set; }
}
