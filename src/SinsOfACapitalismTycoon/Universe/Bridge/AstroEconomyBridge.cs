using Novolis.Astro.Abstractions;
using Novolis.Astro.Assessment;
using Novolis.Astro.Catalog;
using Novolis.Astro.Routing;
using Novolis.Economy;
using Novolis.Economy.Logistics;
using Novolis.Economy.Simulation;

namespace SinsOfACapitalismTycoon.Universe;

/// <summary>Maps Astro catalog + hop graph into Economy hubs and corridors.</summary>
internal static class AstroEconomyBridge
{
  public const double MaxRangeLy = SinsCatalog.MaxHopLy;
  public const decimal TollPerLy = 0.5m;
  public const decimal CorridorMaxCargo = 48m;

  /// <summary>Campaign seed for <see cref="SystemProfileGenerator"/> (matches <see cref="CampaignWorld.Create"/> default).</summary>
  public const ulong CampaignSeed = 1001;

  /// <summary>
  /// Economy <see cref="TransportHub"/> mapping for a catalog star system.
  /// Prefer <see cref="SystemId"/> / station name in Sins display; keep <see cref="HubId"/> for Economy APIs.
  /// </summary>
  public sealed record HubBinding(
    string SystemId,
    string Name,
    SystemRole Role,
    TransportHubId HubId,
    InventoryLocationId LocationId,
    TransportHub Hub,
    SystemProfile Profile,
    StarSystem Star);

  public sealed record BridgeResult(
    IReadOnlyList<HubBinding> Hubs,
    IReadOnlyList<TransportCorridor> Corridors,
    RouteGraph Graph,
    IReadOnlyDictionary<string, SystemRole> Roles,
    IReadOnlyDictionary<string, HubBinding> BySystemId,
    IReadOnlyDictionary<string, SystemProfile> Profiles,
    RouteGraph CanonicalGraph,
    IReadOnlyDictionary<TransportCorridorId, double> DistanceByCorridor);

  public static BridgeResult Build(StarCatalog catalog, EconomyWorldBuilder builder, ulong campaignSeed = CampaignSeed)
  {
    var canonicalGraph = SinsCatalog.BuildGraph(catalog);
    var keys = catalog.All.ToDictionary(s => s.Id.Value, SinsCatalog.StationKey, StringComparer.OrdinalIgnoreCase);
    var generator = new SystemProfileGenerator();
    var canonicalProfiles = catalog.All.ToDictionary(
      s => s.Id.Value,
      s => generator.Generate(s, campaignSeed),
      StringComparer.OrdinalIgnoreCase);
    var canonicalRoles = RoleAssigner.Assign(catalog, canonicalGraph, canonicalProfiles);
    var roles = catalog.All.ToDictionary(SinsCatalog.StationKey,
      s => s.Id.Value == SinsCatalog.Sol ? SystemRole.Capital : canonicalRoles[s.Id.Value],
      StringComparer.OrdinalIgnoreCase);
    var profiles = canonicalProfiles.ToDictionary(kv => keys[kv.Key], kv => kv.Value, StringComparer.OrdinalIgnoreCase);
    var graph = new RouteGraph(canonicalGraph.Adjacency.ToDictionary(
      kv => keys[kv.Key], kv => (IReadOnlyList<RouteEdge>)kv.Value.Select(edge =>
        new RouteEdge(new SystemId(keys[edge.From.Value]), new SystemId(keys[edge.To.Value]),
          edge.DistanceLy, edge.Cost, edge.BandTag))
        .OrderBy(edge => edge.DistanceLy).ThenBy(edge => edge.To.Value, StringComparer.Ordinal).ToArray(),
      StringComparer.OrdinalIgnoreCase));

    // Only systems that appear on the hop graph become economic hubs.
    var onGraph = catalog.All
      .Where(s => s.Id.Value == SinsCatalog.Sol || canonicalGraph.Adjacency[s.Id.Value].Count > 0)
      .OrderBy(s => s.Coords.DistanceFromOrigin)
      .ThenBy(s => s.Id.Value, StringComparer.Ordinal)
      .ToList();

    var hubs = new List<HubBinding>();
    var bySystem = new Dictionary<string, HubBinding>(StringComparer.OrdinalIgnoreCase);

    foreach (var s in onGraph)
    {
      var key = keys[s.Id.Value];
      var role = roles[key];
      var profile = profiles[key];
      var loc = InventoryLocationId.From(builder.NextGuid());
      var hubId = TransportHubId.From(builder.NextGuid());
      var name = SinsCatalog.StationName(s);
      var hub = new TransportHub(hubId, loc, name, CalypsoRouteTiming.NormalHubHours, Berths(role));
      var binding = new HubBinding(key, name, role, hubId, loc, hub, profile, s);
      hubs.Add(binding);
      bySystem[key] = binding;
      builder.AddHub(hub);
    }

    var corridors = new List<TransportCorridor>();
    var distances = new Dictionary<TransportCorridorId, double>();
    var seenUndirected = new HashSet<string>(StringComparer.Ordinal);

    foreach (var (fromId, edges) in graph.Adjacency.OrderBy(kv => kv.Key, StringComparer.Ordinal))
    {
      if (!bySystem.ContainsKey(fromId))
      {
        continue;
      }

      foreach (var edge in edges.OrderBy(e => e.To.Value, StringComparer.Ordinal))
      {
        if (!bySystem.ContainsKey(edge.To.Value))
        {
          continue;
        }

        var key = string.Compare(fromId, edge.To.Value, StringComparison.Ordinal) < 0
          ? $"{fromId}|{edge.To.Value}"
          : $"{edge.To.Value}|{fromId}";
        if (!seenUndirected.Add(key))
        {
          continue;
        }

        var a = bySystem[fromId];
        var b = bySystem[edge.To.Value];
        var hours = CalypsoRouteTiming.CorridorHours(edge.DistanceLy);
        var difficulty = edge.BandTag is "long" ? 3m : 1m;
        var tollFactor = Math.Max(
          PortTier.TollFactor(PortTier.ForRole(a.Role)),
          PortTier.TollFactor(PortTier.ForRole(b.Role)));
        var toll = Money.From(Math.Max(1m, (decimal)edge.DistanceLy * TollPerLy * tollFactor));

        var ab = new TransportCorridor(
          TransportCorridorId.From(builder.NextGuid()),
          a.HubId, b.HubId, hours, Quantity.From(CorridorMaxCargo), difficulty, toll);
        var ba = new TransportCorridor(
          TransportCorridorId.From(builder.NextGuid()),
          b.HubId, a.HubId, hours, Quantity.From(CorridorMaxCargo), difficulty, toll);
        builder.AddCorridor(ab);
        builder.AddCorridor(ba);
        corridors.Add(ab);
        corridors.Add(ba);
        distances.Add(ab.Id, edge.DistanceLy);
        distances.Add(ba.Id, edge.DistanceLy);
      }
    }

    return new BridgeResult(hubs, corridors, graph, roles, bySystem, profiles, canonicalGraph, distances);
  }

  private static int Berths(SystemRole role) => role switch
  {
    // Time capacity: Capital dwell/berths bind unload rate.
    SystemRole.Capital => 3,
    SystemRole.Industrial => 4,
    SystemRole.Inhabited => 3,
    SystemRole.Mining => 2,
    SystemRole.Transit => 4,
    _ => 1,
  };
}
