using Novolis.Economy;
using Novolis.Economy.Logistics;
using Novolis.Economy.Markets;
using Novolis.Economy.Production;
using Novolis.Economy.Simulation;
using Novolis.Simulation.Mesh;
using SinsOfACapitalismTycoon.Universe.Mesh.Sins;

namespace SinsOfACapitalismTycoon.Universe;

/// <summary>Spot commodity intel + charter offers for the captain bridge.</summary>
internal static class CaptainJobBoard
{
  public sealed record SpotCandidate(
    string Label,
    string OriginSystemId,
    string DestSystemId,
    string OriginName,
    string DestName,
    string SkuLabel,
    decimal Quantity,
    decimal LiftLimit,
    decimal DestBid,
    decimal Margin,
    TransitProfile Profile,
    string Summary,
    bool AtOrigin,
    string DistanceHint,
    string LogicalKey = "",
    long Hours = 0,
    decimal QuotedBunker = 0,
    decimal QuotedNet = 0,
    bool BidMoved = false)
  {
    public decimal QuotedLien { get; init; }
    public CalypsoRouteTiming? Timing { get; init; }

    public string QuoteLine
    {
      get
      {
        if (Hours <= 0)
          return "";
        var result = new HaulQuote.CashResult(0m, QuotedNet);
        var moved = BidMoved ? " · bid moved" : "";
        var wear = Profile == TransitProfile.PriorityCommercial
                   || SkuLabel.Equals("Capital", StringComparison.OrdinalIgnoreCase)
          ? " · Drive drops on this run. Overhaul is a choice after 72%."
          : "";
        var receive = HaulQuote.Credits(HaulQuote.Payday(ContractPay));
        var lien = QuotedLien > 0m ? $" · Lien {HaulQuote.Credits(QuotedLien)}" : "";
        var schedule = Timing?.Summary ?? $"{HaulQuote.Days(Hours)} days";
        return $"{schedule} · You receive {receive} · Fuel {HaulQuote.Credits(QuotedBunker)}{lien} · {result.ChangeText}{wear}{moved}";
      }
    }

    /// <summary>Gross firm pay / dest sell (DestBid × qty).</summary>
    public decimal ContractPay =>
      Math.Round(DestBid * Quantity, 2, MidpointRounding.AwayFromZero);

    /// <summary>Cash to lift cargo at origin (LiftLimit × qty).</summary>
    public decimal LiftCost =>
      Math.Round(LiftLimit * Quantity, 2, MidpointRounding.AwayFromZero);
  }

  public sealed record CharterCandidate(
    string Id,
    string Kind,
    string Label,
    string Detail,
    string? OriginSystemId,
    bool CanAcceptHere,
    bool CanRefuse,
    string? DestSystemId = null,
    string? SkuLabel = null,
    decimal Quantity = 0m,
    decimal LiftLimit = 0m,
    decimal DestBid = 0m,
    TransitProfile Profile = TransitProfile.StandardCommercial,
    decimal Margin = 0m)
  {
    /// <summary>Firm escrow / delivery pay (DestBid × qty). Zero for standby.</summary>
    public decimal ContractPay =>
      Math.Round(DestBid * Quantity, 2, MidpointRounding.AwayFromZero);

    public decimal LiftCost =>
      Math.Round(LiftLimit * Quantity, 2, MidpointRounding.AwayFromZero);
  }

  /// <summary>Local dock HubOrder tape — buy asks / sell bids for Calypso inventory.</summary>
  public sealed record MarketLot(
    Guid OrderId,
    string SideLabel,
    bool IsAsk,
    string SkuLabel,
    ProductId ProductId,
    FirmId Counterparty,
    decimal Quantity,
    decimal UnitPrice,
    string Summary);

  public static bool IsFreightSku(string skuLabel) =>
    skuLabel.Equals("Raw", StringComparison.OrdinalIgnoreCase)
    || skuLabel.Equals("Capital", StringComparison.OrdinalIgnoreCase)
    || skuLabel.Equals("Ore", StringComparison.OrdinalIgnoreCase)
    || skuLabel.Equals("Parts", StringComparison.OrdinalIgnoreCase);

