using Novolis.Economy.Accounting;
using Novolis.Economy.Logistics;
using SinsOfACapitalismTycoon.Universe;

namespace SinsOfACapitalismTycoon.Unit;

public sealed class HaulStrategyTests
{
  [Test]
  public async Task Seed_1001_short_hop_pays_after_the_release()
  {
    var session = Open(drama: false);
    var bridge = session.CaptureBridge();
    var near = bridge.SpotJobs.Where(job => job.AtOrigin).OrderBy(job => job.Hours).First();
    await Assert.That(near.QuoteLine).Contains("You receive");
    await Assert.That(near.QuotedNet).IsGreaterThan(0m);

    var cashBefore = Cash(session);
    CaptainActions.TryAcceptSpot(session, near, continueSession: false);
    await session.PulsePlayAsync(1);
    CaptainActions.Apply(
      session,
      new PlayerOrder(PlayerOrderKind.DepartManifest),
      continueSession: false,
      "Depart");
    await session.PulsePlayAsync(1);
    var cashAtDepart = Cash(session);

    string note = "";
    for (var i = 0; i < 40 && !note.Contains("You received", StringComparison.Ordinal) && !note.Contains("has not paid", StringComparison.Ordinal); i++)
    {
      await session.PulsePlayAsync(24);
      note = session.CaptureBridge().ArrivalLine;
    }

    await Assert.That(note).Contains("You received");
    await Assert.That(note).Contains("Dock cut");
    await Assert.That(note).Contains("Cash on arrival");
    await Assert.That(Cash(session)).IsGreaterThan(cashAtDepart);
    await Assert.That(Cash(session)).IsGreaterThan(cashBefore);
  }

  [Test]
  public async Task Seed_1001_Proxima_and_Alpha_estimates_and_receipts_reconcile()
  {
    var session = Open(drama: true);
    await session.PulsePlayAsync(24);
    var proxima = await AssertCardAndReceipt(session, "Proxima Centauri");
    session.StepDay();
    await session.PulsePlayAsync(24);
    await Assert.That(session.CaptureBridge().ArrivalLine).Contains(proxima.ChangeText);
    await AssertCardAndReceipt(session, "Rigil Kentaurus (Alpha Centauri)");
  }

  [Test]
  public async Task Seed_1001_Wolf_charter_reconciles_and_negative_spot_routes_are_riskier()
  {
    var wolf = Open(drama: false);
    await wolf.PulsePlayAsync(24);
    await AssertCardAndReceipt(wolf, "Wolf 359");
    await Assert.That(new HaulQuote.CashResult(100m, -0.01m).RiskLabel(0m)).IsEqualTo("Riskier");
  }

  private static async Task<HaulQuote.CashResult> AssertCardAndReceipt(
    CampaignRunner.LiveSession session, string destination)
  {
    var job = session.CaptureBridge().SpotJobs.First(spot => spot.AtOrigin && spot.DestName == destination);
    var quote = new HaulQuote.CashResult(session.Player.QuoteCash, job.QuotedNet);
    CaptainActions.TryAcceptSpot(session, job, continueSession: false);
    await session.PulsePlayAsync(24);
    CaptainActions.Apply(session, new PlayerOrder(PlayerOrderKind.DepartManifest), continueSession: false, "Depart");
    string note = "";
    for (var i = 0; i < 40; i++)
    {
      await session.PulsePlayAsync(24);
      var bridge = session.CaptureBridge();
      if (bridge.CurrentSystemName != destination || !bridge.ArrivalLine.Contains("Cash change", StringComparison.Ordinal))
        continue;
      note = bridge.ArrivalLine;
      break;
    }

    Console.WriteLine($"{destination}: quote {quote.Before} + {quote.Change} = {quote.Arrival}; bank {Cash(session)}; {note}");
    var actual = new HaulQuote.CashResult(quote.Before, Cash(session) - quote.Before);
    await Assert.That(note).Contains($"{actual.ArrivalText}.");
    await Assert.That(note).Contains($"{actual.ChangeText}.");
    // At sub-day ports the number of standing charges depends on the dispatch
    // and unload tick. A planned cash estimate must not replace the bank result.
    await Assert.That(Math.Abs(actual.Change - quote.Change)).IsLessThan(24m);
    return actual;
  }

