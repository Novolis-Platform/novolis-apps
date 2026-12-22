using Novolis.Economy.Logistics;
using SinsOfACapitalismTycoon.Universe;

namespace SinsOfACapitalismTycoon.Unit;

public sealed class NeighborhoodRouteBoardTests
{
  [Test]
  public async Task Free_zero_contract_routes_use_Calypso_FTL_timing()
  {
    var session = Open(42);
    await session.PulsePlayAsync(24);
    var cash = session.Sim.State.World.Ledgers[session.Ids.Carrier].Cash.Amount;
    var cards = NeighborhoodRouteBoard.ListFrom(
      session.Sim, session.Ids, session.CurrentSystemId, cash, manifestUsed: 0m, take: 16);
    await Assert.That(cards.Count).IsGreaterThan(0);
    var reachable = cards.Where(c => c.Reachable).ToArray();
    await Assert.That(reachable.Length).IsGreaterThan(0);
    foreach (var card in reachable)
    {
      await Assert.That(card.Timing).IsNotNull();
      await Assert.That(card.TransitHours).IsGreaterThan(0);
      await Assert.That(card.TimingSummary).Contains("ly");
      await Assert.That(card.Calculation).Contains("h/ly");
    }

    await Assert.That(cards.Any(c => c.CanDepartEmpty)).IsTrue();
  }

  [Test]
  public async Task Empty_travel_order_leaves_with_zero_contracts()
  {
    var session = Open(42);
    session.SetClock(DecisionAttention.HardPause);
    await session.PulsePlayAsync(24);
    var bridge = session.CaptureBridge();
    await Assert.That(bridge.DockedIdle).IsTrue();
    await Assert.That(session.Player.Manifest.Used).IsEqualTo(0m);
    var cards = NeighborhoodRouteBoard.ListFrom(
      session.Sim, session.Ids, session.CurrentSystemId,
      session.Sim.State.World.Ledgers[session.Ids.Carrier].Cash.Amount);
    var dest = cards.First(c => c.CanDepartEmpty && c.Timing is { Baseline.HopCount: 1 });
    session.Player.TravelTargetSystemId = dest.SystemId;
    session.Player.Orders.Enqueue(new PlayerOrder(
      PlayerOrderKind.TravelTo, DestSystemId: dest.SystemId, Profile: TransitProfile.StandardCommercial));
    await session.PulsePlayAsync(1);
    await Assert.That(session.Player.TravelTargetSystemId).IsEqualTo(dest.SystemId);
    await Assert.That(session.Player.Manifest.Used).IsEqualTo(0m);
    var decision = session.Agents.CarrierPulse.LastDecision;
    var accepted = decision.Contains("travel", StringComparison.OrdinalIgnoreCase)
                   || decision.Contains("bunker", StringComparison.OrdinalIgnoreCase)
                   || decision.Contains("reposition", StringComparison.OrdinalIgnoreCase)
                   || session.Player.LastAction is { Ok: true };
    await Assert.That(accepted).IsTrue().Because($"decision={decision}; last={session.Player.LastAction?.Message}");
  }

  [Test]
  public async Task After_cost_ranking_exposes_blocked_reasons()
  {
    var session = Open(1001);
    await session.PulsePlayAsync(24);
    var cards = NeighborhoodRouteBoard.ListFrom(
      session.Sim, session.Ids, session.CurrentSystemId, cash: 50m, take: 20);
    await Assert.That(cards.Any(c => !c.Affordable || !string.IsNullOrEmpty(c.BlockReason))).IsTrue();
  }

  private static CampaignRunner.LiveSession Open(ulong seed) =>
    new(seed, 180 * 24, drama: true, playerControl: true, autopilot: false);
}