  public static bool IsGoodsSku(string skuLabel) =>
    skuLabel.Equals("Final", StringComparison.OrdinalIgnoreCase)
    || skuLabel.Equals("Goods", StringComparison.OrdinalIgnoreCase);

  /// <summary>
  /// Mesh (or dock-filtered) <b>freight</b> spot spreads (Raw / Capital).
  /// Dock = live <see cref="BuildSpot"/>; mesh = mesh <c>Commerce.Spot</c> digests only (FTL lag).
  /// Accept still requires <see cref="SpotCandidate.AtOrigin"/>.
  /// </summary>
  public static IReadOnlyList<SpotCandidate> ListSpot(
    EconomySimulation sim,
    CampaignWorld.Ids ids,
    TransitProfile profile,
    string currentSystemId,
    bool dockOnly = false,
    int take = 16,
    MeshState? mesh = null)
  {
    IReadOnlyList<SpotCandidate> raw;
    if (dockOnly)
    {
      HashSet<string>? allowOrigins = null;
      if (!string.IsNullOrEmpty(currentSystemId))
      {
        allowOrigins = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { currentSystemId };
      }

      raw = BuildSpot(sim, ids, profile, currentSystemId, allowOrigins, take: take * 2, lane: SpotLane.Freight);
    }
    else
    {
      var state = mesh ?? ids.Mesh;
      raw = ListSpotFromMeshDigests(state, currentSystemId, take: take * 2);
    }

    return raw
      .Where(s => IsFreightSku(s.SkuLabel))
      .OrderByDescending(j => j.AtOrigin)
      .ThenByDescending(j => j.Margin)
      .Take(take)
      .ToList();
  }

  /// <summary>Live freight spreads (ignores mesh lag) — dock acts / autopilot navigation.</summary>
  public static IReadOnlyList<SpotCandidate> ListLiveFreight(
    EconomySimulation sim,
    CampaignWorld.Ids ids,
    TransitProfile profile,
    string currentSystemId,
    int take = 24) =>
    BuildSpot(sim, ids, profile, currentSystemId, allowOrigins: null, take, SpotLane.Freight);

  /// <summary>Live market snapshot used to author mesh digests (not the delayed mesh board).</summary>
  public static IReadOnlyList<SpotCandidate> BuildSpotSnapshot(
    EconomySimulation sim,
    CampaignWorld.Ids ids,
    TransitProfile profile,
    int take = 64) =>
    BuildSpot(sim, ids, profile, currentSystemId: "sol", allowOrigins: null, take, SpotLane.All);

  /// <summary>Charters: ugly standby + Goods/Final contract hauls at current dock.</summary>
  public static IReadOnlyList<CharterCandidate> ListCharters(
    EconomySimulation sim,
    CampaignWorld.Ids ids,
    PlayerControlState player,
    string currentSystemId)
  {
    var list = new List<CharterCandidate>();
    if (player.Opportunities?.ActiveStandbyTramp?.Equals(ids.Carrier) == true)
    {
      list.Add(new CharterCandidate(
        "standby",
        "standby",
        "Ugly standby window",
        "Completion money — refuse ≠ premium hit",
        OriginSystemId: null,
        CanAcceptHere: true,
        CanRefuse: true));
    }

    var goods = BuildSpot(
      sim, ids, player.DefaultProfile, currentSystemId,
      allowOrigins: new HashSet<string>(StringComparer.OrdinalIgnoreCase) { currentSystemId },
      take: 8,
      lane: SpotLane.Goods);

    foreach (var spot in goods.Where(s => s.AtOrigin && s.Margin > 0m).Take(4))
    {
      var pay = spot.ContractPay;
      var lift = spot.LiftCost;
      list.Add(new CharterCandidate(
        $"goods:{spot.OriginSystemId}:{spot.DestSystemId}:{spot.SkuLabel}",
        "goods-charter",
        $"{spot.OriginName} → {spot.DestName} · {spot.SkuLabel} ×{spot.Quantity:0}",
        $"Firm escrow · pays {pay:0} on delivery · lift {lift:0} · net Δ{spot.Margin:0.#} · [{spot.Profile}]",
        spot.OriginSystemId,
        CanAcceptHere: spot.AtOrigin,
        CanRefuse: false,
        DestSystemId: spot.DestSystemId,
        SkuLabel: spot.SkuLabel,
        Quantity: spot.Quantity,
        LiftLimit: spot.LiftLimit,
        DestBid: spot.DestBid,
        Profile: spot.Profile,
        Margin: spot.Margin));
    }

    return list;
  }

