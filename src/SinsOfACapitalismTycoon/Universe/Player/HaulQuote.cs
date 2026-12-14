using Novolis.Economy;
using Novolis.Economy.Accounting;
using Novolis.Economy.Logistics;

namespace SinsOfACapitalismTycoon.Universe;

/// <summary>
/// Player-facing haul math. The quoted net is cash after lift, passage (tolls and crew),
/// bunker, premium, and the CCA skim. Same seed, same numbers.
/// </summary>
internal static class HaulQuote
{
  public const decimal SkimRate = 0.10m;
  public const decimal SkimFloor = 20m;
  public const decimal BunkerFactor = 1.5m;
  public const decimal SafeNet = 160m;
  public const decimal LevyCash = 40m;
  public const decimal PaydayBump = 8m;
  public const decimal CapitalGate = 40m;
  public const decimal BidStep = 4m;

  public static decimal Skim(decimal principal) =>
    Math.Max(Math.Round(principal * SkimRate, 2, MidpointRounding.AwayFromZero), SkimFloor);

  public static decimal Payday(decimal principal) =>
    Math.Max(0m, Math.Round(principal - Skim(principal), 2, MidpointRounding.AwayFromZero));

  public static decimal Bunker(decimal fuelUnits) =>
    Math.Round(Math.Max(fuelUnits, 0m) * CampaignWorld.FuelUnitCost * BunkerFactor, 2, MidpointRounding.AwayFromZero);

  public static long Days(long hours) => hours <= 0 ? 1 : (hours + 23) / 24;

  public static decimal ForecastLien(decimal principal, int quoteDay, long tripHours)
  {
    var first = Math.Max(quoteDay + 1L, CampaignWorld.LienServiceGraceDays + 1L);
    // Include the day spent taking the cargo before departure.
    var last = quoteDay + 1L + Days(tripHours);
    var total = 0m;
    for (var day = first; day <= last && principal > 1m; day++)
    {
      var due = LienPulse.ServiceDue(principal).Amount;
      total += due;
      principal -= due;
    }

    return total;
  }

  public static decimal Net(
    decimal principal,
    decimal lift,
    decimal haul,
    decimal fuelListCost,
    decimal bunker,
    decimal premiumPerDay,
    long hours)
  {
    var passage = Math.Max(0m, haul - fuelListCost);
    var standing = Math.Round(premiumPerDay * Days(hours), 2, MidpointRounding.AwayFromZero);
    return Math.Round(Payday(principal) - lift - passage - bunker - standing, 2, MidpointRounding.AwayFromZero);
  }

  public static decimal MarginForNet(
    decimal liftUnit,
    decimal qty,
    decimal haul,
    decimal fuelListCost,
    decimal bunker,
    decimal premiumPerDay,
    long hours,
    decimal targetNet)
  {
    var standing = premiumPerDay * Days(hours);
    var passage = Math.Max(0m, haul - fuelListCost);
    var needPayday = targetNet + liftUnit * qty + passage + bunker + standing;
    var pay = needPayday <= SkimFloor
      ? needPayday + SkimFloor
      : needPayday / (1m - SkimRate);
    if (Skim(pay) <= SkimFloor && pay - SkimFloor < needPayday)
      pay = needPayday + SkimFloor;
    var margin = pay - liftUnit * qty - haul;
    return Math.Round(Math.Max(margin, 1m), 2, MidpointRounding.AwayFromZero);
  }

  public static decimal BidDelta(int seed, string destSystemId)
  {
    var hash = 17;
    foreach (var ch in destSystemId)
      hash = unchecked(hash * 31 + ch);
    hash ^= seed;
    return (hash & 1) == 0 ? BidStep : -BidStep;
  }

  public static int Credits(decimal amount) =>
    (int)Math.Round(amount, 0, MidpointRounding.AwayFromZero);

  public readonly record struct CashResult(decimal Before, decimal Change)
  {
    public decimal Arrival => Before + Change;
    public int ShownArrival => Credits(Arrival);
    public int ShownChange => Credits(Change);
    public string SignedChange => ShownChange == 0 && Change < 0m
      ? "-0"
      : $"{ShownChange:+0;-0;0}";
    public string ArrivalText => $"Cash on arrival {ShownArrival}";
    public string ChangeText => $"Cash change {SignedChange}";
    public string RiskLabel(decimal otherChange) =>
      Change < 0m || Change < otherChange ? "Riskier" : "Safer";
  }

  public const string LevyWaitText = "Waited a day. The levy is cleared.";

  /// <summary>
  /// Day-end ticks while the ship is underway on the phone's 24-hour pulse.
  /// 207 hours → 8, 382 hours → 16, matching the port and insurance posts.
  /// </summary>
  public static int ChargeDays(long hours)
  {
    if (hours <= 0)
      return 1;
    var full = hours / 24;
    var rem = hours % 24;
    if (rem == 0)
      return (int)Math.Max(1, full - 1);
    return (int)full + (rem >= 16 ? 1 : 0);
  }

