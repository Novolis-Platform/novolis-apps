using Novolis.Economy;
using Novolis.Economy.Logistics;
using Novolis.Economy.Markets;
using Novolis.Economy.Simulation;

namespace SinsOfACapitalismTycoon.Universe;

/// <summary>
/// Posts one pile of Raw already at the player's dock and two delivery bids.
/// The short hop is the fat choice; the longer hop pays a bigger check for a thinner margin.
/// Existing positive dock loads are left alone. Autopilot sessions do not call this.
/// </summary>
internal static class OpeningCharter
{
  public const decimal LotSize = 12m;
  public const decimal NearMargin = 28m;
  public const decimal FarMargin = 9m;
  private static readonly Guid SellId = Guid.Parse("00000000-0000-4000-8000-00000000c401");
  private static readonly Guid NearBuyId = Guid.Parse("00000000-0000-4000-8000-00000000c402");
  private static readonly Guid FarBuyId = Guid.Parse("00000000-0000-4000-8000-00000000c403");

  public static void Post(EconomySimulation sim, CampaignWorld.Ids ids, string originSystemId)
  {
    if (!ids.Sites.TryGetValue(originSystemId, out var origin))
      return;

    var world = sim.State.World;
    if (world.Shipments.Any(s =>
          !s.IsLegacy && s.FirmId.Equals(ids.Carrier) && s.Status == ShipmentStatus.InTransit))
      return;

    var profile = TransitProfile.SlowEconomic;
    var ranked = new List<(CampaignWorld.Site Site, decimal Haul, decimal FuelList, long Hours, decimal Fuel)>();
    foreach (var site in ids.Sites.Values)
    {
      if (site.Hub.SystemId.Equals(origin.Hub.SystemId, StringComparison.OrdinalIgnoreCase))
        continue;
      if (HasOreAsk(world, ids, site.Hub.LocationId))
        continue;
      if (!ItineraryPlanner.TryPlan(
            origin.Hub.HubId, site.Hub.HubId,
            Quantity.From(LotSize), ids.Hull, world.Corridors, out var itinerary, profile))
        continue;

      var est = HaulCostEstimator.Estimate(
        itinerary, world.Corridors, ids.Hull,
        world.Policy.WageRatePerHour, world.TransportFuelUnitCost, profile);
      var hours = CalypsoRouteTiming.Describe(itinerary, world, ids.Bridge, profile).ScheduledHours;

      if (hours <= 0 || est.TotalVariableCost.Amount <= 0m)
        continue;
      ranked.Add((site, est.TotalVariableCost.Amount, est.FuelCost.Amount, hours, est.FuelUnits));
    }

    var standing = ids.Reputation.Get(ids.Carrier);
    var live = CaptainJobBoard.ListLiveFreight(
      sim, ids, TransitProfile.StandardCommercial, originSystemId, take: 24);
    var alreadyFair = live.Any(s => s.AtOrigin && s.Margin >= CampaignWorld.BerthMarginFair);
    if (!alreadyFair && ranked.Count > 0)
    {
    ranked.Sort((a, b) =>
    {
      var byHours = a.Hours.CompareTo(b.Hours);
      return byHours != 0
        ? byHours
        : string.Compare(a.Site.Hub.SystemId, b.Site.Hub.SystemId, StringComparison.Ordinal);
    });

    var familiar = originSystemId == "sol" ? "proxima-centauri"
      : originSystemId == "proxima-centauri" ? "alpha-centauri" : null;
    var near = ranked.FirstOrDefault(r => r.Site.Hub.SystemId == familiar);
    if (near.Site is null)
      near = ranked[0];
    var far = originSystemId == "sol" ? ranked.FirstOrDefault(r => r.Site.Hub.SystemId == "wolf-359") : default;
    if (far.Site is null)
      far = ranked
      .Where(r => r.Hours > near.Hours && r.Hours <= 16L * 24)
      .OrderByDescending(r => r.Haul)
      .FirstOrDefault();

    var hour = sim.State.Clock;
    var premium = ids.Registry.TryGet(ids.Carrier) is { } hull
      ? ids.Registry.QuoteDailyPremium(hull)
      : 0m;
    // Above Sol's overflow bid so a dock bid does not clear the pile before the player lifts it.
    var sellPx = CampaignWorld.OreDelivered + 11m;
    var liftUnit = Math.Round(sellPx * 1.12m, 2, MidpointRounding.AwayFromZero);
    var nearBunker = HaulQuote.Bunker(near.Fuel);
    var nearMargin = Math.Max(
      NearMargin,
      HaulQuote.MarginForNet(
        liftUnit, LotSize, near.Haul, near.FuelList, nearBunker, premium, near.Hours, HaulQuote.SafeNet));
    var farMargin = FarMargin;
    if (far.Site is not null)
    {
      var nearPay = Pay(liftUnit, near.Haul, nearMargin);
      // One bid-price tick is enough to keep the longer job's gross higher.
      var payoutFloor = Math.Max(FarMargin, nearPay + LotSize * 0.01m - liftUnit * LotSize - far.Haul);
      farMargin = Math.Max(payoutFloor, nearMargin - 19m);
      var farPay = Pay(liftUnit, far.Haul, farMargin);
      var guard = 0;
      while (guard++ < 12
             && farPay > nearPay
             && farMargin > payoutFloor
             && QuoteNet(farPay, liftUnit, far, premium) >= QuoteNet(nearPay, liftUnit, near, premium))
      {
        farMargin = Math.Max(payoutFloor, farMargin - 5m);
        farPay = Pay(liftUnit, far.Haul, farMargin);
      }
    }

    AddIfMissing(world, ids, ids.Ore, SellId, origin.Hub.LocationId, HubOrderSide.Sell, sellPx, hour);
    AddIfMissing(world, ids, ids.Ore, NearBuyId, near.Site.Hub.LocationId, HubOrderSide.Buy, Bid(sellPx, near.Haul, nearMargin), hour);
    if (far.Site is not null && standing < HaulQuote.CapitalGate)
      AddIfMissing(world, ids, ids.Ore, FarBuyId, far.Site.Hub.LocationId, HubOrderSide.Buy, Bid(sellPx, far.Haul, farMargin), hour);
    }

    if (standing >= HaulQuote.CapitalGate)
      PostCapital(world, ids, origin, ranked, sim.State.Clock);
  }

