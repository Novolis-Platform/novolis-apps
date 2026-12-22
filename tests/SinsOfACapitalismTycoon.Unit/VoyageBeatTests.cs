using Novolis.Economy.Logistics;
using SinsOfACapitalismTycoon.Universe;

namespace SinsOfACapitalismTycoon.Unit;

public sealed class VoyageBeatTests
{
  [Test]
  public async Task NeedsVoyageBeat_true_while_empty_hop_in_transit()
  {
    var session = Open(42);
    session.SetClock(DecisionAttention.HardPause);
    session.PauseMode = CaptainPauseMode.UntilDecision;
    await session.PulsePlayAsync(24);

    var bridge = session.CaptureBridge();
    await Assert.That(bridge.DockedIdle).IsTrue()
      .Because($"decision={session.Agents.CarrierPulse.LastDecision}");
    await Assert.That(session.NeedsPlayerDecision()).IsTrue();
    await Assert.That(session.NeedsVoyageBeat()).IsFalse();

    var cash = session.Sim.State.World.Ledgers[session.Ids.Carrier].Cash.Amount;
    var cards = NeighborhoodRouteBoard.ListFrom(
      session.Sim, session.Ids, session.CurrentSystemId, cash, manifestUsed: 0m, take: 24);
    var dest = cards
      .Where(c => c.CanDepartEmpty && c.TransitHours >= 48)
      .OrderByDescending(c => c.TransitHours)
      .FirstOrDefault()
      ?? cards.First(c => c.CanDepartEmpty);

    session.Player.TravelTargetSystemId = dest.SystemId;
    session.Player.Orders.Enqueue(new PlayerOrder(
      PlayerOrderKind.TravelTo, DestSystemId: dest.SystemId, Profile: TransitProfile.StandardCommercial));

    // Drain the travel order into a pending reposition / underway shipment without RunAsync.
    for (var i = 0; i < 48 && !session.NeedsVoyageBeat() && !session.CaptureBridge().Underway; i++)
      await session.PulsePlayAsync(1);

    await Assert.That(session.NeedsVoyageBeat() || session.CaptureBridge().Underway).IsTrue()
      .Because($"decision={session.Agents.CarrierPulse.LastDecision}; orders={session.Player.Orders.Count}");

    var mid = session.CaptureBridge();
    await Assert.That(mid.CurrentSystemId.Equals(dest.SystemId, StringComparison.OrdinalIgnoreCase)).IsFalse()
      .Because($"teleported to {mid.CurrentSystemId} on first drain; transitHours={dest.TransitHours}");

    // HardPause gate formula used by RunAsync — voyage beat must hold Continue.
    var shouldWait = session.Player.Attention == DecisionAttention.HardPause
                     && (session.NeedsPlayerDecision() || session.NeedsVoyageBeat());
    await Assert.That(shouldWait).IsTrue();

    // Explicit Arrive skips mid-hop gates until dock decision.
    session.Player.VoyageFastForward = true;
    await Assert.That(session.NeedsVoyageBeat()).IsFalse();
    var budgetHours = checked((int)Math.Min(dest.TransitHours + 72, 24 * 40));
    await session.PulsePlayAsync(Math.Max(24, budgetHours));

    var arrived = session.CaptureBridge();
    await Assert.That(arrived.DockedIdle).IsTrue()
      .Because($"decision={session.Agents.CarrierPulse.LastDecision}; hours={budgetHours}");
    await Assert.That(
        arrived.CurrentSystemId.Equals(dest.SystemId, StringComparison.OrdinalIgnoreCase)).IsTrue()
      .Because($"expected {dest.SystemId}, got {arrived.CurrentSystemId} ({arrived.CurrentSystemName})");
  }

  [Test]
  public async Task Queued_deadhead_without_continue_does_not_leave_dock()
  {
    var session = Open(42);
    session.SetClock(DecisionAttention.HardPause);
    await session.PulsePlayAsync(24);
    var bridge = session.CaptureBridge();
    await Assert.That(bridge.DockedIdle).IsTrue()
      .Because(session.Agents.CarrierPulse.LastDecision);

    var cash = session.Sim.State.World.Ledgers[session.Ids.Carrier].Cash.Amount;
    var dest = NeighborhoodRouteBoard.ListFrom(
        session.Sim, session.Ids, session.CurrentSystemId, cash)
      .First(c => c.CanDepartEmpty);
    var before = session.CurrentSystemId;
    session.Player.TravelTargetSystemId = dest.SystemId;
    session.Player.Orders.Enqueue(new PlayerOrder(
      PlayerOrderKind.TravelTo, DestSystemId: dest.SystemId, Profile: TransitProfile.StandardCommercial));
    await Assert.That(session.Player.Orders.Count).IsGreaterThan(0);
    await Assert.That(session.CurrentSystemId).IsEqualTo(before);
    var after = session.CaptureBridge();
    await Assert.That(after.Underway).IsFalse();
    await Assert.That(after.DockedIdle).IsTrue();
  }

  private static CampaignRunner.LiveSession Open(ulong seed) =>
    new(seed, 180 * 24, drama: true, playerControl: true, autopilot: false);
}
