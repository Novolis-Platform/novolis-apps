using Novolis.Economy.Logistics;
using Novolis.Economy.Simulation;

namespace SinsOfACapitalismTycoon.Universe;

/// <summary>
/// Deterministic, seeded tramp offer board. Merges live freight with passenger/mixed
/// contracts. Cabin bunks share <see cref="CampaignWorld.HullCargoCapacity"/> until
/// <c>VehicleClass</c> gains a passenger seat field (canonical gap).
/// </summary>
internal static class TrampContractBoard
{
  /// <summary>
  /// VehicleClass has no PassengerSeats — bunks consume the same cargo envelope
  /// as freight (1 bunk = 1 cargo unit of <see cref="CampaignWorld.HullCargoCapacity"/>).
  /// </summary>
  public static decimal CabinBunkCapacity => CampaignWorld.HullCargoCapacity;

  public static int MaxSlots => (int)CampaignWorld.HullCargoCapacity;

  public sealed record BoardResult(
    IReadOnlyList<TrampContractOffer> Offers,
    IReadOnlyList<string> ZeroReasons,
    IReadOnlyList<string> Alternatives,
    int Count);

  public static BoardResult Build(
    EconomySimulation sim,
    CampaignWorld.Ids ids,
    PlayerControlState player,
    string currentSystemId,
    string? destinationFilter = null,
    int? forceCount = null)
  {
    var day = sim.State.Clock.Date.DayIndex;
    var seed = unchecked((int)sim.State.Seed);
    var spotBoard = CaptainJobBoard.ListSpot(
      sim, ids, player.DefaultProfile, currentSystemId,
      dockOnly: player.DockBoardOnly, take: 48, mesh: ids.Mesh);
    var live = CaptainJobBoard.ListLiveFreight(sim, ids, player.DefaultProfile, currentSystemId, take: 48);
    var (berths, spots) = BerthOfferBoard.Build(spotBoard, live, player.DockBoardOnly);

    var offers = new List<TrampContractOffer>();
    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    var holdUsed = player.Manifest.Used + player.Passengers.BunksUsed;
    var holdRoom = Math.Max(0m, CampaignWorld.HullCargoCapacity - holdUsed);
    var bunkRoom = Math.Max(0, (int)Math.Floor(CabinBunkCapacity - player.Passengers.BunksUsed - player.Manifest.Used));

    foreach (var spot in spots.Where(s => s.AtOrigin))
    {
      if (destinationFilter is { Length: > 0 }
          && !spot.DestSystemId.Equals(destinationFilter, StringComparison.OrdinalIgnoreCase))
        continue;

      var id = spot.LogicalKey.Length > 0
        ? spot.LogicalKey
        : $"cargo:{spot.OriginSystemId}:{spot.DestSystemId}:{spot.SkuLabel}:{spot.Quantity:0}";
      if (!seen.Add(id))
        continue;

      var slots = Math.Max(1, (int)Math.Ceiling(spot.Quantity / 6m));
      var block = "";
      if (spot.Quantity > holdRoom)
        block = $"Hold full — need {spot.Quantity:0}, have {holdRoom:0} free.";
      offers.Add(new TrampContractOffer(
        id,
        TrampContractKind.Cargo,
        CargoBadge(spot.SkuLabel, spot.Profile),
        $"{CargoName(spot.SkuLabel)} → {spot.DestName}",
        spot.OriginSystemId,
        spot.DestSystemId,
        spot.OriginName,
        spot.DestName,
        HaulQuote.Payday(spot.ContractPay),
        Advance: 0m,
        CargoMass: spot.Quantity,
        CargoVolume: spot.Quantity,
        CargoSlots: slots,
        PassengerSeats: 0,
        PassengerBunks: 0,
        ServiceNeed: 0,
        WindowHours: spot.Hours,
        DeadlineDay: day + (int)HaulQuote.Days(spot.Hours) + 2,
        Priority: spot.Profile == TransitProfile.PriorityCommercial ? 2 : 1,
        Penalty: Math.Round(spot.ContractPay * 0.15m, 2),
        Summary: spot.QuoteLine.Length > 0 ? spot.QuoteLine : spot.Summary,
        BlockReason: block,
        Profile: spot.Profile,
        Spot: spot) { AfterCostEstimate = spot.QuotedNet });
    }

    // Seeded passenger / mixed layer — explainable from origin, day, traffic, reputation.
    var traffic = Math.Clamp(spots.Count(s => s.AtOrigin), 0, 12);
    var rep = ids.Reputation.Get(ids.Carrier);
    var generated = GeneratePassengerMixed(
      seed, currentSystemId, day, traffic, rep, ids, holdRoom, bunkRoom, destinationFilter);
    foreach (var offer in generated)
    {
      if (seen.Add(offer.Id))
        offers.Add(offer);
    }

    if (forceCount is { } target)
      offers = ForceCount(offers, target, seed, currentSystemId, day, ids, holdRoom, bunkRoom);

    offers = offers
      .OrderBy(o => o.IsBlocked ? 1 : 0)
      .ThenByDescending(o => o.AfterCostEstimate)
      .ThenBy(o => o.Id, StringComparer.Ordinal)
      .ToList();

    if (offers.Count == 0)
    {
      return new BoardResult(
        [],
        [
          "No contracts match this dock, destination filter, and ship capability today.",
          traffic == 0 ? "Berth traffic is quiet after the last pulse." : "Filters removed every candidate.",
          rep < HaulQuote.CapitalGate
            ? $"Reputation {HaulQuote.Credits(rep)} is below the Parts gate ({HaulQuote.Credits(HaulQuote.CapitalGate)})."
            : "Reputation is fine — demand is the bottleneck.",
        ],
        [
          "Change destination on the route map",
          "Broaden filters (clear destination)",
          "Wait one day for a new market pulse",
          "Open the station market for speculative trade",
          "Depart empty to reposition",
          "Improve reputation with paid deliveries",
        ],
        0);
    }

    return new BoardResult(offers, [], [], offers.Count);
  }