  public readonly record struct TripMoney(
    decimal YouReceive,
    decimal Cargo,
    decimal Fuel,
    decimal Tolls,
    decimal Daily,
    decimal DockCut,
    decimal CashChange);

  /// <summary>
  /// Cash change from the credits on screen to the dock you are sailing toward.
  /// Same posts the ledger writes: buyer payment, cargo, fuel, tolls, daily cost.
  /// </summary>
  public static TripMoney Forecast(
    decimal principal,
    decimal cargo,
    decimal fuelUnits,
    decimal haveFuel,
    decimal tank,
    decimal corridorToll,
    decimal wagePerHour,
    decimal crewPerHour,
    decimal premiumPerDay,
    decimal portFeePerDay,
    decimal wearPerHour,
    decimal ratedLife,
    long hours)
  {
    var days = ChargeDays(hours);
    var you = Payday(principal);
    var cut = Skim(principal);
    var fuel = FuelCash(fuelUnits, haveFuel, tank, shortHaul: hours < 24);
    var payments = days * 2 + (hours % 24 > 0 && hours % 24 < 16 ? 1 : 0);
    var wages = Math.Round(payments * wagePerHour * crewPerHour, 2, MidpointRounding.AwayFromZero);
    var port = Math.Round(portFeePerDay * days, 2, MidpointRounding.AwayFromZero);
    var tolls = Math.Round(port + corridorToll + wages, 2, MidpointRounding.AwayFromZero);
    // The posted daily settlement prices wear through the preceding billing day.
    var pricedHours = Math.Max(0L, hours - 24);
    var addedLife = ratedLife <= 0m ? 0m : pricedHours * wearPerHour / ratedLife;
    var endPremium = premiumPerDay * (1m + 0.75m * addedLife);
    var average = (premiumPerDay + endPremium) / 2m;
    var idle = premiumPerDay * CampaignWorld.IdleStandingPremiumFactor
               + endPremium * CampaignWorld.IdleStandingPremiumFactor;
    // A sub-day delivery still settles a day of insurance, even without a port-standing post.
    var daily = Math.Round(average * Math.Max(1, days) + idle, 2, MidpointRounding.AwayFromZero);
    var change = Math.Round(you - cargo - fuel - tolls - daily, 2, MidpointRounding.AwayFromZero);
    return new TripMoney(you, cargo, fuel, tolls, daily, cut, change);
  }

  /// <summary>
  /// Cash spent buying fuel. Depart buys only when the tank is under the 8-unit floor.
  /// A hop that lands under that floor pays one floor-lot at the hub price and one at
  /// the procurement price — the two fills the carrier posts.
  /// </summary>
  public static decimal FuelCash(decimal fuelUnits, decimal haveFuel, decimal tank, bool shortHaul = false)
  {
    const decimal floor = 8m;
    var departNeed = Math.Min(Math.Max(floor, fuelUnits), Math.Max(tank, floor));
    decimal cash = 0m;
    var have = haveFuel;
    if (have + 0.0000001m < departNeed)
    {
      var buy = Math.Max(12m, departNeed - have + 4m);
      var procure = Math.Max(floor, departNeed - have + 2m);
      // The short-hop departure fills the dock order; the backup order is not a second
      // departure debit. The fill is priced at the dock ask, not the order's limit.
      cash += shortHaul
        ? buy * CampaignWorld.FuelUnitCost * 1.2m
        : (buy * BunkerFactor + procure * 1.8m) * CampaignWorld.FuelUnitCost;
      have += buy;
    }

    if (have - Math.Max(fuelUnits, 0m) < floor)
    {
      cash += floor * CampaignWorld.FuelUnitCost * BunkerFactor
              + floor * CampaignWorld.FuelUnitCost * 1.8m;
    }

    return Math.Round(cash, 2, MidpointRounding.AwayFromZero);
  }

  public static string StandingCopy(decimal score)
  {
    var shown = Credits(score);
    if (score + 0.01m >= CapitalGate)
      return $"Reputation {shown} · Parts contracts are posted";
    var left = (int)Math.Ceiling((CapitalGate - score) / PaydayBump);
    var word = left == 1 ? "delivery" : "deliveries";
    return $"Reputation {shown} · {left} paid {word} until Parts";
  }

  public static string LevyOutcome(PlayerControlState player, string systemId, int day) =>
    player.LevyResolvedDay == day && string.Equals(player.LevySystemId, systemId, StringComparison.OrdinalIgnoreCase)
      ? player.LevyNote : "";

  public static string LevyClause(PlayerControlState player, string systemId, int day)
  {
    if (player.LevySystemId is null
        || !player.LevySystemId.Equals(systemId, StringComparison.OrdinalIgnoreCase))
      return "";

    if (player.Levy == LevyState.Due)
      return $" Leave today · pay {LevyCash:0}. Wait a day · free. Next Ore contract may move by {BidStep * OpeningCharter.LotSize:0} credits.";
    var outcome = LevyOutcome(player, systemId, day);
    return outcome.Length > 0 ? $" {outcome}" : "";
  }

