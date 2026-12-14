using Novolis.Economy;
using Novolis.Economy.Accounting;
using Novolis.Economy.Logistics;
using Novolis.Economy.Simulation;

namespace SinsOfACapitalismTycoon.Universe;

/// <summary>
/// CCA escrow: hold Ops cash until delivery; 5% issuer fee; ≥10% contractor skim to underwriter.
/// Clawback on cancel. Never touches Core books.
/// </summary>
internal sealed class EscrowBook
{
  /// <summary>Max fraction of open principal that may be floated mid-haul (fuel / premium).</summary>
  public const decimal MaxWorkingFloatFraction = 0.20m;

  public sealed record OpenEscrow(
    Guid ShipmentKey,
    FirmId Carrier,
    FirmId Buyer,
    Money Principal,
    Money IssuerFee,
    ProductId Product,
    int OpenedDay);

  private readonly Dictionary<Guid, OpenEscrow> _open = new();
  private readonly Dictionary<Guid, decimal> _workingAdvances = new();
  private readonly HashSet<Guid> _seenShipments = [];
  private readonly List<ShipmentDelivered> _unsettled = [];
  private readonly HashSet<Guid> _settled = [];
  private readonly HashSet<Guid> _spotShipments = [];
  private int _eventScan;
  /// <summary>Staged unit delivery pay (DestBid) for OwnerMaster hauls — firm escrow principal.</summary>
  private readonly Dictionary<string, decimal> _stagedUnitPay = new(StringComparer.OrdinalIgnoreCase);

  public sealed record EscrowNotice(
    string Kind,
    string CarrierRegistryName,
    FirmId CarrierFirmId,
    decimal Amount,
    string Detail,
    int Day);

  private readonly List<EscrowNotice> _pendingNotices = [];

  public int OpenCount => _open.Count;
  public void ExcludeSpotShipment(ShipmentId shipment) => _spotShipments.Add(shipment.Value);
  public decimal ReleasedTotal { get; private set; }
  public decimal ClawedTotal { get; private set; }
  public decimal IssuerFeesTotal { get; private set; }
  public decimal ContractorSkimTotal { get; private set; }

  public bool FirmHasOpen(FirmId firm) => _open.Values.Any(e => e.Carrier.Equals(firm));

  /// <summary>Open CCA principal still held for this carrier (clockwork mid-haul).</summary>
  public decimal OpenPrincipalFor(FirmId firm) =>
    _open.Values.Where(e => e.Carrier.Equals(firm)).Sum(e => e.Principal.Amount);

  /// <summary>Days since oldest open escrow for carrier (0 if none).</summary>
  public int OpenAgeDays(FirmId firm, int todayDay)
  {
    var oldest = _open.Values
      .Where(e => e.Carrier.Equals(firm))
      .Select(e => e.OpenedDay)
      .DefaultIfEmpty(todayDay)
      .Min();
    return Math.Max(0, todayDay - oldest);
  }

  /// <summary>
  /// Advance working capital against an open CCA escrow (fuel / premium runway mid-haul).
  /// Deducted from the eventual carrier release.
  /// </summary>
  public bool TryFloatWorkingCapital(
    EconomyWorld world,
    CampaignWorld.Ids ids,
    FirmId carrier,
    decimal need,
    SimulationDate date,
    MilestoneLog? milestones = null)
  {
    if (need < 20m)
    {
      return false;
    }

    Guid? key = null;
    OpenEscrow? esc = null;
    foreach (var (k, e) in _open)
    {
      if (e.Carrier.Equals(carrier))
      {
        key = k;
        esc = e;
        break;
      }
    }

    if (key is null || esc is null
        || !world.Ledgers.TryGetValue(ids.Station, out var station)
        || !world.Ledgers.TryGetValue(carrier, out var firm))
    {
      return false;
    }

    var already = _workingAdvances.GetValueOrDefault(key.Value);
    var room = Math.Max(0m, esc.Principal.Amount * MaxWorkingFloatFraction - already);
    var amt = Math.Min(need, room);
    if (amt < 20m || station.Cash.Amount + 0.0001m < amt)
    {
      return false;
    }

    var pay = Money.From(amt);
    station.Post(AccountRole.WageExpense, AccountRole.Cash, pay, date, "CCA escrow float");
    firm.Post(AccountRole.Cash, AccountRole.Revenue, pay, date, "CCA escrow float");
    _workingAdvances[key.Value] = already + amt;
    milestones?.AddOnce(date.DayIndex, "escrow-float",
      $"{ids.Registry.TryGet(carrier)?.RegistryName ?? "tramp"} {amt:0.#}");
    return true;
  }