  [Test]
  public async Task Seed_1001_long_hop_pays_more_and_names_the_extra_cost()
  {
    var session = Open(drama: false);
    var jobs = session.CaptureBridge().SpotJobs.Where(job => job.AtOrigin).OrderBy(job => job.Hours).ToList();
    await Assert.That(jobs.Count).IsGreaterThanOrEqualTo(2);
    var near = jobs[0];
    var far = jobs[^1];
    await Assert.That(far.Hours).IsGreaterThan(near.Hours);
    await Assert.That(far.ContractPay).IsGreaterThan(near.ContractPay);
    await Assert.That(far.QuoteLine).Contains("Fuel");
    await Assert.That(far.QuotedNet).IsLessThan(near.QuotedNet);
    await Assert.That(session.CaptureBridge().CoachLine).Contains("Take");
  }

  [Test]
  public async Task Dock_fuel_levy_is_paid_on_depart_and_cleared_by_waiting()
  {
    var paying = Open(drama: true);
    await paying.PulsePlayAsync(24);
    ArmLevy(paying);
    paying.SetClock(DecisionAttention.HardPause);
    var actions = new CaptainBridgeService(paying);
    await Assert.That(actions.Actions().Actions.Single(action => action.Id == "depart").Enabled).IsTrue();
    var before = Cash(paying);
    var payDay = paying.Sim.State.Clock.Date.DayIndex;
    CaptainActions.Apply(paying, new PlayerOrder(PlayerOrderKind.DepartManifest), continueSession: false, "Depart");
    await paying.PulsePlayAsync(1);
    var afterPay = paying.CaptureBridge();
    var paid = $"Leave today · paid the levy 40. Cash {HaulQuote.Credits(before)} → {HaulQuote.Credits(before - HaulQuote.LevyCash)}.";
    await Assert.That(paying.Player.Levy).IsEqualTo(LevyState.Paid);
    await Assert.That(paying.Player.LevyNote).IsEqualTo(paid);
    await Assert.That(afterPay.DecisionLine).Contains(paid);
    await Assert.That(afterPay.DecisionLine).DoesNotContain("Waited a day");
    var debit = paying.Sim.State.World.Ledgers[paying.Ids.Carrier].Entries
      .Single(entry => entry.Memo == "dock fuel levy" && entry.Side == LedgerSide.Credit);
    await Assert.That(debit.Amount.Amount).IsEqualTo(HaulQuote.LevyCash);
    await Assert.That(Cash(paying)).IsEqualTo(before - HaulQuote.LevyCash);
    await Assert.That(afterPay.Day).IsEqualTo(payDay);
    await Assert.That(HaulQuote.LevyOutcome(paying.Player, paying.CurrentSystemId, payDay + 1)).IsEqualTo("");
    await Assert.That(afterPay.DockedIdle && !afterPay.Complete && paying.NeedsPlayerDecision()).IsTrue();
    await Assert.That(afterPay.ManifestUsed).IsEqualTo(0m);
    await Assert.That(actions.Actions().Actions.Single(action => action.Id == "acceptSpot").Enabled).IsTrue();

    var waiting = Open(drama: true);
    ArmLevy(waiting);
    var day = waiting.Sim.State.Clock.Date.DayIndex;
    await waiting.PulsePlayAsync(24);
    await Assert.That(waiting.Sim.State.Clock.Date.DayIndex).IsEqualTo(day);
    await Assert.That(waiting.Player.Levy).IsEqualTo(LevyState.Due);
    await Assert.That(waiting.Ids.BidShift).IsNull();
    waiting.StepDay();
    await waiting.PulsePlayAsync(24);
    var afterWait = waiting.CaptureBridge();
    await Assert.That(waiting.Sim.State.Clock.Date.DayIndex).IsEqualTo(day + 1);
    await Assert.That(waiting.Player.Levy).IsEqualTo(LevyState.Cleared);
    await Assert.That(waiting.Player.LevyNote).IsEqualTo("Waited a day. The levy is cleared.");
    await Assert.That(afterWait.DecisionLine).Contains("Waited a day. The levy is cleared.");
    await Assert.That(afterWait.DecisionLine).DoesNotContain("paid the levy");
    await Assert.That(HaulQuote.LevyOutcome(waiting.Player, waiting.CurrentSystemId, day + 2)).IsEqualTo("");
    await Assert.That(afterWait.DockedIdle && !afterWait.Complete && waiting.NeedsPlayerDecision()).IsTrue();
    await Assert.That(waiting.Ids.BidShift).IsNotNull();
  }

