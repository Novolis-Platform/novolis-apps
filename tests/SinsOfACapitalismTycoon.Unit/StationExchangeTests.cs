using Novolis.Economy;
using Novolis.Economy.Accounting;
using Novolis.Economy.Production;
using Novolis.Economy.Simulation;
using SinsOfACapitalismTycoon.Universe;

namespace SinsOfACapitalismTycoon.Unit;

public sealed class StationExchangeTests
{
  [Test]
  public async Task Seed_42_surplus_shortage_and_frontier_are_explainable_after_costs()
  {
    var session = Open(42, drama: true);
    await session.PulsePlayAsync(24);
    var safe = Route(session, "Proxima");
    var premium = Route(session, "Alpha");
    var frontier = Route(session, "Wolf");
    Print(safe);
    Print(premium);
    Print(frontier);
    await Assert.That(safe.Local.Reason).IsEqualTo("Sol surplus");
    await Assert.That(safe.Destination.Bid).IsGreaterThan(safe.Local.Ask);
    await Assert.That(safe.Trade.Margin is >= 4m and <= 16m).IsTrue();
    await Assert.That(safe.Risk).IsEqualTo("Safer");
    await Assert.That(premium.Destination.Bid).IsGreaterThan(safe.Destination.Bid);
    await Assert.That(premium.Destination.Confidence).IsLessThan(safe.Destination.Confidence);
    await Assert.That(frontier.Hours).IsGreaterThan(safe.Hours);
    await Assert.That(frontier.Trade.Change).IsLessThan(0m);
    await Assert.That(frontier.Risk).IsEqualTo("Riskier");
    var routes = session.LastBridge!.Exchange!.Routes;
    var ranked = routes.Where(r => r.CanBuy).Select(r => r.Trade.Net).ToArray();
    await Assert.That(ranked.SequenceEqual(ranked.OrderDescending())).IsTrue();
    await Assert.That(routes.Any(r => r.Trade.Net < 0m)).IsTrue();
    await Assert.That(routes.Where(r => r.Trade.Net <= 0m).All(r => r.Trade.Outcome != "Profit" && r.Risk == "Riskier")).IsTrue();
    await Assert.That(new StationExchange.TradeResult(100m, 20m, 20.01m, default).Outcome).IsEqualTo("Thin return");
  }

  [Test]
  public async Task Reserve_and_physical_capacity_bound_the_whole_lot_and_debit_is_exact()
  {
    var session = Open(42);
    var quote = Route(session, "Proxima");
    var bank = Bank(session);
    var cash = bank.Cash.Amount;
    var hour = session.Sim.State.Clock.HourIndex;
    await Enqueue(session, Purchase(session, quote) with { Quantity = 37 });
    await Assert.That(session.Player.LastAction!.Ok).IsFalse();
    await Assert.That(bank.Cash.Amount).IsEqualTo(cash);
    await Enqueue(session, Purchase(session, quote));
    await Assert.That(session.Player.LastAction!.Ok).IsTrue();
    await Assert.That(session.Sim.State.Clock.HourIndex).IsEqualTo(hour);
    await Assert.That(bank.Cash.Amount).IsEqualTo(cash - quote.Trade.CargoCost);
    await Assert.That(session.Player.Exchange.Cargo!.Units).IsLessThanOrEqualTo((int)CampaignWorld.HullCargoCapacity);
    var next = session.LastBridge!.Exchange!.Local.Single(row => row.Commodity.Id == "provisions");
    await Assert.That(next.Stock).IsEqualTo(quote.Local.Stock - quote.Units);
    await Assert.That(next.Ask).IsGreaterThan(quote.Local.Ask);

    var shortSession = Open(42);
    var shortBank = Bank(shortSession);
    shortBank.Post(AccountRole.WageExpense, AccountRole.Cash, shortBank.Cash - Novolis.Economy.Primitives.Money.From(300m),
      shortSession.Sim.State.Clock.Date, "test reserve");
    await Enqueue(shortSession, Purchase(shortSession, quote));
    await Assert.That(shortSession.Player.LastAction!.Ok).IsFalse();
    await Assert.That(shortBank.Cash.Amount).IsEqualTo(300m);

    var crowded = Open(42);
    var dock = crowded.Ids.Sites[crowded.CurrentSystemId].Hub.LocationId;
    var stock = new InventoryKey(crowded.Ids.Carrier, dock, crowded.Ids.Ore);
    CoreInventoryBridge.Add(crowded.Sim.State.World, stock, new ProductBatch(crowded.Ids.Ore, Quantity.From(30),
      new ProductQuality(100m), Novolis.Economy.Primitives.Money.From(2m), crowded.Sim.State.Clock.Date, null));
    var smallLot = Route(crowded, "Proxima");
    await Assert.That(smallLot.Units).IsEqualTo(6);
    await Enqueue(crowded, Purchase(crowded, smallLot));
    await Assert.That(crowded.Player.Exchange.Cargo!.Units).IsEqualTo(6);
  }