  /// <summary>Deterministic counts for regression seeds (42, 1001, zero-offer).</summary>
  public static int DeterministicCount(int seed, string originSystemId, int day)
  {
    var mix = Hash(seed, originSystemId, day);
    // Sparse zeros, then 1, 2, 3, 7, 12+ buckets — no hard cap of two.
    var bucket = Math.Abs(mix) % 20;
    return bucket switch
    {
      0 => 0,
      1 or 2 => 1,
      3 or 4 => 2,
      5 or 6 => 3,
      7 or 8 or 9 => 7,
      _ => 12 + (Math.Abs(mix) % 5),
    };
  }

  private static List<TrampContractOffer> ForceCount(
    List<TrampContractOffer> offers,
    int target,
    int seed,
    string origin,
    int day,
    CampaignWorld.Ids ids,
    decimal holdRoom,
    int bunkRoom)
  {
    if (target <= 0)
      return [];

    while (offers.Count > target)
      offers.RemoveAt(offers.Count - 1);

    var i = 0;
    while (offers.Count < target)
    {
      var dest = PickDest(ids, origin, seed + i);
      var kind = (TrampContractKind)(Math.Abs(Hash(seed, origin, day + i)) % 3);
      offers.Add(Synthetic(seed, origin, dest, day, i, kind, ids, holdRoom, bunkRoom));
      i++;
    }

    return offers;
  }

  private static IReadOnlyList<TrampContractOffer> GeneratePassengerMixed(
    int seed,
    string origin,
    int day,
    int traffic,
    decimal reputation,
    CampaignWorld.Ids ids,
    decimal holdRoom,
    int bunkRoom,
    string? destinationFilter)
  {
    var count = DeterministicCount(seed ^ traffic, origin, day);
    // Passenger layer is additive on top of freight; keep it proportional.
    var paxCount = Math.Min(count, Math.Max(0, 2 + traffic / 2));
    if (reputation + 0.01m < HaulQuote.CapitalGate / 2m)
      paxCount = Math.Min(paxCount, 1);

    var list = new List<TrampContractOffer>();
    for (var i = 0; i < paxCount; i++)
    {
      var dest = PickDest(ids, origin, seed + day + i * 17);
      if (destinationFilter is { Length: > 0 }
          && !dest.SystemId.Equals(destinationFilter, StringComparison.OrdinalIgnoreCase))
        continue;

      var kind = i % 5 == 0 ? TrampContractKind.Mixed
        : i % 2 == 0 ? TrampContractKind.Passenger
        : TrampContractKind.Cargo;
      if (kind == TrampContractKind.Cargo)
        continue; // freight already from spots

      list.Add(Synthetic(seed, origin, dest, day, i, kind, ids, holdRoom, bunkRoom));
    }

    return list;
  }