  /// <summary>
  /// Stage the contracted unit pay (dest bid) when the captain accepts a haul.
  /// Escrow opens at sail using this rate × shipped qty (firm pays for A→B delivery).
  /// </summary>
  public void StageHaulContract(FirmId carrier, ProductId product, decimal unitPay)
  {
    if (unitPay <= 0m)
    {
      return;
    }

    _stagedUnitPay[StageKey(carrier, product)] = unitPay;
  }

  public IReadOnlyList<EscrowNotice> DrainNotices()
  {
    if (_pendingNotices.Count == 0)
    {
      return Array.Empty<EscrowNotice>();
    }

    var copy = _pendingNotices.ToList();
    _pendingNotices.Clear();
    return copy;
  }

  /// <summary>Test/helper: queue a notice without ledger posts.</summary>
  public void QueueNotice(EscrowNotice notice) => _pendingNotices.Add(notice);

  public void TickDay(
    EconomySimulation sim,
    CampaignWorld.Ids ids,
    MilestoneLog milestones)
  {
    var world = sim.State.World;
    var day = sim.State.Clock.Date.DayIndex;
    var date = sim.State.Clock.Date;

    foreach (var ship in world.Shipments.Where(s => !s.IsLegacy).ToList())
    {
      if (ship.Phase is ShipmentPhase.Underway or ShipmentPhase.Loading or ShipmentPhase.WaitingBerth)
      {
        TryOpen(world, ids, ship, day, date, milestones);
      }

      if (ship.Phase == ShipmentPhase.Cancelled && _open.ContainsKey(ship.Id.Value))
      {
        Clawback(world, ids, ship.Id.Value, day, date, milestones);
      }
    }

    foreach (var ev in sim.State.Events.Skip(_eventScan))
    {
      if (ev is ShipmentDelivered delivered && !_spotShipments.Contains(delivered.ShipmentId))
      {
        _unsettled.Add(delivered);
      }
    }

    _eventScan = sim.State.Events.Count;
    for (var i = _unsettled.Count - 1; i >= 0; i--)
    {
      if (TrySettleDelivery(world, ids, _unsettled[i], day, date, milestones))
      {
        _unsettled.RemoveAt(i);
      }
    }
  }

  /// <summary>
  /// Pay a delivered OwnerMaster haul even when it departed and arrived between day-ends.
  /// A short hop otherwise never opens escrow, and the receipt stays "CCA still owes".
  /// </summary>
  private bool TrySettleDelivery(
    EconomyWorld world,
    CampaignWorld.Ids ids,
    ShipmentDelivered delivered,
    int day,
    SimulationDate date,
    MilestoneLog milestones)
  {
    if (_settled.Contains(delivered.ShipmentId))
    {
      return true;
    }

    var key = _open.ContainsKey(delivered.ShipmentId)
      ? delivered.ShipmentId
      : FindOpenKey(delivered.FirmId, delivered.ProductId);
    if (key is null)
    {
      if (!TryOpenDelivered(world, ids, delivered, day, date, milestones))
      {
        return false;
      }

      key = delivered.ShipmentId;
    }

    if (!_open.TryGetValue(key.Value, out var esc))
    {
      return false;
    }

    Release(world, ids, key.Value, esc, day, date, milestones, clawback: false);
    if (_open.ContainsKey(key.Value))
    {
      return false;
    }

    _settled.Add(delivered.ShipmentId);
    return true;
  }