  [Test]
  public async Task Seed_1001_two_payable_releases_put_capital_on_the_board()
  {
    var session = Open(drama: true);
    var first = session.CaptureBridge().SpotJobs.Where(job => job.AtOrigin && job.QuotedNet > 0m)
      .OrderBy(job => job.Hours).First();
    CaptainActions.TryAcceptSpot(session, first, continueSession: false);
    await session.PulsePlayAsync(1);
    CaptainActions.Apply(session, new PlayerOrder(PlayerOrderKind.DepartManifest), continueSession: false, "Depart");

    string firstNote = "";
    for (var i = 0; i < 40 && !firstNote.Contains("You received", StringComparison.Ordinal) && !firstNote.Contains("has not paid", StringComparison.Ordinal); i++)
    {
      await session.PulsePlayAsync(24);
      firstNote = session.CaptureBridge().ArrivalLine;
    }

    await Assert.That(firstNote).Contains("You received");
    var standingAfterFirst = session.CaptureBridge().StandingHint;
    await Assert.That(standingAfterFirst).DoesNotContain("Parts contracts are posted");

    if (session.Player.Levy == LevyState.Due)
    {
      var levyDay = session.Sim.State.Clock.Date.DayIndex;
      session.StepDay();
      await session.PulsePlayAsync(24);
      await Assert.That(session.Sim.State.Clock.Date.DayIndex).IsEqualTo(levyDay + 1);
      await Assert.That(session.Player.Levy).IsEqualTo(LevyState.Cleared);
    }

    var second = session.CaptureBridge().SpotJobs
      .Where(job => job.AtOrigin && job.QuotedNet > 0m)
      .OrderBy(job => job.Hours)
      .First();
    CaptainActions.TryAcceptSpot(session, second, continueSession: false);
    await session.PulsePlayAsync(1);
    CaptainActions.Apply(session, new PlayerOrder(PlayerOrderKind.DepartManifest), continueSession: false, "Depart");

    string secondNote = firstNote;
    for (var i = 0; i < 40 && (secondNote.Equals(firstNote, StringComparison.Ordinal) || (!secondNote.Contains("You received", StringComparison.Ordinal) && !secondNote.Contains("has not paid", StringComparison.Ordinal))); i++)
    {
      await session.PulsePlayAsync(24);
      secondNote = session.CaptureBridge().ArrivalLine;
    }

    await Assert.That(secondNote).Contains("You received");
    await Assert.That(secondNote).DoesNotContain("has not paid");
    var board = session.CaptureBridge();
    await Assert.That(board.StandingHint).Contains("Parts contracts are posted");
    var parts = board.SpotJobs.First(job =>
      job.AtOrigin && job.SkuLabel.Equals("Capital", StringComparison.OrdinalIgnoreCase));
    var principal = session.Ids.Registry.TryGet(session.Ids.Carrier)!.LienPrincipal;
    await Assert.That(parts.QuotedLien).IsEqualTo(
      HaulQuote.ForecastLien(principal, session.Sim.State.Clock.Date.DayIndex, parts.Hours));
    await Assert.That(HaulQuote.ForecastLien(principal, CampaignWorld.LienServiceGraceDays, parts.Hours))
      .IsGreaterThan(0m);
  }

  [Test]
  public async Task Two_clean_paydays_put_capital_on_the_board()
  {
    var before = Open(drama: false);
    await Assert.That(before.CaptureBridge().SpotJobs.Any(job =>
      job.AtOrigin && job.SkuLabel.Equals("Capital", StringComparison.OrdinalIgnoreCase))).IsFalse();

    var session = Open(drama: false);
    session.Ids.Reputation.Bump(session.Ids.Carrier, HaulQuote.PaydayBump, "clean-payday");
    session.Ids.Reputation.Bump(session.Ids.Carrier, HaulQuote.PaydayBump, "clean-payday");
    var bridge = session.CaptureBridge();
    await Assert.That(bridge.StandingHint).Contains("Parts");
    await Assert.That(bridge.SpotJobs.Any(job =>
      job.AtOrigin && job.SkuLabel.Equals("Capital", StringComparison.OrdinalIgnoreCase))).IsTrue();
    await Assert.That(bridge.SpotJobs.Any(job =>
      job.AtOrigin && job.SkuLabel.Equals("Raw", StringComparison.OrdinalIgnoreCase))).IsTrue();
  }

  private static CampaignRunner.LiveSession Open(bool drama) =>
    new(
      seed: 1001,
      hours: 40L * 24,
      drama: drama,
      playerControl: true,
      autopilot: false,
      localBoard: true);

  private static void ArmLevy(CampaignRunner.LiveSession session)
  {
    var here = session.CurrentSystemId;
    session.Player.HomeSystemId = "not-home";
    session.Player.Drama = true;
    session.Player.Levy = LevyState.Due;
    session.Player.LevyDay = session.Sim.State.Clock.Date.DayIndex;
    session.Player.LevySystemId = here;
  }

  private static decimal Cash(CampaignRunner.LiveSession session) =>
    session.Sim.State.World.Ledgers.TryGetValue(session.Ids.Carrier, out var led)
      ? led.Cash.Amount
      : 0m;
}
