using Novolis.Economy;
using Novolis.Economy.Logistics;
using Novolis.Economy.Production;
using Novolis.Economy.Simulation;

namespace SinsOfACapitalismTycoon.Universe;

/// <summary>
/// Free / deadhead and loaded destination cards from the real HYG / Cartographer neighborhood
/// using shared <see cref="CalypsoRouteTiming"/> / <see cref="CalypsoFtlClock"/>.
/// </summary>
internal static class NeighborhoodRouteBoard
{
  public sealed record DestinationCard(
    string SystemId,
    string Name,
    double DistanceLy,
    long TransitHours,
    decimal FuelCost,
    decimal Tolls,
    decimal DailyCost,
    decimal LienForecast,
    decimal DriveWearEstimate,
    string Risk,
    string BlockReason,
    bool Reachable,
    bool Affordable,
    decimal ExpectedArrivalCash,
    decimal NetAfterCosts,
    string TimingSummary,
    string Calculation,
    string MarketHighlight,
    string JobDemand,
    CalypsoRouteTiming? Timing)
  {
    public bool CanDepartEmpty => Reachable && Affordable && string.IsNullOrEmpty(BlockReason);
    public string WhyBlocked => string.IsNullOrEmpty(BlockReason) ? "" : BlockReason;
  }

  public static IReadOnlyList<DestinationCard> ListFrom(
    EconomySimulation sim,
    CampaignWorld.Ids ids,
    string currentSystemId,
    decimal cash,
    decimal manifestUsed = 0m,
    int take = 24)
  {
    if (!ids.Bridge.BySystemId.TryGetValue(currentSystemId, out var from)
        || !ids.Bridge.Graph.Adjacency.TryGetValue(currentSystemId, out var edges))
      return [];

    var world = sim.State.World;
    var day = sim.State.Clock.Date.DayIndex;
    var principal = ids.Registry.TryGet(ids.Carrier)?.LienPrincipal ?? 0m;
    var rated = ids.Registry.TryGet(ids.Carrier)?.RatedLife ?? 100m;
    var premium = ids.Registry.TryGet(ids.Carrier) is { } ship
      ? ids.Registry.QuotePremiumDue(ship)
      : 0m;
    var haveFuel = world.Inventory.GetQuantity(
      new InventoryKey(ids.Carrier, from.LocationId, ids.Fuel)).Value;
    var wage = world.Policy.WageRatePerHour.Amount;
    var fuelUnit = world.TransportFuelUnitCost.Amount;
    var cards = new List<DestinationCard>();

    foreach (var edge in edges.OrderBy(e => e.DistanceLy).ThenBy(e => e.To.Value, StringComparer.Ordinal))
    {
      if (!ids.Bridge.BySystemId.TryGetValue(edge.To.Value, out var dest))
        continue;

      if (RouteHighlight.BetweenSystems(ids, currentSystemId, dest.SystemId).Count == 0)
        continue;

      cards.Add(BuildCard(
        sim, ids, world, from, dest, edge.DistanceLy, cash, haveFuel, wage, fuelUnit,
        premium, principal, day, rated, manifestUsed));
      if (cards.Count >= take)
        break;
    }

    // Multi-hop notables already on the bridge (Capella, etc.) if not adjacent.
    foreach (var hub in ids.Bridge.Hubs
               .Where(h => !h.SystemId.Equals(currentSystemId, StringComparison.OrdinalIgnoreCase))
               .OrderBy(h => h.Star.Coords.DistanceFromOrigin)
               .Take(take))
    {
      if (cards.Any(c => c.SystemId.Equals(hub.SystemId, StringComparison.OrdinalIgnoreCase)))
        continue;

      var path = RouteHighlight.BetweenSystems(ids, currentSystemId, hub.SystemId);
      if (path.Count == 0)
      {
        cards.Add(new DestinationCard(
          hub.SystemId, hub.Name, 0, 0, 0, 0, 0, 0, 0,
          "Unreachable", "No civilian corridor from this dock.",
          Reachable: false, Affordable: false, ExpectedArrivalCash: cash, NetAfterCosts: 0,
          TimingSummary: "—", Calculation: "No route on the HYG neighborhood graph.",
          MarketHighlight: MarketLine(ids, hub.SystemId), JobDemand: DemandLine(sim, ids, hub.SystemId),
          Timing: null));
        continue;
      }

      var ly = 0.0;
      foreach (var hop in path)
      {
        if (ids.Bridge.Graph.Adjacency.TryGetValue(hop.FromId, out var hops))
        {
          var match = hops.FirstOrDefault(e => e.To.Value.Equals(hop.ToId, StringComparison.OrdinalIgnoreCase));
          if (match is not null)
            ly += match.DistanceLy;
        }
      }

      cards.Add(BuildCard(
        sim, ids, world, from, hub, ly, cash, haveFuel, wage, fuelUnit,
        premium, principal, day, rated, manifestUsed));
      if (cards.Count >= take)
        break;
    }

    return cards
      .OrderByDescending(c => c.CanDepartEmpty)
      .ThenBy(c => c.DistanceLy)
      .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
      .Take(take)
      .ToList();
  }

