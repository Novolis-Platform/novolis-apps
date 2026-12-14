using Novolis.Economy.Logistics;
using SinsOfACapitalismTycoon.Universe;

namespace SinsOfACapitalismTycoon.Unit;

public sealed class OpeningCharterTests
{
  [Test]
  public async Task Seed_1001_opens_on_a_paying_dock_load()
  {
    var session = new CampaignRunner.LiveSession(
      seed: 1001,
      hours: 40L * 24,
      drama: false,
      playerControl: true,
      autopilot: false,
      localBoard: true);
    session.Player.Attention = DecisionAttention.HardPause;
    session.PauseMode = CaptainPauseMode.UntilDecision;
    session.Player.DockBoardOnly = true;

    var bridge = session.CaptureBridge();
    await Assert.That(bridge.SpotJobs.Count).IsGreaterThan(0);
    await Assert.That(bridge.SpotJobs[0].AtOrigin).IsTrue();
    await Assert.That(bridge.SpotJobs[0].Margin).IsGreaterThan(0m);
    await Assert.That(bridge.CoachLine).Contains("Take");
    await Assert.That(bridge.CoachLine).DoesNotContain("Accept (Δ-");
    if (bridge.SuggestedTravelSystemId is { } suggested)
    {
      var rumor = bridge.SpotJobs.First(job =>
        job.OriginSystemId.Equals(suggested, StringComparison.OrdinalIgnoreCase));
      await Assert.That(rumor.Margin).IsGreaterThan(0m);
    }

    await Assert.That(bridge.SpotJobs.Count).IsGreaterThanOrEqualTo(2);
    var namesTheOther = bridge.CoachLine.Contains("Other choice", StringComparison.Ordinal)
                        || bridge.CoachLine.Contains("Ignore", StringComparison.Ordinal);
    await Assert.That(namesTheOther).IsTrue();
  }

  [Test]
  public async Task Seed_1001_depart_lifts_the_dock_pile_and_sails()
  {
    var session = new CampaignRunner.LiveSession(
      seed: 1001,
      hours: 40L * 24,
      drama: false,
      playerControl: true,
      autopilot: false,
      localBoard: true);
    var bridge = session.CaptureBridge();
    var job = bridge.SpotJobs.First(spot => spot.AtOrigin && spot.Margin > 0m);
    CaptainActions.TryAcceptSpot(session, job, continueSession: false);
    await session.PulsePlayAsync(1);
    await Assert.That(session.Player.Manifest.Used).IsGreaterThanOrEqualTo(1m);

    CaptainActions.Apply(
      session,
      new PlayerOrder(PlayerOrderKind.DepartManifest),
      continueSession: false,
      "Depart");
    await session.PulsePlayAsync(3);

    await Assert.That(session.Player.Manifest.Used).IsEqualTo(0m);
    var world = session.Sim.State.World;
    var sailing = world.Shipments.Any(s =>
                    !s.IsLegacy
                    && s.FirmId.Equals(session.Ids.Carrier)
                    && s.Status == ShipmentStatus.InTransit)
                  || world.PendingPlanShipments.Any(p => p.FirmId.Equals(session.Ids.Carrier));
    await Assert.That(sailing).IsTrue();
    await Assert.That(session.Agents.CarrierPulse.LastDecision.StartsWith("lifting", StringComparison.Ordinal)).IsFalse();
  }

  [Test]
  public async Task Coach_never_tells_you_to_accept_a_loss()
  {
    var loss = Spot("sol", "ez-aquarii", "Sol", "EZ Aquarii", margin: -54m, atOrigin: true);
    var worse = Spot("sol", "dx-cancri", "Sol", "DX Cancri", margin: -90m, atOrigin: true);
    var line = CaptainCoach.DescribeLocal(
      [
        new BerthOffer(BerthOfferKind.Local, "loss", "None", "", "", loss, 0),
        new BerthOffer(BerthOfferKind.Local, "worse", "None", "", "", worse, 1),
      ],
      loss,
      "None");

    await Assert.That(line).Contains("loses money");
    await Assert.That(line).DoesNotContain("Accept");
  }

  [Test]
  public async Task Coach_names_the_paying_load_and_the_losing_alternative()
  {
    var pay = Spot("sol", "proxima", "Sol", "Proxima", margin: 28m, atOrigin: true, pay: 40m);
    var trap = Spot("ez-aquarii", "sol", "EZ Aquarii", "Sol", margin: -83m, atOrigin: false);
    var line = CaptainCoach.DescribeLocal(
      [
        new BerthOffer(BerthOfferKind.Local, "pay", "Fat", "", "", pay, 0),
        new BerthOffer(BerthOfferKind.Rumor, "trap", "None", "", "", trap, 1),
      ],
      pay,
      "Fat");

    await Assert.That(line).Contains("Take");
    await Assert.That(line).Contains("loses money");
    await Assert.That(line).Contains("EZ Aquarii");
  }

  private static CaptainJobBoard.SpotCandidate Spot(
    string originId,
    string destId,
    string originName,
    string destName,
    decimal margin,
    bool atOrigin,
    decimal pay = 10m) =>
    new(
      $"{originName}→{destName}",
      originId,
      destId,
      originName,
      destName,
      "Raw",
      Quantity: 4m,
      LiftLimit: 2m,
      DestBid: pay / 4m,
      margin,
      TransitProfile.SlowEconomic,
      "test",
      atOrigin,
      atOrigin ? "AT DOCK" : "steam risk");
}
