using Novolis.Economy.Logistics;
using SinsOfACapitalismTycoon.Universe;

namespace SinsOfACapitalismTycoon.Unit;

public sealed class TrampContractBoardTests
{
  [Test]
  public async Task Deterministic_counts_include_zero_one_two_seven_and_twelve_plus()
  {
    var seen = new HashSet<int>();
    for (var day = 0; day < 80; day++)
    {
      seen.Add(TrampContractBoard.DeterministicCount(42, "sol", day));
      seen.Add(TrampContractBoard.DeterministicCount(1001, "capella", day));
      seen.Add(TrampContractBoard.DeterministicCount(7, "wolf-359", day));
    }

    await Assert.That(seen.Contains(0)).IsTrue();
    await Assert.That(seen.Contains(1)).IsTrue();
    await Assert.That(seen.Contains(2)).IsTrue();
    await Assert.That(seen.Contains(7)).IsTrue();
    await Assert.That(seen.Any(c => c >= 12)).IsTrue();
  }

  [Test]
  public async Task ForceCount_zero_and_twelve_are_exact_with_honest_zero_reasons()
  {
    var session = Open(42);
    await session.PulsePlayAsync(24);
    var zero = TrampContractBoard.Build(
      session.Sim, session.Ids, session.Player, session.CurrentSystemId, forceCount: 0);
    await Assert.That(zero.Count).IsEqualTo(0);
    await Assert.That(zero.ZeroReasons.Count).IsGreaterThan(0);
    await Assert.That(zero.Alternatives.Any(a => a.Contains("Depart empty", StringComparison.OrdinalIgnoreCase))).IsTrue();

    var twelve = TrampContractBoard.Build(
      session.Sim, session.Ids, session.Player, session.CurrentSystemId, forceCount: 12);
    await Assert.That(twelve.Count).IsEqualTo(12);
    await Assert.That(twelve.Offers.Select(o => o.Id).Distinct().Count()).IsEqualTo(12);
  }

  [Test]
  public async Task Seeds_42_and_1001_board_has_no_artificial_two_cap()
  {
    foreach (var seed in new ulong[] { 42, 1001 })
    {
      var session = Open(seed);
      await session.PulsePlayAsync(24);
      var bridge = session.CaptureBridge();
      var live = CaptainJobBoard.ListLiveFreight(
        session.Sim, session.Ids, TransitProfile.StandardCommercial, session.CurrentSystemId, take: 48);
      var (offers, spots) = BerthOfferBoard.Build(
        CaptainJobBoard.ListSpot(session.Sim, session.Ids, TransitProfile.StandardCommercial,
          session.CurrentSystemId, dockOnly: true, take: 48),
        live, dockBoardOnly: true);
      var locals = live.Count(j => j.AtOrigin);
      if (locals > 2)
        await Assert.That(spots.Count(s => s.AtOrigin)).IsGreaterThan(2);
      await Assert.That(offers.Count).IsLessThanOrEqualTo(BerthOfferBoard.MaxOffers);
      await Assert.That(bridge.SpotJobs.Count == 2 && locals > 2).IsFalse();
    }
  }

  [Test]
  public async Task Passenger_and_mixed_consume_shared_hold_bunks()
  {
    var session = Open(42);
    await session.PulsePlayAsync(24);
    var board = TrampContractBoard.Build(
      session.Sim, session.Ids, session.Player, session.CurrentSystemId, forceCount: 7);
    var mixed = board.Offers.FirstOrDefault(o => o.Kind == TrampContractKind.Mixed)
                ?? board.Offers.First(o => o.Kind == TrampContractKind.Passenger);
    var ok = session.Player.Passengers.TryBook(mixed, session.Sim.State.Clock.Date.DayIndex, out _);
    await Assert.That(ok).IsTrue();
    await Assert.That(session.Player.Passengers.BunksUsed).IsEqualTo(mixed.PassengerBunks);
    await Assert.That(session.Player.Passengers.BunksUsed + session.Player.Manifest.Used)
      .IsLessThanOrEqualTo(CampaignWorld.HullCargoCapacity);

    var left = session.Player.Passengers.DisembarkAt(
      mixed.DestSystemId, mixed.DeadlineDay, out var fare, out var compensation, out _);
    await Assert.That(left.Count).IsEqualTo(1);
    await Assert.That(fare).IsEqualTo(mixed.Payout);
    await Assert.That(compensation).IsEqualTo(0m);
    await Assert.That(session.Player.Passengers.BunksUsed).IsEqualTo(0);
  }

  [Test]
  public async Task Late_passenger_disembark_charges_compensation()
  {
    var manifest = new PassengerManifest();
    var offer = new TrampContractOffer(
      "late-1", TrampContractKind.Passenger, "Priority passenger", "Late party",
      "sol", "proxima-centauri", "Sol", "Proxima", 100m, 10m,
      0, 0, 0, 2, 2, 1, 48, DeadlineDay: 10, Priority: 3, Penalty: 25m,
      Summary: "test", BlockReason: "", Profile: TransitProfile.PriorityCommercial);
    await Assert.That(manifest.TryBook(offer, day: 1, out _)).IsTrue();
    manifest.DisembarkAt("proxima-centauri", day: 20, out var fare, out var compensation, out var hits);
    await Assert.That(fare).IsEqualTo(0m);
    await Assert.That(compensation).IsEqualTo(25m);
    await Assert.That(hits).IsEqualTo(1);
  }

  private static CampaignRunner.LiveSession Open(ulong seed) =>
    new(seed, 180 * 24, drama: true, playerControl: true, autopilot: false);
}
