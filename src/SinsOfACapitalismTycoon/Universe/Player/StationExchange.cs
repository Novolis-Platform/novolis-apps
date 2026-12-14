using Novolis.Economy;
using Novolis.Economy.Accounting;
using Novolis.Economy.Logistics;
using Novolis.Economy.Markets;
using Novolis.Economy.Production;
using Novolis.Economy.Simulation;

namespace SinsOfACapitalismTycoon.Universe;

/// <summary>Station quotes and owner-master spot trades over the campaign's inventory and cash books.</summary>
internal sealed class StationExchange
{
  public const string Buy = "buyCargo";
  public const string Sell = "sellCargo";
  public const string Hedge = "hedgeWithContract";
  public const int LotSize = 24;
  public const decimal CashReserve = 300m;
  public const TransitProfile Profile = TransitProfile.StandardCommercial;

  private readonly Dictionary<string, ObservedMarketBook> _tapes = new(StringComparer.OrdinalIgnoreCase);
  private readonly Dictionary<string, InventoryLocationId> _shelves = new(StringComparer.OrdinalIgnoreCase);
  private bool _seeded;
  public CargoLot? Cargo { get; private set; }
  public TradeResult? Receipt { get; private set; }
  public bool DockActionComplete { get; set; }
  public Action? PublishDockResult { get; set; }
  public long? LoadingHour { get; set; }
  private ShipmentId? _activeShipment;
  private decimal? _arrivalBank;
  private bool _arrivalPending;

  public sealed record Commodity(string Id, string Name, ProductId Product, decimal Base);
  public sealed record Quote(Commodity Commodity, Money Ask, Money Bid, int Stock, string Reason, int Confidence);

  public readonly record struct Costs(decimal Fuel, decimal Passage, decimal Daily, decimal Levy, decimal Lien,
    decimal Maintenance, decimal Other = 0m)
  {
    public decimal Cash => Fuel + Passage + Daily + Levy + Lien + Other;
    public decimal Budget => Cash + Maintenance;
  }

  public sealed record TradeResult(
    decimal CashBefore, decimal CargoCost, decimal Gross, Costs Costs, decimal? PostedBank = null,
    decimal? DockArrivalBank = null)
  {
    public decimal ArrivalCash => PostedBank is { } cash ? cash - Gross : CashBefore - CargoCost - Costs.Cash;
    public decimal AtArrivalCash => DockArrivalBank ?? ArrivalCash;
    public decimal CashAfter => PostedBank ?? ArrivalCash + Gross;
    public decimal Change => CashAfter - CashBefore;
    public decimal Net => Change - Costs.Maintenance;
    public decimal Margin => CargoCost + Costs.Budget > 0m ? 100m * Net / (CargoCost + Costs.Budget) : 0m;
    public string Outcome => Net < 0m ? "Loss" : Margin < 3m ? "Thin return" : "Profit";
    public string CashText => $"Cash {CashBefore:0.00} → {CashAfter:0.00} · Cash change {Signed(Change)}";
    public string ArrivalText => $"Cash on arrival {AtArrivalCash:0.00}";
    public string NetText => $"{Outcome} · Net {Signed(Net)} ({Signed(Margin)}%)";
    public string MathText =>
      $"Gross sale {Gross:0.00} · Cargo {CargoCost:0.00}\n"
      + $"Fuel {Costs.Fuel:0.00} · Tolls & crew {Costs.Passage:0.00}\n"
      + $"Daily & port {Costs.Daily:0.00} · Levy {Costs.Levy:0.00} · Lien {Costs.Lien:0.00}\n"
      + $"Maintenance reserve {Costs.Maintenance:0.00}"
      + (Cents(Costs.Other) == 0m ? "" : $" · Other bank movement {Signed(-Costs.Other)}")
      + $"\n{CashText}";
  }

  public sealed record Route(
    Quote Local, Quote Destination, string DestSystemId, string DestName, int Units, long Hours,
    Money HedgeBid, TradeResult Trade, string Risk, string RiskNote, CalypsoRouteTiming Timing)
  {
    public bool CanBuy => Units > 0 && Trade.ArrivalCash - Trade.Costs.Maintenance >= CashReserve;
  }

  public sealed record CargoLot(Commodity Commodity, int Units, Money Paid, decimal StartingCash, int EntryMark,
    string SourceId, string SuggestedDestination, string? HedgeDestination = null, Money HedgeBid = default);

