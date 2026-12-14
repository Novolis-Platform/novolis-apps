namespace Novolis.Apps.Shared;

/// <summary>Calypso civilian ST continuity clock. Distances are light-years; times are hours.</summary>
internal static class CalypsoFtlClock
{
    public const double HoursPerLightYear = 3;
    public const double FlythroughHours = 6;
    public const double EndpointHours = 4;
    public const double DesignCruise = 1;
    public const double LightYearsPerParsec = 3.261563777;

    public readonly record struct Passage(double LightYears, int HopCount, double CruiseFactor,
        double JumpspaceHours, double TurnaroundHours, double RealspaceHours)
    {
        public double ElapsedHours => JumpspaceHours + TurnaroundHours + RealspaceHours;
    }

    public static Passage Calculate(IReadOnlyList<double> lightYearsByHop, double cruiseFactor = DesignCruise)
    {
        ArgumentNullException.ThrowIfNull(lightYearsByHop);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cruiseFactor);
        if (!double.IsFinite(cruiseFactor))
            throw new ArgumentOutOfRangeException(nameof(cruiseFactor));
        if (lightYearsByHop.Count == 0)
            return new(0, 0, cruiseFactor, 0, 0, 0);

        double distance = 0, jumpspace = 0;
        foreach (var hop in lightYearsByHop)
        {
            if (!double.IsFinite(hop) || hop <= 0)
                throw new ArgumentException("Every hop must have a finite positive length in light-years.", nameof(lightYearsByHop));
            distance += hop;
            jumpspace += hop * HoursPerLightYear / cruiseFactor;
        }
        return new(distance, lightYearsByHop.Count, cruiseFactor, jumpspace,
            FlythroughHours * (lightYearsByHop.Count - 1), EndpointHours * 2);
    }
}
