namespace StellarCartography;

/// <summary>A named shortest path saved with the universe decisions.</summary>
public sealed class UniverseRoute
{
    public string Name { get; set; } = "";

    public string FromId { get; set; } = "";

    public string ToId { get; set; } = "";

    public double MaximumHopLy { get; set; } = 10;

    public List<string> PointIds { get; set; } = [];

    public double DistanceLy { get; set; }

    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
}