  public static void Publish(CampaignRunner.LiveSession session)
  {
    var player = session.Player;
    if (player.Manifest.Used < 1m
        && session.Sim.State.World.Ledgers.TryGetValue(session.Ids.Carrier, out var quoted))
    {
      player.QuoteEntryCount = quoted.Entries.Count;
      player.QuoteCash = quoted.Cash.Amount;
    }
    var dayNow = session.Sim.State.Clock.Date.DayIndex;
    if (player.Levy == LevyState.Due
        && player.LevySystemId is not null
        && player.LevySystemId.Equals(session.CurrentSystemId, StringComparison.OrdinalIgnoreCase)
        && player.Manifest.Used < 1m
        && !player.LevyPresented)
    {
      player.LevyPresented = true;
    }

    if (player.Levy == LevyState.Due && player.LevyWait && player.LevyPresented && dayNow > player.LevyDay)
    {
      player.Levy = LevyState.Cleared;
      player.LevyWait = false;
      player.LevyResolvedDay = dayNow;
      player.LevyNote = LevyWaitText;
      if (player.LevySystemId is not null && session.Ids.BidShift is null)
      {
        session.Ids.BidShift = new DockBidShift
        {
          OriginSystemId = player.LevySystemId,
          Seed = unchecked((int)session.Sim.State.Seed),
        };
      }
    }

    var underway = session.Sim.State.World.Shipments.Any(s =>
      !s.IsLegacy && s.FirmId.Equals(session.Ids.Carrier) && s.Status == ShipmentStatus.InTransit);
    if (underway)
    {
      player.ArrivalNote = "";
      return;
    }

    var slip = player.OpenVoyage;
    if (slip is null || player.Manifest.Used >= 1m)
      return;

    var day = session.Sim.State.Clock.Date.DayIndex;
    if (session.Sim.State.Clock.HourIndex <= slip.DepartHour)
      return;
    if (!session.CurrentSystemId.Equals(slip.DestSystemId, StringComparison.OrdinalIgnoreCase))
      return;

    if (string.IsNullOrEmpty(slip.Receipt))
    {
      var cash = session.Sim.State.World.Ledgers.TryGetValue(session.Ids.Carrier, out var led)
        ? led.Cash.Amount
        : 0m;
      slip.Receipt = ReceiptText(session, slip, cash);
    }

    player.ArrivalNote = slip.Receipt + LevyClause(player, session.CurrentSystemId, day);
  }

  private static string ReceiptText(CampaignRunner.LiveSession session, VoyageSlip slip, decimal cash)
  {
    decimal Sum(string memo)
    {
      if (!session.Sim.State.World.Ledgers.TryGetValue(session.Ids.Carrier, out var ledger))
        return 0m;
      var from = Math.Clamp(slip.EntryMark, 0, ledger.Entries.Count);
      return ledger.Entries
        .Skip(from)
        .Where(entry => entry.Memo == memo && entry.Side == LedgerSide.Debit)
        .Sum(entry => entry.Amount.Amount);
    }

    var result = new CashResult(slip.QuoteCash, cash - slip.QuoteCash);
    var paid = Sum("CCA escrow payout");
    var youExact = slip.PaydaySeen ? (paid > 0m ? paid : slip.Payday) : 0m;
    var cargoExact = Sum("dock lift");
    var fuelExact = Sum("Cash purchase");
    var dailyExact = Sum("Hull insurance settlement");
    var you = Credits(youExact);
    var cargo = Credits(cargoExact);
    var fuel = Credits(fuelExact);
    var daily = Credits(dailyExact);
    var cut = Credits(slip.Skim);
    var lien = Credits(Sum(LienPulse.ServiceMemo));
    var tolls = you - cargo - fuel - daily - lien - result.ShownChange;
    var lienLine = lien > 0 ? $" Lien {lien}." : "";
    if (!slip.PaydaySeen)
      return $"Buyer has not paid {Credits(slip.Principal)}. Wait, or leave. {result.ArrivalText}.";

    return $"{result.ArrivalText}. You received {you}. Cargo cost {cargo}. Fuel {fuel}. Tolls {tolls}. Daily cost {daily}.{lienLine} Dock cut {cut}. {result.ChangeText}.";
  }
}

internal enum LevyState
{
  None,
  Due,
  Paid,
  Cleared,
}

internal sealed class VoyageSlip
{
  public decimal CashAtDepart { get; init; }
  public decimal QuoteCash { get; init; }

  /// <summary>Ledger length when the route card was quoted, so the receipt sums the same trip.</summary>
  public int EntryMark { get; init; }
  public decimal Principal { get; init; }
  public decimal Bunker { get; init; }
  public decimal PremiumPerDay { get; init; }
  public long DepartHour { get; init; }
  public string DestName { get; init; } = "";
  public string DestSystemId { get; init; } = "";
  public bool PaydaySeen { get; set; }
  public decimal Payday { get; set; }
  public decimal Skim { get; set; }

  /// <summary>Trip receipt frozen at arrival, so a later levy wait does not rewrite Cash change.</summary>
  public string Receipt { get; set; } = "";
}

internal sealed class DockBidShift
{
  public required string OriginSystemId { get; init; }
  public int Seed { get; init; }
}
