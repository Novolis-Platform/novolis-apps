using Novolis.Economy;

namespace SinsOfACapitalismTycoon.Universe;

/// <summary>
/// Ranked next-act hint for the captain bridge — why standing hurts and what to do now.
/// Does not change economy rules; copy only.
/// </summary>
internal static class CaptainCoach
{
  public const string Prefix = "NEXT:";

  public sealed record Advice(string CoachLine, string SoftFailEnrichment);

  public static Advice For(CampaignRunner.LiveSession session)
  {
    var sim = session.Sim;
    var ids = session.Ids;
    var player = session.Player;
    var entry = ids.Registry.TryGet(ids.Carrier);
    var cash = sim.State.World.Ledgers.TryGetValue(ids.Carrier, out var led)
      ? led.Cash.Amount
      : 0m;
    var listPremium = entry is null ? 0m : ids.Registry.QuotePremiumDue(entry);
    var operating = InsurancePulse.IsOperating(sim.State.World, ids.Carrier);
    var premium = operating
      ? listPremium
      : listPremium * CampaignWorld.IdleStandingPremiumFactor;
    var payable = entry?.PremiumPayable ?? 0m;
    var canOperate = entry?.CanOperate == true;
    var cause = GroundingCause(entry);
    var recovery = RecoveryCta(entry, cash, premium, payable, ids, operating);

    var soft = "";
    if (player.SoftFailRaised || player.SoftFailGroundedDays > 0)
    {
      var head = player.SoftFailRaised
        ? $"SOFT FAIL — grounded {player.SoftFailGroundedDays}d"
        : $"grounded streak {player.SoftFailGroundedDays}d";
      soft = string.IsNullOrEmpty(cause)
        ? $"{head} · {recovery}"
        : $"{head} · {cause} · {recovery}";
    }

    if (!canOperate)
    {
      return new Advice($"{Prefix} {cause} — {recovery}", soft);
    }

    if (player.Opportunities?.ActiveStandbyTramp?.Equals(ids.Carrier) == true)
    {
      return new Advice(
        $"{Prefix} Standby is open — Take standby or Refuse. Refusing does not change the daily cost.",
        soft);
    }

    if (player.Levy == LevyState.Due
        && player.LevySystemId is not null
        && player.LevySystemId.Equals(session.CurrentSystemId, StringComparison.OrdinalIgnoreCase))
    {
      return new Advice(
        $"{Prefix} Leave today · pay {HaulQuote.LevyCash:0}. Wait a day · free. Next Ore contract may move by {HaulQuote.BidStep * OpeningCharter.LotSize:0} credits.",
        soft);
    }

    if (player.Manifest.Used >= 1m)
    {
      var lot = player.Manifest.Lots.FirstOrDefault();
      var escrowHint = player.Manifest.Lots.Sum(l => l.DestBid * l.Quantity);
      var receive = HaulQuote.Credits(HaulQuote.Payday(escrowHint));
      var fuel = HaulQuote.Credits(player.OpenVoyage?.Bunker ?? 0m);
      var dest = lot?.DestSystemId ?? "the next dock";
      return new Advice(
        escrowHint > 0.5m
          ? $"{Prefix} Leave for {dest} · Fuel {fuel}. You receive {receive} if the buyer pays."
          : $"{Prefix} Leave for {dest} · Fuel {fuel}.",
        soft);
    }

    var hub = session.CurrentSystemId;
    var board = CaptainJobBoard.ListSpot(
      sim, ids, player.DefaultProfile, hub, dockOnly: player.DockBoardOnly, mesh: ids.Mesh);
    var live = CaptainJobBoard.ListLiveFreight(sim, ids, player.DefaultProfile, hub, take: 24);
    var (offers, _) = BerthOfferBoard.Build(board, live, dockBoardOnly: player.DockBoardOnly);
    var top = offers.FirstOrDefault();
    if (top is { Kind: BerthOfferKind.Local, Spot: { } local })
    {
      return new Advice($"{Prefix} {DescribeLocal(offers, local, top.Band)}", soft);
    }

    if (top is { Kind: BerthOfferKind.Rumor, Spot: { } rumor })
    {
      var time = BerthOfferBoard.TimeValueHint(rumor.Profile, rumor.DistanceHint);
      if (rumor.Margin < 0m)
      {
        return new Advice(
          $"{Prefix} No freight at this dock. {CargoName(rumor.SkuLabel)} at {rumor.OriginName} loses money. Wait, or fly there only if you mean to take the loss.",
          soft);
      }

      return new Advice(
        $"{Prefix} No freight at this dock. Fly empty → {rumor.OriginName} · {time}",
        soft);
    }

    if (top is { Kind: BerthOfferKind.Wait })
    {
      var waitDays = top.WaitDaysHint ?? 2;
      var burn = premium * waitDays;
      var runway = premium > 0.05m ? cash / premium : 0m;
      return new Advice(
        $"{Prefix} Wait about {waitDays} days. Daily cost about {HaulQuote.Credits(burn)}. About {runway:0} days of cash left.",
        soft);
    }

    if (entry is { OverhaulDue: true } or { BurnedOut: true }
        || (entry is { LifeFraction: >= 0.72m }
            && cash >= ids.Registry.QuoteElectiveOverhaul(entry) + 40m))
    {
      return new Advice($"{Prefix} Drive pressure — {recovery}", soft);
    }

    return new Advice($"{Prefix} Scan the dock board. Wait if the offers are thin", soft);
  }