  [Test]
  public async Task Seed_1001_owned_cargo_moves_in_the_hull_then_sale_matches_receipt_and_bank()
  {
    var session = Open(1001);
    var quote = Route(session, "Proxima");
    var bank = Bank(session);
    var before = bank.Cash.Amount;
    await Enqueue(session, Purchase(session, quote));
    await Assert.That(session.Player.LastAction!.Ok).IsTrue();
    var initialLife = session.Ids.Registry.TryGet(session.Ids.Carrier)!.LifeUsed;
    await Sail(session, quote);
    var board = session.CaptureBridge().Exchange!;
    await Assert.That(board.AtTradeDestination).IsTrue();
    await Assert.That(session.Ids.Escrow.OpenPrincipalFor(session.Ids.Carrier)).IsEqualTo(0m);
    await Assert.That(session.Ids.Registry.TryGet(session.Ids.Carrier)!.LifeUsed).IsGreaterThan(initialLife);
    var arrival = bank.Cash.Amount;
    var sale = board.Sale!;
    await Assert.That(sale.ArrivalCash).IsEqualTo(arrival);
    await Enqueue(session, new(PlayerOrderKind.SellCargo, OriginSystemId: session.CurrentSystemId, LiftLimit: sale.Gross));
    var receipt = session.LastBridge!.Exchange!.Receipt!;
    await Assert.That(session.Player.LastAction!.Ok).IsTrue();
    await Assert.That(receipt).IsEqualTo(sale);
    await Assert.That(bank.Cash.Amount).IsEqualTo(arrival + sale.Gross);
    await Assert.That(receipt.Change).IsEqualTo(bank.Cash.Amount - before);
    await Assert.That(session.Player.Exchange.Cargo).IsNull();
    await Assert.That(session.CurrentSystemId).IsEqualTo(quote.DestSystemId);
    Console.WriteLine($"Seed 1001: {receipt.MathText}\n{receipt.NetText}");
  }

  [Test]
  public async Task Rigil_and_Wolf_sale_cards_use_the_same_arrival_and_change_as_settlement()
  {
    foreach (var target in new[] { "Alpha", "Wolf" })
    {
      var session = Open(42);
      var route = Route(session, target);
      await Enqueue(session, Purchase(session, route));
      await Sail(session, route);
      var board = session.CaptureBridge().Exchange!;
      var card = board.Sale!;
      var arrival = Bank(session).Cash.Amount;
      await Assert.That(card.AtArrivalCash).IsEqualTo(arrival);
      await Enqueue(session, new(PlayerOrderKind.SellCargo, OriginSystemId: session.CurrentSystemId, LiftLimit: card.Gross));
      var posted = session.LastBridge!.Exchange!.Receipt!;
      await Assert.That(posted).IsEqualTo(card);
      await Assert.That(posted.CashAfter).IsEqualTo(Bank(session).Cash.Amount);
    }
  }