  private static DestinationCard BuildCard(
    EconomySimulation sim,
    CampaignWorld.Ids ids,
    EconomyWorld world,
    AstroEconomyBridge.HubBinding from,
    AstroEconomyBridge.HubBinding dest,
    double distanceLy,
    decimal cash,
    decimal haveFuel,
    decimal wage,
    decimal fuelUnit,
    decimal premium,
    decimal principal,
    int day,
    decimal rated,
    decimal manifestUsed)
  {
    var profile = TransitProfile.StandardCommercial;
    if (!ItineraryPlanner.TryPlan(
          from.HubId, dest.HubId, ids.Hull.CargoCapacity, ids.Hull, world.Corridors,
          out var itinerary, profile))
    {
      return new DestinationCard(
        dest.SystemId, dest.Name, distanceLy, 0, 0, 0, 0, 0, 0,
        "Blocked", "Itinerary planner could not schedule this corridor.",
        Reachable: false, Affordable: false, cash, 0,
        "—", "No Economy itinerary for this pair.",
        MarketLine(ids, dest.SystemId), DemandLine(sim, ids, dest.SystemId), null);
    }

    var timing = CalypsoRouteTiming.Describe(itinerary, world, ids.Bridge, profile);
    var est = HaulCostEstimator.Estimate(
      itinerary, world.Corridors, ids.Hull, Money.From(wage), Money.From(fuelUnit), profile);
    var portFee = PortTier.DockStandingFee(PortTier.ForRole(from.Role));
    var wear = TransitProfiles.Factors(profile).WearPerUnderwayHour;
    var forecast = HaulQuote.Forecast(
      0m, 0m, est.FuelUnits, haveFuel, ids.Hull.FuelTankCapacity.Value,
      est.Tolls.Amount, wage, ids.Hull.CrewLaborPerUnderwayHour, premium, portFee,
      wear, rated, timing.ScheduledHours);
    var lien = HaulQuote.ForecastLien(principal, day, timing.ScheduledHours);
    var tripCash = forecast.Fuel + forecast.Tolls + forecast.Daily + HaulQuote.LevyCash + lien;
    var arrival = cash - tripCash;
    var affordable = arrival >= StationExchange.CashReserve || manifestUsed > 0m;
    var block = "";
    if (!affordable)
      block = $"Needs about {HaulQuote.Credits(tripCash + StationExchange.CashReserve)} credits liquid after reserve.";
    if (forecast.Fuel > 0m && haveFuel + ids.Hull.FuelTankCapacity.Value < est.FuelUnits)
      block = string.IsNullOrEmpty(block)
        ? "Fuel tank cannot cover the first-leg burn."
        : block + " Fuel tank short.";

    var risk = timing.DistanceLy > 12 || timing.Baseline.HopCount > 2
      ? "Riskier"
      : timing.DistanceLy > 5 ? "Standard" : "Safer";
    var wearPts = (int)Math.Round(timing.ScheduledHours * wear / 90m, MidpointRounding.AwayFromZero);

    return new DestinationCard(
      dest.SystemId,
      dest.Name,
      timing.DistanceLy,
      timing.ScheduledHours,
      forecast.Fuel,
      est.Tolls.Amount,
      forecast.Daily,
      lien,
      wearPts,
      risk,
      block,
      Reachable: true,
      Affordable: affordable && string.IsNullOrEmpty(block),
      ExpectedArrivalCash: arrival,
      NetAfterCosts: -tripCash,
      TimingSummary: timing.Summary,
      Calculation: timing.Calculation,
      MarketHighlight: MarketLine(ids, dest.SystemId),
      JobDemand: DemandLine(sim, ids, dest.SystemId),
      Timing: timing);
  }

  private static string MarketLine(CampaignWorld.Ids ids, string systemId)
  {
    if (!ids.Sites.TryGetValue(systemId, out var site))
      return "No market tape";
    return site.Hub.Role switch
    {
      Novolis.Astro.Assessment.SystemRole.Capital => "Capital surplus · provisions cheap",
      Novolis.Astro.Assessment.SystemRole.Industrial => "Industrial imports · parts demand",
      Novolis.Astro.Assessment.SystemRole.Mining => "Mining outpost · ore surplus",
      Novolis.Astro.Assessment.SystemRole.Inhabited => "Settled demand · goods + passengers",
      Novolis.Astro.Assessment.SystemRole.Transit => "Transit junction · mail & bunks",
      _ => $"{site.Hub.Role} station demand",
    };
  }

  private static string DemandLine(EconomySimulation sim, CampaignWorld.Ids ids, string systemId)
  {
    var live = CaptainJobBoard.ListLiveFreight(sim, ids, TransitProfile.StandardCommercial, systemId, take: 8);
    var atDock = live.Count(j => j.AtOrigin);
    return atDock == 0
      ? "Quiet berth · 0 contracts at arrival"
      : $"{atDock} freight ask{(atDock == 1 ? "" : "s")} likely at arrival";
  }
}
