using Novolis.Apps.Shared;
using Novolis.Economy;
using Novolis.Economy.Logistics;
using Novolis.Economy.Simulation;

namespace SinsOfACapitalismTycoon.Universe;

/// <summary>Continuity clock and the integral Economy schedule for the very same itinerary.</summary>
internal sealed record CalypsoRouteTiming(IReadOnlyList<double> HopsLy, IReadOnlyList<string> Stops,
  IReadOnlyList<TransportHubId> HubIds,
  CalypsoFtlClock.Passage Baseline, long ScheduledHours, TransitProfile Profile)
{
  // Economy calls at n+1 hubs. 4 h per corridor + 2 h per call gives
  // 6(n−1)+8 for n corridors. Port congestion can add to the normal call time.
  public const long NormalHubHours = 2;
  public const long CorridorFixedHours = (long)CalypsoFtlClock.FlythroughHours - NormalHubHours;

  public double DistanceLy => Baseline.LightYears;
  public string Summary => $"{DistanceLy:0.00} ly · {ScheduledHours / 24m:0.00} d FTL schedule";
  public string Calculation =>
    $"{string.Join(" → ", Stops)}\n"
    + $"{DistanceLy:0.00} ly ({DistanceLy / CalypsoFtlClock.LightYearsPerParsec:0.00} pc) · {Baseline.HopCount} {(Baseline.HopCount == 1 ? "hop" : "hops")}\n"
    + $"{CalypsoFtlClock.HoursPerLightYear:0.##} h/ly × {DistanceLy:0.00000} ly ÷ {Baseline.CruiseFactor:0.00} ≈ {Baseline.JumpspaceHours:0.00} h in jumpspace\n"
    + $"+ {Baseline.TurnaroundHours:0.##} h flythrough + {Baseline.RealspaceHours:0.##} h endpoints"
    + $" = {Baseline.ElapsedHours:0.00} h baseline\n"
    + $"{ProfileLabel(Profile)}: {ScheduledHours} h scheduled, {ScheduledHours - Baseline.ElapsedHours:+0.00;-0.00;0.00} h vs baseline. "
    + "Whole-hour game clock and port schedule; berth queues can add time. Drive condition affects operating risk, not distance.";

  public static long CorridorHours(double distanceLy) =>
    checked((long)Math.Ceiling(CalypsoFtlClock.Calculate([distanceLy]).JumpspaceHours) + CorridorFixedHours);

  public static CalypsoRouteTiming Describe(Itinerary path, EconomyWorld world,
    AstroEconomyBridge.BridgeResult bridge, TransitProfile profile)
  {
    var stops = new List<string>(path.LegCount + 1);
    var hubs = new List<TransportHubId>(path.LegCount + 1);
    var distances = new List<double>(path.LegCount);
    long scheduled = 0;
    foreach (var id in path.CorridorIds)
    {
      var corridor = world.Corridors[id];
      if (distances.Count == 0)
      {
        stops.Add(world.Hubs[corridor.From].Name);
        hubs.Add(corridor.From);
        scheduled += world.Hubs[corridor.From].DwellHours;
      }
      distances.Add(bridge.DistanceByCorridor[id]);
      stops.Add(world.Hubs[corridor.To].Name);
      hubs.Add(corridor.To);
      scheduled += TransitProfiles.EffectiveHours(corridor, profile) + world.Hubs[corridor.To].DwellHours;
    }

    return new(distances, stops, hubs, CalypsoFtlClock.Calculate(distances), scheduled, profile);
  }

  private static string ProfileLabel(TransitProfile profile) => profile switch
  {
    TransitProfile.SlowEconomic => "Economical drive schedule",
    TransitProfile.PriorityCommercial => "Priority drive schedule",
    _ => "Standard drive schedule",
  };
}
