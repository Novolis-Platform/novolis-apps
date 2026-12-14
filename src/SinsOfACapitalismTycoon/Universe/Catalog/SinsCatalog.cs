using Novolis.Astro.Abstractions;
using Novolis.Astro.Catalog;
using Novolis.Astro.Catalog.Data;
using Novolis.Astro.Routing;

namespace SinsOfACapitalismTycoon.Universe;

/// <summary>A connected campaign slice of the same HYG volume loaded by Stellar Cartography.</summary>
internal static class SinsCatalog
{
  public const string Sol = "0";
  public const string Proxima = "70666";
  public const string Rigil = "71456";
  public const string Wolf = "118720";
  public const string Capella = "24549";
  public const double MaxHopLy = 12;

  private static readonly Lazy<StarCatalog> Neighborhood = new(CreateNeighborhood);
  private static readonly Lazy<Dictionary<string, string>> LegacyByName = new(() =>
    CatalogPacks.NearSol100.GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
      .ToDictionary(g => g.Key, g => g.First().Id.Value, StringComparer.OrdinalIgnoreCase));

  public static StarCatalog Load() => Neighborhood.Value;

  // These are campaign station keys, not astronomy IDs. A binary companion is
  // not a duplicate dock, and a renamed historic key never supplies coordinates.
  public static string StationKey(StarSystem star) => star.Id.Value switch
  {
    Sol => "sol",
    Proxima => "proxima-centauri",
    Rigil => "alpha-centauri",
    Wolf => "wolf-359",
    Capella => "capella",
    _ => LegacyByName.Value.GetValueOrDefault(star.Name, star.Id.Value),
  };

  public static string StationName(StarSystem star) =>
    star.Id.Value == Rigil ? $"{star.Name} (Alpha Centauri)" : star.Name;

  public static RouteGraph BuildGraph(StarCatalog catalog) =>
    RouteGraph.Build(catalog.All, MaxHopLy, RangeBandCostModel.CreatePrototypeCompatible());

  private static StarCatalog CreateNeighborhood()
  {
    var local = CatalogPacks.HygFull150pc
      .Where(s => s.Coords.DistanceFromOrigin <= 48 && s.Id.Value != "71453")
      .OrderBy(s => s.Coords.DistanceFromOrigin).ThenBy(s => s.Id.Value, StringComparer.Ordinal)
      .ToArray();
    var feeder = RoutePlanner.Find(new SystemId(Sol), new SystemId(Capella), BuildGraph(StarCatalog.From(local)));
    if (!feeder.Found)
      throw new InvalidOperationException("The HYG neighborhood has no civilian route to Capella.");

    var selected = local.Take(80).Select(s => s.Id.Value).Concat(feeder.WaypointIds).ToHashSet(StringComparer.Ordinal);
    // Deduplicate only station keys; the source stellar records are untouched.
    return StarCatalog.From(local.Where(s => selected.Contains(s.Id.Value))
      .DistinctBy(StationKey, StringComparer.OrdinalIgnoreCase));
  }
}