  private static TrampContractOffer Synthetic(
    int seed,
    string origin,
    AstroEconomyBridge.HubBinding dest,
    int day,
    int index,
    TrampContractKind kind,
    CampaignWorld.Ids ids,
    decimal holdRoom,
    int bunkRoom)
  {
    var mix = Math.Abs(Hash(seed, origin + dest.SystemId, day + index));
    var hours = 24 + (mix % 120);
    var originName = ids.Sites.TryGetValue(origin, out var site) ? site.Hub.Name : origin;
    var payout = 80m + (mix % 400);
    var bunks = 1 + mix % 6;
    var seats = bunks;
    var cargo = kind == TrampContractKind.Passenger ? 0m : 4m + mix % 12;
    var slots = kind == TrampContractKind.Passenger ? 0 : Math.Max(1, (int)Math.Ceiling(cargo / 6m));
    var service = kind == TrampContractKind.Cargo ? 0 : 1 + mix % 3;
    var block = "";
    if (kind != TrampContractKind.Cargo && bunks > bunkRoom)
      block = $"Need {bunks} bunks, {bunkRoom} free (cabin shares the {CampaignWorld.HullCargoCapacity:0}-unit hold).";
    if (kind != TrampContractKind.Passenger && cargo > holdRoom)
      block = string.IsNullOrEmpty(block)
        ? $"Need {cargo:0} cargo room, {holdRoom:0} free."
        : block + $" Also need {cargo:0} cargo.";

    var badge = kind switch
    {
      TrampContractKind.Passenger => mix % 2 == 0 ? "Priority passenger" : "Group passenger",
      TrampContractKind.Mixed => "Mixed cabin+cargo",
      _ => "Bulk cargo",
    };

    var profile = mix % 3 == 0 ? TransitProfile.PriorityCommercial
      : mix % 3 == 1 ? TransitProfile.SlowEconomic
      : TransitProfile.StandardCommercial;

    return new TrampContractOffer(
      $"synth:{kind}:{origin}:{dest.SystemId}:{day}:{index}",
      kind,
      badge,
      kind == TrampContractKind.Passenger
        ? $"{badge} → {dest.Name}"
        : $"Mixed load → {dest.Name}",
      origin,
      dest.SystemId,
      originName,
      dest.Name,
      Math.Round(payout, 2),
      Advance: Math.Round(payout * 0.15m, 2),
      CargoMass: cargo,
      CargoVolume: cargo,
      CargoSlots: slots,
      PassengerSeats: seats,
      PassengerBunks: bunks,
      ServiceNeed: service,
      WindowHours: hours,
      DeadlineDay: day + (int)HaulQuote.Days(hours) + 1,
      Priority: profile == TransitProfile.PriorityCommercial ? 3 : 1,
      Penalty: Math.Round(payout * 0.2m, 2),
      Summary: $"{badge} · {HaulQuote.Days(hours)} days · fare/pay {HaulQuote.Credits(payout)}",
      BlockReason: block,
      Profile: profile) { AfterCostEstimate = payout - 40m - (hours / 24m) * 12m };
  }

  private static AstroEconomyBridge.HubBinding PickDest(CampaignWorld.Ids ids, string origin, int salt)
  {
    var hubs = ids.Bridge.Hubs
      .Where(h => !h.SystemId.Equals(origin, StringComparison.OrdinalIgnoreCase))
      .OrderBy(h => h.SystemId, StringComparer.Ordinal)
      .ToArray();
    if (hubs.Length == 0)
      return ids.Bridge.BySystemId[origin];
    return hubs[Math.Abs(salt) % hubs.Length];
  }

  private static int Hash(int seed, string key, int day)
  {
    unchecked
    {
      var h = seed * 397 ^ day;
      foreach (var ch in key)
        h = h * 31 + ch;
      return h;
    }
  }

  private static string CargoBadge(string sku, TransitProfile profile)
  {
    var name = CargoName(sku);
    if (profile == TransitProfile.PriorityCommercial)
      return name == "Parts" ? "Express parts" : $"Express {name}";
    if (profile == TransitProfile.SlowEconomic)
      return $"Bulk {name}";
    return name switch
    {
      "Ore" => "Bulk ore",
      "Parts" => "Parts",
      "Goods" => "Mail / goods",
      _ => name,
    };
  }

  private static string CargoName(string sku) =>
    sku.Equals("Raw", StringComparison.OrdinalIgnoreCase) ? "Ore"
    : sku.Equals("Capital", StringComparison.OrdinalIgnoreCase) ? "Parts"
    : sku.Equals("Final", StringComparison.OrdinalIgnoreCase) ? "Goods"
    : sku;
}