  [Test]
  public async Task Fixed_buyer_does_not_move_with_time_and_earns_reputation_on_sale()
  {
    var session = Open(42);
    var quote = Route(session, "Alpha");
    await Enqueue(session, Purchase(session, quote));
    var loaded = Route(session, "Alpha");
    await Enqueue(session, new(PlayerOrderKind.HedgeCargo, OriginSystemId: session.CurrentSystemId,
      DestSystemId: loaded.DestSystemId, LiftLimit: loaded.HedgeBid.Amount));
    var lot = session.Player.Exchange.Cargo!;
    await Assert.That(lot.HedgeBid.Amount).IsEqualTo(loaded.HedgeBid.Amount);
    await Assert.That(session.LastBridge!.Exchange!.Sale).IsNull();
    await Sail(session, loaded);
    var initial = session.CaptureBridge().Exchange!.Sale!;
    var here = session.Ids.Sites[session.CurrentSystemId];
    var market = session.Player.Exchange.Price(session.Sim, session.Ids, here, lot.Commodity);
    await session.PulsePlayAsync(24);
    var changed = session.Player.Exchange.Price(session.Sim, session.Ids, here, lot.Commodity);
    await Assert.That(changed.Bid).IsNotEqualTo(market.Bid);
    var now = session.CaptureBridge().Exchange!.Sale!;
    await Assert.That(now.Gross).IsEqualTo(initial.Gross);
    await Assert.That(now.Gross).IsEqualTo(lot.HedgeBid.Amount * lot.Units);
    var rep = session.Ids.Reputation.Get(session.Ids.Carrier);
    await Enqueue(session, new(PlayerOrderKind.SellCargo, OriginSystemId: session.CurrentSystemId, LiftLimit: now.Gross));
    await Assert.That(session.Ids.Reputation.Get(session.Ids.Carrier)).IsEqualTo(rep + HaulQuote.PaydayBump);
  }

  [Test]
  public async Task Frontier_and_lien_can_erase_a_positive_gross_spread()
  {
    var session = Open(42, drama: true);
    var frontier = Route(session, "Wolf");
    await Assert.That(frontier.Trade.Costs.Levy).IsEqualTo(40m);
    await Assert.That(Route(session, "Capella").Trade.Costs.Lien).IsEqualTo(0m);
    // The catalog route takes days, not the old artificial month. Quote it
    // near the grace-period boundary to exercise a real lien debit window.
    for (var day = 0; day < CampaignWorld.LienServiceGraceDays; day++)
    {
      session.StepDay();
      await session.PulsePlayAsync(24);
    }
    var capella = Route(session, "Capella");
    await Assert.That(capella.Trade.Costs.Lien).IsGreaterThan(0m);
    await Assert.That(capella.Trade.Costs.Maintenance).IsGreaterThan(frontier.Trade.Costs.Maintenance);
    await Assert.That(capella.Trade.Net).IsLessThan(0m);
    await Assert.That(capella.Risk).IsEqualTo("Riskier");
  }

  private static CampaignRunner.LiveSession Open(ulong seed, bool drama = false)
  {
    var session = new CampaignRunner.LiveSession(seed, 180 * 24, drama, playerControl: true, autopilot: false);
    session.SetClock(DecisionAttention.HardPause);
    return session;
  }

  private static FirmLedger Bank(CampaignRunner.LiveSession session) => session.Sim.State.World.Ledgers[session.Ids.Carrier];

  private static StationExchange.Route Route(CampaignRunner.LiveSession session, string system) =>
    session.CaptureBridge().Exchange!.Routes.First(r => r.DestName.Contains(system, StringComparison.OrdinalIgnoreCase)
      && r.Local.Commodity.Id == "provisions");

  private static PlayerOrder Purchase(CampaignRunner.LiveSession session, StationExchange.Route route) =>
    new(PlayerOrderKind.BuyCargo, OriginSystemId: session.CurrentSystemId, DestSystemId: route.DestSystemId,
      SkuLabel: route.Local.Commodity.Id, Quantity: route.Units, LiftLimit: route.Local.Ask.Amount);

  private static void Print(StationExchange.Route route) =>
    Console.WriteLine($"{route.DestName}: {route.Units} @ {route.Local.Ask.Amount} → {route.Destination.Bid.Amount}\n"
                      + $"{route.Hours}h · {route.Trade.NetText}\n{route.Trade.MathText}");

  private static async Task Enqueue(CampaignRunner.LiveSession session, PlayerOrder order)
  {
    session.Player.Orders.Enqueue(order);
    await session.PulsePlayAsync(1);
  }

  private static async Task Sail(CampaignRunner.LiveSession session, StationExchange.Route route)
  {
    await Enqueue(session, new(PlayerOrderKind.TravelTo, DestSystemId: route.DestSystemId, Profile: StationExchange.Profile));
    for (var day = 0; day < 40 && session.CurrentSystemId != route.DestSystemId; day++)
      await session.PulsePlayAsync(24);
    await Assert.That(session.CurrentSystemId).IsEqualTo(route.DestSystemId);
  }
}