  private bool TryOpenDelivered(
    EconomyWorld world,
    CampaignWorld.Ids ids,
    ShipmentDelivered delivered,
    int day,
    SimulationDate date,
    MilestoneLog milestones)
  {
    if (delivered.Quantity.Value <= 0m || _open.ContainsKey(delivered.ShipmentId))
    {
      return _open.ContainsKey(delivered.ShipmentId);
    }

    var entry = ids.Registry.TryGet(delivered.FirmId);
    if (entry is null || !entry.OwnerMaster)
    {
      return true;
    }

    var unit = UnitValue(delivered.ProductId, ids);
    var stageKey = StageKey(delivered.FirmId, delivered.ProductId);
    if (_stagedUnitPay.TryGetValue(stageKey, out var staged) && staged > 0m)
    {
      unit = staged;
    }

    var principal = Money.From(Math.Max(40m, delivered.Quantity.Value * unit));
    var issuerFee = Money.From(Math.Round(principal.Amount * 0.05m, 2, MidpointRounding.AwayFromZero));
    var buyer = PreferBuyer(delivered.ProductId, ids);
    var total = Money.From(principal.Amount + issuerFee.Amount);
    if (!world.Ledgers.TryGetValue(buyer, out var buyerLedger)
        || !world.Ledgers.TryGetValue(ids.Station, out var station)
        || buyerLedger.Cash.Amount + 0.0001m < total.Amount)
    {
      return false;
    }

    _stagedUnitPay.Remove(stageKey);
    buyerLedger.Post(AccountRole.TransportTollExpense, AccountRole.Cash, total, date, "CCA escrow hold");
    station.Post(AccountRole.Cash, AccountRole.Revenue, issuerFee, date, "CCA issuer fee 5%");
    station.Post(AccountRole.Cash, AccountRole.Revenue, principal, date, "CCA escrow custody");
    IssuerFeesTotal += issuerFee.Amount;
    _open[delivered.ShipmentId] = new OpenEscrow(
      delivered.ShipmentId, delivered.FirmId, buyer, principal, issuerFee, delivered.ProductId, day);
    var openDetail = $"open {entry.RegistryName} {principal.Amount:0} (+fee {issuerFee.Amount:0})";
    milestones.AddOnce(day, "escrow", openDetail);
    _pendingNotices.Add(new EscrowNotice(
      "open", entry.RegistryName, delivered.FirmId, principal.Amount, openDetail, day));
    return true;
  }

  private Guid? FindOpenKey(FirmId carrier, ProductId product)
  {
    foreach (var (k, e) in _open)
    {
      if (e.Carrier.Equals(carrier) && e.Product.Equals(product))
      {
        return k;
      }
    }

    return null;
  }

  private void TryOpen(
    EconomyWorld world,
    CampaignWorld.Ids ids,
    ActiveShipment ship,
    int day,
    SimulationDate date,
    MilestoneLog milestones)
  {
    if (_spotShipments.Contains(ship.Id.Value) || !_seenShipments.Add(ship.Id.Value) || _open.ContainsKey(ship.Id.Value))
    {
      return;
    }

    if (ship.Quantity.Value <= 0m)
    {
      return; // Empty reposition — no CCA escrow.
    }

    var entry = ids.Registry.TryGet(ship.FirmId);
    if (entry is null || !entry.OwnerMaster)
    {
      return;
    }

    var unit = UnitValue(ship.ProductId, ids);
    var key = StageKey(ship.FirmId, ship.ProductId);
    if (_stagedUnitPay.TryGetValue(key, out var staged) && staged > 0m)
    {
      unit = staged;
    }

    var principal = Money.From(Math.Max(40m, ship.Quantity.Value * unit));
    var issuerFee = Money.From(Math.Round(principal.Amount * 0.05m, 2, MidpointRounding.AwayFromZero));
    var buyer = PreferBuyer(ship.ProductId, ids);
    var total = Money.From(principal.Amount + issuerFee.Amount);

    if (!world.Ledgers.TryGetValue(buyer, out var buyerLedger)
        || !world.Ledgers.TryGetValue(ids.Station, out var station)
        || buyerLedger.Cash.Amount + 0.0001m < total.Amount)
    {
      _seenShipments.Remove(ship.Id.Value);
      return;
    }

    if (staged > 0m)
    {
      _stagedUnitPay.Remove(key);
    }

    // Buyer funds escrow; Station holds principal in cash and books issuer fee.
    buyerLedger.Post(AccountRole.TransportTollExpense, AccountRole.Cash, total, date, "CCA escrow hold");
    station.Post(AccountRole.Cash, AccountRole.Revenue, issuerFee, date, "CCA issuer fee 5%");
    station.Post(AccountRole.Cash, AccountRole.Revenue, principal, date, "CCA escrow custody");
    IssuerFeesTotal += issuerFee.Amount;
    _open[ship.Id.Value] = new OpenEscrow(
      ship.Id.Value, ship.FirmId, buyer, principal, issuerFee, ship.ProductId, day);
    var openDetail = $"open {entry.RegistryName} {principal.Amount:0} (+fee {issuerFee.Amount:0})";
    milestones.AddOnce(day, "escrow", openDetail);
    _pendingNotices.Add(new EscrowNotice(
      "open", entry.RegistryName, ship.FirmId, principal.Amount, openDetail, day));
  }