  /// <summary>Dock HubOrder tape (asks to buy into, bids to sell into) at the current system.</summary>
  public static IReadOnlyList<MarketLot> ListMarket(
    EconomySimulation sim,
    CampaignWorld.Ids ids,
    string currentSystemId,
    int take = 24)
  {
    if (!ids.Sites.TryGetValue(currentSystemId, out var site))
    {
      return [];
    }

    var loc = site.Hub.LocationId;
    var list = new List<MarketLot>();
    foreach (var o in SnapshotHubOrders(sim.State.World))
    {
      if (o.IsFilled || o.FirmId.Equals(ids.Carrier) || !o.LocationId.Equals(loc))
      {
        continue;
      }

      if (!(o.ProductId.Equals(ids.Ore) || o.ProductId.Equals(ids.Parts) || o.ProductId.Equals(ids.Goods)))
      {
        continue;
      }

      var sku = CampaignWorld.SkuLabel(o.ProductId, ids);
      var isAsk = o.Side == HubOrderSide.Sell;
      list.Add(new MarketLot(
        o.Id,
        isAsk ? "ASK" : "BID",
        isAsk,
        sku,
        o.ProductId,
        o.FirmId,
        o.Remaining.Value,
        o.LimitPrice.Amount,
        $"{(isAsk ? "ASK" : "BID")} {sku} ×{o.Remaining.Value:0} @ {o.LimitPrice.Amount:0.##}"));
    }

    return list
      .OrderBy(l => l.IsAsk ? 0 : 1)
      .ThenBy(l => l.SkuLabel, StringComparer.OrdinalIgnoreCase)
      .ThenBy(l => l.IsAsk ? l.UnitPrice : -l.UnitPrice)
      .Take(take)
      .ToList();
  }

  /// <summary>Calypso inventory quantity at a hub (freight SKUs, not fuel).</summary>
  public static decimal DockStock(
    EconomySimulation sim,
    CampaignWorld.Ids ids,
    string systemId)
  {
    if (!ids.Sites.TryGetValue(systemId, out var site))
    {
      return 0m;
    }

    var inv = sim.State.World.Inventory;
    var loc = site.Hub.LocationId;
    var sum = 0m;
    foreach (var p in new[] { ids.Ore, ids.Parts, ids.Goods })
    {
      sum += inv.GetQuantity(new InventoryKey(ids.Carrier, loc, p)).Value;
    }

    return sum;
  }

  private enum SpotLane
  {
    Freight,
    Goods,
    All,
  }

  public static IReadOnlyList<SpotCandidate> ListSpotFromMeshDigests(
    MeshState mesh,
    string currentSystemId,
    int take = 16,
    MeshNodeId? evaluationNode = null)
  {
    var node = evaluationNode
               ?? (mesh.TryGetMailbox(MeshIdentityIds.Person(CampaignWorld.PlayerFlavorId), out var box)
                 ? box.LocationNodeId
                 : MeshNodeId.From(currentSystemId));

    var jobs = new List<SpotCandidate>();
    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var packet in MeshCaptainInbox.SpotDigestsInInbox(mesh))
    {
      foreach (var spot in SpotDigestCodec.ParseBody(packet.Body, currentSystemId))
      {
        var key = SpotJobKeys.ForOffer(spot);
        if (mesh.IsRetractedAt(key, node))
        {
          continue;
        }

        if (!seen.Add(key))
        {
          continue;
        }

        jobs.Add(spot with { LogicalKey = key });
      }
    }

