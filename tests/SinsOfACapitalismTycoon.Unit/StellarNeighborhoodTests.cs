using Novolis.Apps.Shared;
using Novolis.Astro.Abstractions;
using Novolis.Astro.Catalog.Data;
using Novolis.Economy;
using Novolis.Economy.Logistics;
using SinsOfACapitalismTycoon.Universe;

namespace SinsOfACapitalismTycoon.Unit;

public sealed class StellarNeighborhoodTests
{
  [Test]
  public async Task Campaign_records_and_edges_are_a_projection_of_the_Cartography_pack()
  {
    var session = Open(42);
    var network = session.Ids.Bridge;
    var source = CatalogPacks.HygFull150pc.ToDictionary(star => star.Id.Value);
    await Assert.That(network.Hubs.Count).IsGreaterThan(60);
    foreach (var hub in network.Hubs)
    {
      var star = source[hub.Star.Id.Value];
      await Assert.That(hub.Star.Coords).IsEqualTo(star.Coords);
      await Assert.That(hub.Star.Name).IsEqualTo(star.Name);
      var edges = network.Graph.Adjacency[hub.SystemId];
      var expected = network.Hubs.Where(next => next != hub)
        .Select(next => (next.SystemId, Distance: StarCoords.Distance(star.Coords, next.Star.Coords)))
        .Where(next => next.Distance > 0 && next.Distance <= SinsCatalog.MaxHopLy)
        .OrderBy(next => next.Distance).ThenBy(next => next.SystemId, StringComparer.Ordinal).ToArray();
      await Assert.That(edges.Select(e => (e.To.Value, e.DistanceLy)).SequenceEqual(expected)).IsTrue();
    }

    await Assert.That(network.BySystemId["alpha-centauri"].Star.Id.Value).IsEqualTo("71456");
    await Assert.That(network.BySystemId["alpha-centauri"].Name).IsEqualTo("Rigil Kentaurus (Alpha Centauri)");
    await Assert.That(Math.Round(network.BySystemId["capella"].Star.Coords.DistanceFromOrigin, 5)).IsEqualTo(42.80345);
    await Assert.That(network.Graph.Adjacency["sol"].Any(edge => edge.To.Value == "capella")).IsFalse();
    await Assert.That(network.Graph.Adjacency["sol"][0].To.Value).IsEqualTo("proxima-centauri");
  }

  [Test]
  public async Task Continuity_examples_and_units_are_independent_of_integral_scheduling()
  {
    await Assert.That(CalypsoFtlClock.Calculate([]).ElapsedHours).IsEqualTo(0);
    await Assert.That(() => CalypsoFtlClock.Calculate([0])).Throws<ArgumentException>();
    await Assert.That(() => CalypsoFtlClock.Calculate([double.NaN])).Throws<ArgumentException>();
    await Assert.That(CalypsoFtlClock.Calculate([0.00001]).ElapsedHours).IsGreaterThan(8);
    await Assert.That(CalypsoFtlClock.Calculate([10]).ElapsedHours).IsEqualTo(38);
    await Assert.That(CalypsoFtlClock.Calculate([10, 5]).ElapsedHours).IsEqualTo(59);
    await Assert.That(CalypsoFtlClock.Calculate([10], 2).ElapsedHours).IsEqualTo(23);
    await Assert.That(Math.Round(CalypsoFtlClock.Calculate([8.19], 1.25).ElapsedHours, 3)).IsEqualTo(27.656);
    await Assert.That(Math.Round(CalypsoFtlClock.Calculate([CalypsoFtlClock.LightYearsPerParsec])
      .JumpspaceHours, 9)).IsEqualTo(9.784691331);
    await Assert.That(CalypsoFtlClock.Calculate([5]).ElapsedHours).IsGreaterThan(CalypsoFtlClock.Calculate([4]).ElapsedHours);
  }

  [Test]
  public async Task Both_openings_share_real_routes_and_profile_changes_do_not_change_baseline()
  {
    foreach (var seed in new ulong[] { 42, 1001 })
    {
      var session = Open(seed);
      await session.PulsePlayAsync(24);
      var routes = session.CaptureBridge().Exchange!.Routes.Where(r => r.Local.Commodity.Id == "provisions").ToArray();
      var proxima = routes.Single(r => r.DestSystemId == "proxima-centauri");
      var rigil = routes.Single(r => r.DestSystemId == "alpha-centauri");
      var capella = routes.Single(r => r.DestSystemId == "capella");
      await Assert.That(proxima.Hours).IsEqualTo(21);
      await Assert.That(Math.Round(proxima.Timing.Baseline.ElapsedHours, 5)).IsEqualTo(20.67860);
      await Assert.That(rigil.Timing.DistanceLy).IsGreaterThan(proxima.Timing.DistanceLy);
      await Assert.That(capella.Timing.Baseline.HopCount).IsGreaterThan(1);
      await Assert.That(capella.Hours - capella.Timing.Baseline.ElapsedHours)
        .IsLessThan(capella.Timing.Baseline.HopCount + 0.001);
      var world = session.Sim.State.World;
      var network = session.Ids.Bridge;
      var planned = ItineraryPlanner.TryPlan(network.BySystemId["sol"].HubId, network.BySystemId["proxima-centauri"].HubId,
        Quantity.From(24), session.Ids.Hull, world.Corridors, out var path);
      await Assert.That(planned).IsTrue();
      var slower = CalypsoRouteTiming.Describe(path, world, network, TransitProfile.SlowEconomic);
      await Assert.That(slower.Baseline).IsEqualTo(proxima.Timing.Baseline);
      await Assert.That(slower.ScheduledHours).IsGreaterThan(proxima.Hours);
      await Assert.That(proxima.Trade.Net).IsGreaterThan(0m);
    }
  }

  private static CampaignRunner.LiveSession Open(ulong seed) =>
    new(seed, 180 * 24, drama: true, playerControl: true, autopilot: false);
}