  private static decimal Pay(decimal liftUnit, decimal haul, decimal margin) =>
    liftUnit * LotSize + margin + haul;

  private static decimal QuoteNet(
    decimal pay,
    decimal liftUnit,
    (CampaignWorld.Site Site, decimal Haul, decimal FuelList, long Hours, decimal Fuel) hop,
    decimal premium) =>
    HaulQuote.Net(pay, liftUnit * LotSize, hop.Haul, hop.FuelList, HaulQuote.Bunker(hop.Fuel), premium, hop.Hours);

  private static void PostCapital(
    EconomyWorld world,
    CampaignWorld.Ids ids,
    CampaignWorld.Site origin,
    List<(CampaignWorld.Site Site, decimal Haul, decimal FuelList, long Hours, decimal Fuel)> ranked,
    SimulationHour hour)
  {
    if (world.HubOrders.Any(order =>
          order is not null
          && !order.IsFilled
          && order.Side == HubOrderSide.Sell
          && order.ProductId.Equals(ids.Parts)
          && order.LocationId.Equals(origin.Hub.LocationId)))
      return;

    var dest = ranked
      .Where(r => r.Hours >= 24)
      .OrderByDescending(r => r.Hours)
      .FirstOrDefault();
    if (dest.Site is null)
      dest = ranked.FirstOrDefault();
    if (dest.Site is null)
      return;

    var sellPx = CampaignWorld.PartsDelivered + 11m;
    var premium = ids.Registry.TryGet(ids.Carrier) is { } hull
      ? ids.Registry.QuoteDailyPremium(hull)
      : 0m;
    var liftUnit = Math.Round(sellPx * 1.12m, 2, MidpointRounding.AwayFromZero);
    var margin = HaulQuote.MarginForNet(
      liftUnit, LotSize, dest.Haul, dest.FuelList, HaulQuote.Bunker(dest.Fuel), premium, dest.Hours, HaulQuote.SafeNet + 40m);
    AddIfMissing(
      world, ids, ids.Parts, DockOrderId(origin.Hub.SystemId, 4),
      origin.Hub.LocationId, HubOrderSide.Sell, sellPx, hour);
    AddIfMissing(
      world, ids, ids.Parts, DockOrderId(origin.Hub.SystemId, 5),
      dest.Site.Hub.LocationId, HubOrderSide.Buy, Bid(sellPx, dest.Haul, margin), hour);
  }

  private static Guid DockOrderId(string origin, int salt)
  {
    var hash = 2166136261u;
    foreach (var ch in origin)
      hash = unchecked(hash * 16777619u ^ ch);
    hash ^= (uint)salt * 0x9E3779B9u;
    Span<byte> bytes = stackalloc byte[16];
    BitConverter.TryWriteBytes(bytes, hash);
    BitConverter.TryWriteBytes(bytes[4..], hash ^ 0xA5A5A5A5);
    BitConverter.TryWriteBytes(bytes[8..], hash ^ 0x5A5A5A5A);
    BitConverter.TryWriteBytes(bytes[12..], hash ^ 0x3C3C3C3C);
    bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40);
    bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
    return new Guid(bytes);
  }

  private static void AddIfMissing(
    EconomyWorld world,
    CampaignWorld.Ids ids,
    ProductId product,
    Guid id,
    InventoryLocationId location,
    HubOrderSide side,
    decimal price,
    SimulationHour hour)
  {
    if (world.HubOrders.Any(order => order is not null && order.Id == id && !order.IsFilled))
      return;

    world.HubOrders.Add(new HubOrder(
      id, ids.Station, location, product, side, Quantity.From(LotSize), Money.From(price), hour));
  }

  private static bool HasOreAsk(EconomyWorld world, CampaignWorld.Ids ids, InventoryLocationId location) =>
    world.HubOrders.Any(order =>
      order is not null
      && !order.IsFilled
      && order.Side == HubOrderSide.Sell
      && order.ProductId.Equals(ids.Ore)
      && order.LocationId.Equals(location));

  private static decimal Bid(decimal sellPx, decimal haul, decimal targetMargin)
  {
    var lift = Math.Round(sellPx * 1.12m, 2, MidpointRounding.AwayFromZero);
    var buy = lift + (targetMargin + haul) / LotSize;
    return Math.Round(buy, 2, MidpointRounding.AwayFromZero);
  }
}