  public sealed record Board(IReadOnlyList<Quote> Local, IReadOnlyList<Route> Routes, CargoLot? Cargo,
    TradeResult? Sale, TradeResult? Receipt, bool InFlight, bool AtTradeDestination, decimal? ArrivalBank,
    string? PassageStatus = null);

  public static string Signed(decimal value) =>
    value < 0m ? $"−{Math.Abs(value):0.00}" : value > 0m ? $"+{value:0.00}" : "0.00";

  private static decimal Cents(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

  private static Commodity[] Goods(CampaignWorld.Ids ids) =>
    [new("provisions", "Provisions", ids.Goods, CampaignWorld.GoodsSell),
     new("ore", "Ore", ids.Ore, CampaignWorld.OreDelivered),
     new("parts", "Machine Parts", ids.Parts, CampaignWorld.PartsDelivered)];

  private readonly record struct ProfileData(decimal Provisions, decimal Ore, decimal Parts,
    int ProvisionStock, int OreStock, int PartsStock, int Confidence, decimal Swing, string Reason);

  private static ProfileData ProfileFor(CampaignWorld.Site site) =>
    site.Hub.SystemId switch
    {
      "sol" => new(0.82m, 0.88m, 1.00m, 42, 34, 30, 95, 0.025m, "Sol surplus"),
      "proxima-centauri" => new(1.17m, 1.20m, 1.48m, 9, 20, 12, 93, 0.025m, "Industrial station imports"),
      "alpha-centauri" => new(1.21m, 1.11m, 1.73m, 16, 20, 11, 62, 0.18m, "Premium buyers, shifting demand"),
      "wolf-359" => new(0.96m, 0.70m, 2.26m, 8, 39, 8, 58, 0.14m, "Frontier demand favors parts"),
      "capella" => new(1.64m, 1.39m, 0.72m, 13, 16, 40, 73, 0.08m, "Maintenance depot"),
      _ when site.Hub.Star.Id.Value == "87665" => new(1.21m, 0.76m, 1.42m, 18, 38, 12, 86, 0.05m, "Mining outpost"),
      _ when site.Hub.Star.Id.Value == "32263" => new(1.16m, 1.35m, 1.10m, 20, 12, 26, 82, 0.07m, "Refinery demand"),
      _ when site.Hub.Star.Id.Value == "53879" => new(1.03m, 1.32m, 0.94m, 25, 13, 31, 82, 0.06m, "Local fabrication"),
      _ => new(1.05m, 1.08m, 1m, 22, 23, 20, 75, 0.08m, "Regional exchange"),
    };

  private static (decimal Factor, int Target) Specialization(ProfileData profile, Commodity goods) =>
    goods.Id switch
    {
      "ore" => (profile.Ore, profile.OreStock),
      "parts" => (profile.Parts, profile.PartsStock),
      _ => (profile.Provisions, profile.ProvisionStock),
    };

  public void Seed(EconomySimulation sim, CampaignWorld.Ids ids)
  {
    if (_seeded)
      return;
    _seeded = true;
    var world = sim.State.World;
    var station = world.Ledgers[ids.Station];
    foreach (var site in ids.Sites.Values.Where(site => ProfileFor(site).Reason != "Regional exchange"))
    {
      var hubLocation = site.Hub.LocationId;
      var key = hubLocation.Value.ToByteArray();
      key[15] ^= 0x7d;
      var exchange = InventoryLocationId.From(new Guid(key));
      _shelves.Add(site.Hub.SystemId, exchange);
      if (world.InventoryLocationRegions.TryGetValue(hubLocation, out var region))
        world.InventoryLocationRegions.Add(exchange, region);
      foreach (var goods in Goods(ids))
      {
        var (factor, target) = Specialization(ProfileFor(site), goods);
        var shelf = Shelf(ids, site, goods);
        var add = target - world.Inventory.GetQuantity(shelf).Value;
        if (add <= 0m)
          continue;
        var unit = Money.From(Cents(goods.Base * factor));
        var stocked = CoreInventoryBridge.Add(world, shelf,
          new ProductBatch(goods.Product, Quantity.From(add), new ProductQuality(100m), unit, sim.State.Clock.Date, null));
        if (stocked.Value > 0m)
          station.SeedInventory(unit * stocked.Value, sim.State.Clock.Date);
      }
    }
  }

  public Quote Price(EconomySimulation sim, CampaignWorld.Ids ids, CampaignWorld.Site site, Commodity goods, int futureDays = 0)
  {
    var profile = ProfileFor(site);
    var (factor, target) = Specialization(profile, goods);
    var stock = Math.Max(0, (int)sim.State.World.Inventory.GetQuantity(Shelf(ids, site, goods)).Value);
    var pressure = Math.Clamp((target - stock) / (decimal)target * 0.035m, -0.10m, 0.035m);
    var day = sim.State.Clock.Date.DayIndex + futureDays;
    var phase = (day + (int)(sim.State.Seed % 12) + goods.Id.Length) % 12;
    var tide = (6 - Math.Abs(phase - 6)) / 3m - 1m;
    var local = site.Hub.SystemId;
    var trend = _tapes.TryGetValue(local, out var tape) ? tape.Trend(goods.Product) : MarketTrend.Unknown;
    var tapeMove = trend == MarketTrend.Rising ? 0.012m : trend == MarketTrend.Falling ? -0.012m : 0m;
    var mid = goods.Base * factor * (1m + pressure) * (1m + tide * profile.Swing + tapeMove);
    var reason = goods.Id == "parts" && profile.Parts < 0.8m ? "Yard parts surplus"
      : goods.Id == "ore" && profile.Ore < 0.8m ? "Frontier mining surplus" : profile.Reason;
    return new(goods, Money.From(Cents(mid * 1.025m)), Money.From(Cents(mid * 0.975m)), stock, reason,
      Math.Max(20, profile.Confidence - futureDays));
  }

  public Board Project(CampaignRunner.LiveSession session, bool underway)
  {
    var sim = session.Sim;
    var ids = session.Ids;
    var world = sim.State.World;
    var bank = world.Ledgers[ids.Carrier];
    if (!ids.Sites.TryGetValue(session.CurrentSystemId, out var here))
      return new([], [], Cargo, null, Receipt, underway, false, _arrivalBank);

    var local = Goods(ids).Select(goods => Price(sim, ids, here, goods)).ToArray();
    if (underway)
      return new(local, [], Cargo, null, Receipt, true, false, null, Passage(sim, ids));

    var sale = Cargo is { } lot ? SaleAt(sim, ids, here, lot, bank) : null;
    var voyages = new List<Route>();
    if (session.Player.Manifest.Used < 1m)
    {
      // Start with surveyed near-Sol markets. The existing navigation system still
      // permits travel beyond this market board.
      foreach (var dest in ids.Sites.Values.Where(site => site != here && ProfileFor(site).Reason != "Regional exchange"))
      {
        if (Cargo?.HedgeDestination is { } locked && locked != dest.Hub.SystemId)
          continue;
        foreach (var quote in local)
        {
          if (Cargo is { } owned && owned.Commodity.Id != quote.Commodity.Id)
            continue;
          var route = Plan(sim, ids, session.Player, here, dest, quote, bank);
          if (route is not null)
            voyages.Add(route);
        }
      }
    }

    return new(local, voyages.OrderByDescending(r => r.CanBuy).ThenByDescending(r => r.Trade.Net).ToArray(),
      Cargo, sale, Receipt, false, Cargo is not null && _arrivalBank is not null, _arrivalBank);
  }

  private Route? Plan(EconomySimulation sim, CampaignWorld.Ids ids, PlayerControlState player,
    CampaignWorld.Site here, CampaignWorld.Site dest, Quote quote, FirmLedger bank)
  {
    var world = sim.State.World;
    var available = CampaignWorld.HullCargoCapacity - CaptainJobBoard.DockStock(sim, ids, here.Hub.SystemId)
                    - player.Manifest.Used;
    var units = Cargo?.Units ?? Math.Min(LotSize, Math.Min(quote.Stock, (int)Math.Max(0, available)));
    if (!ItineraryPlanner.TryPlan(here.Hub.HubId, dest.Hub.HubId, Quantity.From(Math.Max(1, units)),
          ids.Hull, world.Corridors, out var path, Profile) || path.LegCount == 0)
      return null;

    var estimate = HaulCostEstimator.Estimate(path, world.Corridors, ids.Hull, world.Policy.WageRatePerHour,
      world.TransportFuelUnitCost, Profile);
    var timing = CalypsoRouteTiming.Describe(path, world, ids.Bridge, Profile);
    var hours = timing.ScheduledHours;
    var days = (int)HaulQuote.Days(hours);
    var destination = Price(sim, ids, dest, quote.Commodity, days);
    var currentBid = Price(sim, ids, dest, quote.Commodity).Bid;
    var hedge = Money.From(Cents(currentBid.Amount * 0.94m));
    var hull = ids.Registry.TryGet(ids.Carrier);
    var premium = hull is null ? 0m : ids.Registry.QuoteDailyPremium(hull);
    var fuel = world.Inventory.GetQuantity(new InventoryKey(ids.Carrier, here.Hub.LocationId, ids.Fuel)).Value;
    var portFee = PortTier.DockStandingFee(PortTier.ForRole(here.Hub.Role));
    var quoted = HaulQuote.Forecast(0m, 0m, estimate.FuelUnits, fuel, ids.Hull.FuelTankCapacity.Value,
      estimate.Tolls.Amount, world.Policy.WageRatePerHour.Amount, ids.Hull.CrewLaborPerUnderwayHour,
      premium, portFee, TransitProfiles.Factors(Profile).WearPerUnderwayHour, hull?.RatedLife ?? 0m, hours);
    var levy = player.Levy == LevyState.Due && player.LevySystemId == here.Hub.SystemId
      || player.Drama && player.Levy == LevyState.None ? HaulQuote.LevyCash : 0m;
    var lien = HaulQuote.ForecastLien(hull?.LienPrincipal ?? 0m, sim.State.Clock.Date.DayIndex - 1, hours);
    var maintenance = hull is { RatedLife: > 0m }
      ? Cents(estimate.DriveWear / hull.RatedLife * ids.Registry.QuoteElectiveOverhaul(hull))
      : 0m;
    var cost = new Costs(quoted.Fuel, Math.Max(0m, quoted.Tolls - portFee * HaulQuote.ChargeDays(hours)),
      quoted.Daily + portFee * HaulQuote.ChargeDays(hours), levy, lien, maintenance);
    if (Cargo is null)
    {
      var affordable = Math.Max(0m, Math.Floor((bank.Cash.Amount - CashReserve - cost.Budget) / quote.Ask.Amount));
      units = (int)Math.Min(units, affordable);
    }
    var start = Cargo?.StartingCash ?? bank.Cash.Amount;
    var paid = Cargo?.Paid.Amount ?? quote.Ask.Amount * units;
    if (Cargo is { } lot)
      cost = cost with { Other = start - paid - bank.Cash.Amount };
    var bid = Cargo is { HedgeDestination: not null } locked ? locked.HedgeBid : destination.Bid;
    var trade = new TradeResult(start, paid, bid.Amount * units, cost);
    var worn = hull is { OverhaulDue: true };
    var longHop = timing.HopsLy.Any(ly => ly > 10);
    var risk = trade.Margin < 3m || destination.Confidence < 75 || lien > 0m || maintenance > 40m || worn || longHop
      ? "Riskier" : "Safer";
    var note = units == 0 ? "No affordable stock" : trade.Net <= 0m ? "Costs erase the spread"
      : lien > 0m ? "Lien payments during passage"
      : worn ? "Drive is due for overhaul"
      : longHop ? "Long hop uses the costly range band"
      : destination.Confidence < 75 ? "Price may move before arrival" : "Steadier buying demand";
    return new(quote, destination, dest.Hub.SystemId, dest.Hub.Name, units, hours, hedge, trade, risk, note, timing);
  }

  private static string? Passage(EconomySimulation sim, CampaignWorld.Ids ids)
  {
    var world = sim.State.World;
    var ship = world.Shipments.FirstOrDefault(s => !s.IsLegacy && s.FirmId.Equals(ids.Carrier)
      && s.Status == ShipmentStatus.InTransit && s.Itinerary.LegCount > 0);
    if (ship is null)
      return null;
    var remaining = Math.Max(0, ship.SegmentHoursRemaining);
    var final = world.Corridors[ship.Itinerary.CorridorIds[^1]].To;
    for (var leg = ship.LegIndex + (ship.Phase == ShipmentPhase.Underway ? 1 : 0); leg < ship.Itinerary.LegCount; leg++)
      remaining += TransitProfiles.EffectiveHours(world.Corridors[ship.Itinerary.CorridorIds[leg]], ship.TransitProfile);
    for (var leg = ship.LegIndex; leg < ship.Itinerary.LegCount; leg++)
      remaining += world.Hubs[world.Corridors[ship.Itinerary.CorridorIds[leg]].To].DwellHours;
    return $"To {world.Hubs[final].Name} · {(remaining > 0 ? $"about {remaining / 24m:0.00} d ({remaining} h) remaining" : "waiting to dock")}";
  }

  private InventoryKey Shelf(CampaignWorld.Ids ids, CampaignWorld.Site site, Commodity goods) =>
    new(ids.Station, _shelves.GetValueOrDefault(site.Hub.SystemId, site.Hub.LocationId), goods.Product);

  private TradeResult? SaleAt(EconomySimulation sim, CampaignWorld.Ids ids, CampaignWorld.Site here,
    CargoLot lot, FirmLedger bank)
  {
    if (lot.HedgeDestination is { } locked && locked != here.Hub.SystemId)
      return null;
    var world = sim.State.World;
    if (world.Inventory.GetQuantity(new InventoryKey(ids.Carrier, here.Hub.LocationId, lot.Commodity.Product)).Value < lot.Units)
      return null;
    var bid = lot.HedgeDestination is null ? Price(sim, ids, here, lot.Commodity).Bid : lot.HedgeBid;
    var gross = bid.Amount * lot.Units;
    if (world.Ledgers[ids.Station].Cash.Amount < gross)
      return null;
    var cost = PostedCosts(bank, lot);
    return new(lot.StartingCash, lot.Paid.Amount, gross, cost, bank.Cash.Amount + gross, _arrivalBank);
  }

  private static Costs PostedCosts(FirmLedger bank, CargoLot lot)
  {
    var cash = bank.Account(AccountRole.Cash);
    decimal fuel = 0, passage = 0, daily = 0, levy = 0, lien = 0;
    foreach (var row in bank.Entries.Skip(lot.EntryMark))
    {
      if (row.AccountId != cash || row.Side != LedgerSide.Credit)
        continue;
      var amount = row.Amount.Amount;
      switch (row.Memo)
      {
        case "Cash purchase": fuel += amount; break;
        case "Hull insurance settlement": daily += amount; break;
        case "dock fuel levy": levy += amount; break;
        case LienPulse.ServiceMemo: lien += amount; break;
        default: passage += amount; break;
      }
    }
    return new(fuel, passage, daily, levy, lien, 0m,
      lot.StartingCash - lot.Paid.Amount - bank.Cash.Amount - fuel - passage - daily - levy - lien);
  }

  public PlayerActionResult Execute(EconomySimulation sim, CampaignWorld.Ids ids, PlayerControlState player,
    CampaignWorld.Site here, PlayerOrder order)
  {
    var action = order.Kind switch { PlayerOrderKind.BuyCargo => Buy, PlayerOrderKind.SellCargo => Sell, _ => Hedge };
    PlayerActionResult Reject(string message) => PlayerActionResult.Fail(action, PlayerActionErrorCodes.Rejected, message);
    var world = sim.State.World;
    var bank = world.Ledgers[ids.Carrier];
    if (world.Shipments.Any(s => s.FirmId == ids.Carrier && s.Status == ShipmentStatus.InTransit)
        || world.PendingPlanShipments.Any(p => p.FirmId == ids.Carrier)
        || world.PendingPlanRepositions.Any(p => p.FirmId == ids.Carrier))
      return Reject("Hull busy");
    if (order.OriginSystemId != here.Hub.SystemId)
      return Reject("Dock changed; review the new market");

    if (order.Kind == PlayerOrderKind.SellCargo)
    {
      if (Cargo is not { } cargo || SaleAt(sim, ids, here, cargo, bank) is not { } sale)
        return Reject("No funded buyer for this lot here");
      if (sale.Gross != order.LiftLimit)
        return Reject("Bid changed; review the new sale");
      var unit = Money.From(sale.Gross / cargo.Units);
      if (!Settle(sim, ids, here, cargo.Commodity, cargo.Units, unit, purchase: false))
        return Reject("Sale did not clear");
      Receipt = sale with { PostedBank = bank.Cash.Amount };
      Cargo = null;
      if (cargo.HedgeDestination is not null)
        ids.Reputation.Bump(ids.Carrier, HaulQuote.PaydayBump, "clean-payday");
      return PlayerActionResult.Success(action, $"Sold {cargo.Units} {cargo.Commodity.Name}. {Receipt.CashText}.");
    }

    if (!ids.Registry.CanOperate(ids.Carrier) || player.Manifest.Used >= 1m
        || !ids.Sites.TryGetValue(order.DestSystemId ?? "", out var dest) || here == dest)
      return Reject("Choose a reachable market with a clear hold and operating license");

    if (order.Kind == PlayerOrderKind.HedgeCargo)
    {
      if (Cargo is not { HedgeDestination: null } cargo)
        return Reject("Load an uncommitted lot first");
      var route = Plan(sim, ids, player, here, dest, Price(sim, ids, here, cargo.Commodity), bank);
      if (route is null || route.HedgeBid.Amount != order.LiftLimit
          || route.HedgeBid.Amount * cargo.Units > world.Ledgers[ids.Station].Cash.Amount)
        return Reject("Guaranteed bid changed or buyer cannot fund it");
      Cargo = cargo with { HedgeDestination = dest.Hub.SystemId, HedgeBid = route.HedgeBid };
      return PlayerActionResult.Success(action, $"Fixed buyer: {dest.Hub.Name} at {route.HedgeBid.Amount:0.00} per unit");
    }

    var commodity = Goods(ids).FirstOrDefault(goods => goods.Id == order.SkuLabel);
    if (commodity is null || Cargo is not null)
      return Reject("Sell the current lot before buying another");
    var local = Price(sim, ids, here, commodity);
    var plan = Plan(sim, ids, player, here, dest, local, bank);
    if (plan is null || !plan.CanBuy || plan.Units != order.Quantity || local.Ask.Amount != order.LiftLimit)
      return Reject("Stock, price or protected reserve changed; review the lot");
    var before = bank.Cash.Amount;
    if (!Settle(sim, ids, here, commodity, plan.Units, local.Ask, purchase: true))
      return Reject("Purchase did not clear");
    Cargo = new(commodity, plan.Units, Money.From(before - bank.Cash.Amount), before, bank.Entries.Count,
      here.Hub.SystemId, dest.Hub.SystemId);
    _arrivalBank = null;
    Receipt = null;
    player.OpenVoyage = null;
    player.ArrivalNote = "";
    return PlayerActionResult.Success(action, $"Bought {plan.Units} {commodity.Name}. Cash {before:0.00} → {bank.Cash.Amount:0.00}.");
  }

  private bool Settle(EconomySimulation sim, CampaignWorld.Ids ids, CampaignWorld.Site site, Commodity commodity,
    int units, Money unit, bool purchase)
  {
    var world = sim.State.World;
    var location = site.Hub.LocationId;
    var qty = Quantity.From(units);
    var total = unit * units;
    var shelf = Shelf(ids, site, commodity);
    var hold = new InventoryKey(ids.Carrier, location, commodity.Product);
    var sellerKey = purchase ? shelf : hold;
    var buyerKey = purchase ? hold : shelf;
    var seller = sellerKey.FirmId;
    var buyer = buyerKey.FirmId;
    if (world.Ledgers[buyer].Cash < total
        || !CoreInventoryBridge.TryTake(world, sellerKey, qty,
          out var batches, out var cogs))
      return false;
    foreach (var batch in batches)
      CoreInventoryBridge.Add(world, buyerKey, batch with { UnitCost = unit });
    LedgerEngine.PostCashSale(world.Ledgers[seller], total, cogs, sim.State.Clock.Date);
    LedgerEngine.PostCashPurchase(world.Ledgers[buyer], total, sim.State.Clock.Date);
    sim.State.AppendEvent(new GoodsSoldInterFirm(sim.State.Clock, seller, buyer, location, commodity.Product, qty, unit, total));
    if (!_tapes.TryGetValue(site.Hub.SystemId, out var tape))
      _tapes.Add(site.Hub.SystemId, tape = new());
    tape.RecordTrade(commodity.Product, qty, unit, sim.State.Clock);
    return true;
  }

  public void ObserveShipment(EconomySimulation sim, CampaignWorld.Ids ids, int firstEvent)
  {
    if (LoadingHour is { } planned && Cargo is { } cargo)
    {
      var ship = sim.State.World.Shipments.LastOrDefault(s => !s.IsLegacy && s.FirmId == ids.Carrier
        && s.ProductId == cargo.Commodity.Product && s.DepartedAt.HourIndex >= planned);
      if (ship is not null)
      {
        ids.Escrow.ExcludeSpotShipment(ship.Id);
        _activeShipment = ship.Id;
        _arrivalBank = null;
        LoadingHour = null;
      }
    }

    // TransportInventory prunes completed shipments; the event survives the unload.
    if (_activeShipment is { } active && sim.State.Events.Skip(firstEvent).OfType<ShipmentDelivered>()
          .Any(delivery => delivery.ShipmentId == active.Value))
    {
      _arrivalPending = true;
      _activeShipment = null;
    }
  }

  public void PublishArrival(EconomySimulation sim, CampaignWorld.Ids ids)
  {
    if (!_arrivalPending)
      return;
    _arrivalPending = false;
    _arrivalBank = sim.State.World.Ledgers[ids.Carrier].Cash.Amount;
  }
}