    return jobs
      .OrderByDescending(j => j.AtOrigin)
      .ThenByDescending(j => j.Margin)
      .Take(take)
      .ToList();
  }

  private static IReadOnlyList<SpotCandidate> BuildSpot(
    EconomySimulation sim,
    CampaignWorld.Ids ids,
    TransitProfile profile,
    string currentSystemId,
    HashSet<string>? allowOrigins,
    int take,
    SpotLane lane = SpotLane.All)
  {
    var ctx = CreateSpotBuildContext(sim, ids, currentSystemId, lane);
    var jobs = new List<SpotCandidate>();
    foreach (var (product, rawSells) in ctx.Sells)
    {
      if (!ctx.Buys.TryGetValue(product, out var rawBuys))
        continue;

      AppendSpotJobsForProduct(
        jobs, product, rawSells, rawBuys, ids, profile, currentSystemId,
        allowOrigins, ctx.SiteByLoc, ctx.CurrentHubId, ctx.World, ctx.Wage, ctx.FuelCost, ctx.CashGate,
        ctx.DailyPremium, ctx.Seed);
    }

    var principal = ids.Registry.TryGet(ids.Carrier)?.LienPrincipal ?? 0m;
    var quoteDay = sim.State.Clock.Date.DayIndex;
    return jobs
      .OrderByDescending(j => j.AtOrigin)
      .ThenByDescending(j => j.Margin)
      .Take(take)
      .Select(job =>
      {
        var lien = job.AtOrigin && job.Hours > 0
          ? HaulQuote.ForecastLien(principal, quoteDay, job.Hours)
          : 0m;
        return job with { QuotedNet = job.QuotedNet - lien, QuotedLien = lien };
      })
      .ToList();
  }

  private readonly record struct SpotBuildContext(
    EconomyWorld World,
    Money Wage,
    Money FuelCost,
    Dictionary<InventoryLocationId, CampaignWorld.Site> SiteByLoc,
    Dictionary<ProductId, List<HubOrder>> Sells,
    Dictionary<ProductId, List<HubOrder>> Buys,
    TransportHubId? CurrentHubId,
    bool CashGate,
    decimal DailyPremium,
    int Seed);

  private static SpotBuildContext CreateSpotBuildContext(
    EconomySimulation sim,
    CampaignWorld.Ids ids,
    string currentSystemId,
    SpotLane lane)
  {
    var world = sim.State.World;
    var freight = lane switch
    {
      SpotLane.Freight => new[] { ids.Ore, ids.Parts },
      SpotLane.Goods => new[] { ids.Goods },
      _ => new[] { ids.Ore, ids.Parts, ids.Goods },
    };
    var (sells, buys) = IndexFreightHubOrders(world, ids, freight);
    TransportHubId? currentHubId = null;
    if (ids.Sites.TryGetValue(currentSystemId, out var here))
      currentHubId = here.Hub.HubId;

    var cash = world.Ledgers.TryGetValue(ids.Carrier, out var carrierLed)
      ? carrierLed.Cash.Amount
      : 0m;
    var calypso = ids.Registry.TryGet(ids.Carrier);
    var premium = calypso is null ? 0m : ids.Registry.QuotePremiumDue(calypso);
    var cashGate = premium > 0m && cash < premium * 2m + (calypso?.PremiumPayable ?? 0m);
    return new SpotBuildContext(
      world,
      world.Policy.WageRatePerHour,
      world.TransportFuelUnitCost,
      ids.Sites.Values.ToDictionary(s => s.Hub.LocationId),
      sells,
      buys,
      currentHubId,
      cashGate,
      premium,
      unchecked((int)sim.State.Seed));
  }

  private static (
    Dictionary<ProductId, List<HubOrder>> Sells,
    Dictionary<ProductId, List<HubOrder>> Buys)
    IndexFreightHubOrders(EconomyWorld world, CampaignWorld.Ids ids, ProductId[] freight)
  {
    var sells = new Dictionary<ProductId, List<HubOrder>>();
    var buys = new Dictionary<ProductId, List<HubOrder>>();
    foreach (var o in SnapshotHubOrders(world))
    {
      if (o.IsFilled || o.FirmId.Equals(ids.Carrier) || !freight.Any(p => p.Equals(o.ProductId)))
        continue;

      var map = o.Side == HubOrderSide.Sell ? sells : buys;
      if (!map.TryGetValue(o.ProductId, out var list))
      {
        list = [];
        map[o.ProductId] = list;
      }

      list.Add(o);
    }

    return (sells, buys);
  }

  private static void AppendSpotJobsForProduct(
    List<SpotCandidate> jobs,
    ProductId product,
    List<HubOrder> rawSells,
    List<HubOrder> rawBuys,
    CampaignWorld.Ids ids,
    TransitProfile profile,
    string currentSystemId,
    HashSet<string>? allowOrigins,
    Dictionary<InventoryLocationId, CampaignWorld.Site> siteByLoc,
    TransportHubId? currentHubId,
    EconomyWorld world,
    Money wage,
    Money fuelCost,
    bool cashGate,
    decimal dailyPremium,
    int seed)
  {
    foreach (var sell in rawSells.OrderBy(s => s.LimitPrice.Amount).Take(24))
    {
      if (!siteByLoc.TryGetValue(sell.LocationId, out var origin))
        continue;

      if (allowOrigins is not null && !allowOrigins.Contains(origin.Hub.SystemId))
        continue;

      foreach (var buy in rawBuys.OrderByDescending(b => b.LimitPrice.Amount).Take(16))
      {
        if (buy.LocationId.Equals(sell.LocationId)
            || buy.LimitPrice.Amount < sell.LimitPrice.Amount
            || !siteByLoc.TryGetValue(buy.LocationId, out var dest))
        {
          continue;
        }

        if (!TryCreateSpotCandidate(
              product, sell, buy, origin, dest, ids, profile, currentSystemId,
              currentHubId, world, wage, fuelCost, cashGate, dailyPremium, seed, out var candidate))
        {
          continue;
        }

        jobs.Add(candidate);
      }
    }
  }

  private static bool TryCreateSpotCandidate(
    ProductId product,
    HubOrder sell,
    HubOrder buy,
    CampaignWorld.Site origin,
    CampaignWorld.Site dest,
    CampaignWorld.Ids ids,
    TransitProfile profile,
    string currentSystemId,
    TransportHubId? currentHubId,
    EconomyWorld world,
    Money wage,
    Money fuelCost,
    bool cashGate,
    decimal dailyPremium,
    int seed,
    out SpotCandidate candidate)
  {
    candidate = null!;
    var bidAdjust = 0m;
    if (ids.BidShift is { } shift
        && origin.Hub.SystemId.Equals(shift.OriginSystemId, StringComparison.OrdinalIgnoreCase))
      bidAdjust = HaulQuote.BidDelta(shift.Seed == 0 ? seed : shift.Seed, dest.Hub.SystemId);

    if (!TryComputeSpotHaul(
          product, sell, buy, origin, dest, ids, profile, world, wage, fuelCost, bidAdjust,
          out var haulProfile, out var qty, out var lift, out var margin, out var haulCost,
          out var timing, out var fuelUnits, out var fuelList, out var corridorToll))
      return false;
    var hours = timing!.ScheduledHours;
    var sku = CampaignWorld.SkuLabel(product, ids);
    var atOrigin = currentHubId is { } ch && origin.Hub.HubId.Equals(ch);
    var unitBid = buy.LimitPrice.Amount + bidAdjust;
    var (distHint, summary) = FormatSpotPresentation(
      ids, currentSystemId, origin.Hub.SystemId, qty, lift, unitBid, margin,
      haulCost, haulProfile, atOrigin, cashGate);
    if (bidAdjust != 0m)
      summary += " · ore bid moved after the levy call";
    var haveFuel = world.Inventory.GetQuantity(
      new InventoryKey(ids.Carrier, origin.Hub.LocationId, ids.Fuel)).Value;
    var portFee = PortTier.DockStandingFee(PortTier.ForRole(origin.Hub.Role));
    var rated = ids.Registry.TryGet(ids.Carrier)?.RatedLife ?? 0m;
    var wear = TransitProfiles.Factors(haulProfile).WearPerUnderwayHour;
    var trip = HaulQuote.Forecast(
      qty * unitBid,
      qty * lift,
      fuelUnits,
      haveFuel,
      ids.Hull.FuelTankCapacity.Value,
      corridorToll,
      wage.Amount,
      ids.Hull.CrewLaborPerUnderwayHour,
      dailyPremium,
      portFee,
      wear,
      rated,
      hours);
    var bunker = trip.Fuel;
    var net = trip.CashChange;

    candidate = new SpotCandidate(
      $"{sku} {origin.Hub.Name}→{dest.Hub.Name}",
      origin.Hub.SystemId,
      dest.Hub.SystemId,
      origin.Hub.Name,
      dest.Hub.Name,
      sku,
      qty,
      lift,
      unitBid,
      margin,
      haulProfile,
      summary,
      atOrigin,
      distHint,
      SpotJobKeys.ForOffer(
        origin.Hub.SystemId, dest.Hub.SystemId, sku, qty, lift, unitBid),
      hours,
      bunker,
      net,
      bidAdjust != 0m) { Timing = timing };
    return true;
  }

  private static bool TryComputeSpotHaul(
    ProductId product,
    HubOrder sell,
    HubOrder buy,
    CampaignWorld.Site origin,
    CampaignWorld.Site dest,
    CampaignWorld.Ids ids,
    TransitProfile profile,
    EconomyWorld world,
    Money wage,
    Money fuelCost,
    decimal bidAdjust,
    out TransitProfile haulProfile,
    out decimal qty,
    out decimal lift,
    out decimal margin,
    out decimal haulCost,
    out CalypsoRouteTiming? timing,
    out decimal fuelUnits,
    out decimal fuelList,
    out decimal corridorToll)
  {
    haulProfile = profile;
    qty = 0m;
    lift = 0m;
    margin = 0m;
    haulCost = 0m;
    timing = null;
    fuelUnits = 0m;
    fuelList = 0m;
    corridorToll = 0m;

    qty = Math.Min(Math.Min(sell.Remaining.Value, buy.Remaining.Value), CampaignWorld.HullCargoCapacity);
    if (qty < 2m)
      return false;

    haulProfile = ResolveSpotHaulProfile(product, profile, ids);
    if (!ItineraryPlanner.TryPlan(
          origin.Hub.HubId, dest.Hub.HubId,
          ids.Hull.CargoCapacity, ids.Hull, world.Corridors, out var itinerary, haulProfile))
    {
      if (haulProfile == TransitProfile.SlowEconomic
          || !ItineraryPlanner.TryPlan(
            origin.Hub.HubId, dest.Hub.HubId,
            ids.Hull.CargoCapacity, ids.Hull, world.Corridors, out itinerary, TransitProfile.SlowEconomic))
        return false;
      haulProfile = TransitProfile.SlowEconomic;
    }

    if (JumpBandGate.ShouldRefuse(
          world, ids, ids.Reputation, ids.Escrow, ids.Carrier, product,
          origin.Hub.HubId, dest.Hub.HubId, haulProfile))
      return false;

    var est = HaulCostEstimator.Estimate(
      itinerary, world.Corridors, ids.Hull, wage, fuelCost, haulProfile);
    var unitBid = buy.LimitPrice.Amount + bidAdjust;
    lift = Math.Min(unitBid, sell.LimitPrice.Amount * 1.12m);
    haulCost = est.TotalVariableCost.Amount;
    timing = CalypsoRouteTiming.Describe(itinerary, world, ids.Bridge, haulProfile);
    fuelUnits = est.FuelUnits;
    fuelList = est.FuelCost.Amount;
    corridorToll = est.Tolls.Amount;
    margin = qty * unitBid - qty * lift - haulCost;
    return true;
  }

  private static TransitProfile ResolveSpotHaulProfile(
    ProductId product,
    TransitProfile profile,
    CampaignWorld.Ids ids)
  {
    if (product.Equals(ids.Ore))
      return TransitProfile.SlowEconomic;
    if (profile == TransitProfile.StandardCommercial)
      return TransitChooser.ForTramp(product, ids);
    return profile;
  }

  private static (string DistHint, string Summary) FormatSpotPresentation(
    CampaignWorld.Ids ids,
    string currentSystemId,
    string originSystemId,
    decimal qty,
    decimal lift,
    decimal destBid,
    decimal margin,
    decimal haulCost,
    TransitProfile haulProfile,
    bool atOrigin,
    bool cashGate)
  {
    var distHint = atOrigin
      ? "AT DOCK"
      : $"{EstimateLyHint(ids, currentSystemId, originSystemId)} · steam risk";
    if (cashGate)
      distHint += " · cash gate";

    var summary =
      $"pay {qty * destBid:0} · lift {qty * lift:0} · Δ{margin:0.#} haul {haulCost:0} [{haulProfile}]";
    if (cashGate)
      summary += " · cash gate";
    if (!atOrigin)
      summary += " · steam risk";
    return (distHint, summary);
  }

  private static string EstimateLyHint(CampaignWorld.Ids ids, string fromSystem, string toSystem)
  {
    if (string.Equals(fromSystem, toSystem, StringComparison.OrdinalIgnoreCase))
    {
      return "here";
    }

    if (!ids.Bridge.Graph.Adjacency.TryGetValue(fromSystem, out var edges))
    {
      return "remote";
    }

    foreach (var e in edges)
    {
      if (e.To.Value.Equals(toSystem, StringComparison.OrdinalIgnoreCase))
      {
        return e.DistanceLy is > 0 ? $"~{e.DistanceLy:0.#} ly" : "1 hop";
      }
    }

    return "multi-hop";
  }

  /// <summary>
  /// Concurrent List mutation (sim MatchHubOrders vs UI bridge) can yield null slots in ToArray.
  /// Never iterate HubOrders without this on a UI/cross-thread path.
  /// </summary>
  internal static HubOrder[] SnapshotHubOrders(EconomyWorld world)
  {
    HubOrder[] snap;
    try
    {
      snap = world.HubOrders.ToArray();
    }
    catch (ArgumentException)
    {
      snap = world.HubOrders.Where(static o => o is not null).ToArray()!;
    }
    catch (IndexOutOfRangeException)
    {
      snap = world.HubOrders.Where(static o => o is not null).ToArray()!;
    }

    if (snap.Length == 0)
    {
      return snap;
    }

    var nulls = 0;
    for (var i = 0; i < snap.Length; i++)
    {
      if (snap[i] is null)
      {
        nulls++;
      }
    }

    if (nulls == 0)
    {
      return snap;
    }

    var clean = new HubOrder[snap.Length - nulls];
    var w = 0;
    foreach (var o in snap)
    {
      if (o is not null)
      {
        clean[w++] = o;
      }
    }

    return clean;
  }

  // Back-compat shim for older call sites.
  public static IReadOnlyList<SpotCandidate> ListJobs(
    EconomySimulation sim,
    CampaignWorld.Ids ids,
    TransitProfile profile,
    string? localSystemId = null,
    bool localOnly = false,
    int take = 12) =>
    ListSpot(sim, ids, profile, localSystemId ?? "sol", dockOnly: localOnly, take: take);
}