  /// <summary>
  /// Player sentence for the top local load. A negative margin is never phrased as Accept.
  /// </summary>
  internal static string DescribeLocal(
    IReadOnlyList<BerthOffer> offers,
    CaptainJobBoard.SpotCandidate local,
    string band)
  {
    var time = BerthOfferBoard.TimeValueHint(local.Profile, local.DistanceHint);
    var other = offers.Skip(1).Select(o => o.Spot).FirstOrDefault();
    _ = band;
    _ = time;
    if (local.QuotedNet < 0m || local.Margin < 0m)
    {
      var better = other is { QuotedNet: > 0m }
        ? $" A paying load is {CargoName(other.SkuLabel)} → {other.DestName}. {QuoteBit(other)}."
        : " Wait a day, or leave it. Do not take a loss just to leave the dock.";
      return $"{CargoName(local.SkuLabel)} → {local.DestName} loses money. {QuoteBit(local)}.{better}";
    }

    var choice = other switch
    {
      { Hours: > 0, QuotedNet: < 0m } =>
        $" Other choice → {other.DestName} ({QuoteBit(other)}) — that quote loses money.",
      { QuotedNet: > 0m } or { Margin: > 0m } =>
        $" Other choice → {other.DestName} ({QuoteBit(other)}).",
      { AtOrigin: false, Margin: < 0m } =>
        $" Ignore the rumor at {other.OriginName} — that quote loses money.",
      { Margin: < 0m } =>
        $" Ignore {CargoName(other.SkuLabel)} → {other.DestName} — that quote loses money.",
      _ => "",
    };
    var moved = local.BidMoved || other is { BidMoved: true }
      ? " Next Ore contract moved after the levy."
      : "";
    var wear = local.SkuLabel.Equals("Capital", StringComparison.OrdinalIgnoreCase)
      ? " Drive drops on this Parts run. Overhaul is a choice after 72%."
      : "";
    return $"Take {CargoName(local.SkuLabel)} → {local.DestName}. {QuoteBit(local)}.{wear}{choice}{moved}";
  }

  private static string CargoName(string sku) =>
    sku.Equals("Raw", StringComparison.OrdinalIgnoreCase) ? "Ore"
    : sku.Equals("Capital", StringComparison.OrdinalIgnoreCase) ? "Parts"
    : sku;

  private static string QuoteBit(CaptainJobBoard.SpotCandidate spot)
  {
    var receive = HaulQuote.Credits(HaulQuote.Payday(spot.ContractPay));
    var result = new HaulQuote.CashResult(0m, spot.QuotedNet);
    var days = spot.Hours > 0 ? $"{HaulQuote.Days(spot.Hours)} days · " : "";
    return $"{days}You receive {receive} · {result.ChangeText}";
  }

  public static string GroundingCause(ShipRegistryEntry? entry)
  {
    if (entry is null)
    {
      return "registry unknown";
    }

    if (entry.BurnedOut)
    {
      return "burned-out";
    }

    if (entry.Suspended)
    {
      return "suspended";
    }

    if (!entry.Insured)
    {
      return "uninsured";
    }

    if (entry.PremiumArrearsDays > 0)
    {
      return $"arrears {entry.PremiumArrearsDays}d";
    }

    if (entry.OverhaulDue)
    {
      return "overhaul-due";
    }

    if (!entry.CanOperate)
    {
      return entry.StandingLabel;
    }

    return entry.StandingLabel;
  }

  private static string RecoveryCta(
    ShipRegistryEntry? entry,
    decimal cash,
    decimal premium,
    decimal payable,
    CampaignWorld.Ids ids,
    bool operating)
  {
    if (entry is null)
    {
      return "check Registry";
    }

    if (entry.BurnedOut || entry.OverhaulDue)
    {
      var bill = entry.BurnedOut
        ? ids.Registry.QuoteBurnoutOverhaul(entry)
        : ids.Registry.QuoteElectiveOverhaul(entry);
      return cash >= bill + 40m
        ? "Request overhaul"
        : $"overhaul needs ~{bill + 40m:0} cash (have {cash:0})";
    }

    var rateHint = operating ? $"{premium:0.#}/d" : $"{premium:0.#}/d idle";
    if (!entry.Insured || entry.PremiumArrearsDays > 0 || entry.Suspended || payable > 0.0001m)
    {
      var need = Math.Max(payable, premium);
      return cash + 0.0001m >= need
        ? $"Settle the daily cost (due {payable:0} · accrues {rateHint})"
        : $"Daily cost due {payable:0} · accrues {rateHint} — cash short ({cash:0})";
    }

    return $"Daily cost accrues {rateHint} (settle when due)";
  }
}