  private void Clawback(
    EconomyWorld world,
    CampaignWorld.Ids ids,
    Guid key,
    int day,
    SimulationDate date,
    MilestoneLog milestones)
  {
    if (!_open.TryGetValue(key, out var esc))
    {
      return;
    }

    Release(world, ids, key, esc, day, date, milestones, clawback: true);
  }

  private void Release(
    EconomyWorld world,
    CampaignWorld.Ids ids,
    Guid key,
    OpenEscrow esc,
    int day,
    SimulationDate date,
    MilestoneLog milestones,
    bool clawback)
  {
    if (!_open.Remove(key))
    {
      return;
    }

    if (!world.Ledgers.TryGetValue(ids.Station, out var station))
    {
      return;
    }

    if (clawback)
    {
      _workingAdvances.Remove(key);
      if (world.Ledgers.TryGetValue(esc.Buyer, out var buyer)
          && station.Cash.Amount + 0.0001m >= esc.Principal.Amount)
      {
        station.Post(AccountRole.WageExpense, AccountRole.Cash, esc.Principal, date, "CCA escrow clawback");
        buyer.Post(AccountRole.Cash, AccountRole.Revenue, esc.Principal, date, "CCA escrow clawback");
      }

      ClawedTotal += esc.Principal.Amount;
      var clawName = ids.Registry.TryGet(esc.Carrier)?.RegistryName ?? "tramp";
      if (ids.Registry.TryGet(esc.Carrier) is { } entry)
      {
        entry.LienPrincipal += Math.Round(esc.Principal.Amount * 0.15m, 2);
      }

      var clawDetail = $"clawback {esc.Principal.Amount:0} {clawName}";
      milestones.AddOnce(day, "escrow", clawDetail);
      _pendingNotices.Add(new EscrowNotice(
        "clawback", clawName, esc.Carrier, esc.Principal.Amount, clawDetail, day));
      return;
    }

    _workingAdvances.Remove(key, out var floated);
    var skim = Money.From(Math.Max(esc.Principal.Amount * 0.10m, 20m));
    var toCarrier = Money.From(Math.Max(0m, esc.Principal.Amount - skim.Amount - floated));
    if (toCarrier.Amount <= 0.0001m)
    {
      ContractorSkimTotal += skim.Amount;
      ReleasedTotal += 0m;
      var zeroName = ids.Registry.TryGet(esc.Carrier)?.RegistryName ?? "tramp";
      milestones.AddOnce(day, "escrow", $"release 0 (floated {floated:0}) {zeroName}");
      return;
    }

    if (station.Cash.Amount + 0.0001m < toCarrier.Amount)
    {
      // Keep advance book so a later day can finish payout.
      _workingAdvances[key] = floated;
      _open[key] = esc;
      return;
    }

    // Pay carrier (principal − skim − floats); skim remains Station revenue from custody.
    station.Post(AccountRole.WageExpense, AccountRole.Cash, toCarrier, date, "CCA escrow release");
    if (world.Ledgers.TryGetValue(esc.Carrier, out var carrier))
    {
      carrier.Post(AccountRole.Cash, AccountRole.Revenue, toCarrier, date, "CCA escrow payout");
    }

    ContractorSkimTotal += skim.Amount;
    ReleasedTotal += toCarrier.Amount;
    var releaseName = ids.Registry.TryGet(esc.Carrier)?.RegistryName ?? "tramp";
    var releaseDetail = $"release {toCarrier.Amount:0} skim {skim.Amount:0} {releaseName}";
    milestones.AddOnce(day, "escrow", releaseDetail);
    _pendingNotices.Add(new EscrowNotice(
      "release", releaseName, esc.Carrier, toCarrier.Amount, releaseDetail, day));
  }

  private static FirmId PreferBuyer(ProductId product, CampaignWorld.Ids ids)
  {
    if (product.Equals(ids.Goods) || product.Equals(ids.Fuel))
    {
      return ids.Station;
    }

    return ids.Industry;
  }

  private static string StageKey(FirmId carrier, ProductId product) =>
    $"{carrier.Value}|{product.Value}";

  private static decimal UnitValue(ProductId product, CampaignWorld.Ids ids)
  {
    if (product.Equals(ids.Ore)) return CampaignWorld.OreDelivered;
    if (product.Equals(ids.Parts)) return CampaignWorld.PartsDelivered;
    if (product.Equals(ids.Goods)) return CampaignWorld.GoodsDelivered;
    if (product.Equals(ids.Fuel)) return CampaignWorld.FuelUnitCost;
    return 8m;
  }
}
