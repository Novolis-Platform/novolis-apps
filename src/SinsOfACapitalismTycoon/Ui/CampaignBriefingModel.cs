using Novolis.Astro.Abstractions;
using Novolis.Avalonia.Briefing;
using Novolis.Avalonia.StarMap;
using Novolis.Economy;
using Novolis.Economy.Core.Extensions;
using Novolis.Economy.Finance;
using Novolis.Economy.Logistics;
using Novolis.Economy.Simulation.Extensions;
using Novolis.Economy.Simulation;
using SinsOfACapitalismTycoon.Universe;

namespace SinsOfACapitalismTycoon.Ui;

/// <summary>Immutable UI projection of a finished campaign run (no Economy types in controls).</summary>
internal sealed class CampaignBriefingModel
{
  public required string TitleLine { get; init; }
  public required string SubtitleLine { get; init; }
  public required string HashLine { get; init; }
  public required IReadOnlyList<StarMapPoint> MapPoints { get; init; }
  public required IReadOnlyList<StarMapEdge> MapEdges { get; init; }
  public required IReadOnlyDictionary<string, HubDetail> HubDetails { get; init; }
  public required IReadOnlyList<FeedLine> Feed { get; init; }
  public required IReadOnlyList<ScorecardRow> Scorecard { get; init; }
  public required string ScorecardTitle { get; init; }
  public required string OpsCash { get; init; }
  public required string OpsNote { get; init; }
  public required string CoreCash { get; init; }
  public required string CoreNote { get; init; }
  public required IReadOnlyList<MetricRow> RegistryRows { get; init; }
  public required IReadOnlyList<MetricRow> LogisticsRows { get; init; }
  public required IReadOnlyList<MetricRow> MoneyRows { get; init; }
  public required IReadOnlyList<MetricRow> AgentRows { get; init; }
  public required IReadOnlyList<MetricRow> MegaRows { get; init; }
  public required string CurtainLine { get; init; }
  public required string RawReport { get; init; }
  public required int LifeMomentHits { get; init; }
  public required int MilestoneCount { get; init; }

  public sealed record HubDetail(string SystemId, string Name, string Role, string ProfileHint);

  public static CampaignBriefingModel From(CampaignRunner.Result result) => Assemble(CollectAssembly(result));

  private sealed record BriefingAssembly(
    CampaignRunner.Result Result,
    EconomySimulation Sim,
    CampaignWorld.Ids Ids,
    int Day,
    int LifeHits,
    int MilestoneCount,
    IReadOnlyList<StarMapPoint> MapPoints,
    IReadOnlyList<StarMapEdge> MapEdges,
    IReadOnlyDictionary<string, HubDetail> HubDetails,
    IReadOnlyList<FeedLine> Feed,
    IReadOnlyList<ScorecardRow> ScoreRows,
    string OpsCash,
    string OpsNote,
    string CoreCash,
    string CoreNote,
    IReadOnlyList<MetricRow> Registry,
    IReadOnlyList<MetricRow> Logistics,
    IReadOnlyList<MetricRow> Money,
    IReadOnlyList<MetricRow> AgentRows,
    IReadOnlyList<MetricRow> Mega,
    VoxBank.Line Curtain);

  private static BriefingAssembly CollectAssembly(CampaignRunner.Result result)
  {
    var sim = result.Sim;
    var ids = result.Ids;
    var world = sim.State.World;
    var day = sim.State.Clock.Date.DayIndex;
    var worldSnap = world.ToReportSnapshot();
    var lifeHits = LifeMoments.Count(result.Milestones);
    var milestoneCount = result.Milestones.Entries.Count;
    var curtain = VoxBank.SessionCurtain(milestoneCount, lifeHits);

    var map = BuildMapProjection(ids);
    var feed = BuildBriefingFeed(result, sim, curtain);
    var scoreRows = LifeMoments.Score(result.Milestones)
      .Select(s => new ScorecardRow(s.Kind, s.Hits, s.Hook))
      .ToList();
    var cash = BuildCashSummaries(worldSnap);

    return new BriefingAssembly(
      result, sim, ids, day, lifeHits, milestoneCount, map.Points, map.Edges, map.HubDetails, feed, scoreRows,
      cash.OpsCash, cash.OpsNote, cash.CoreCash, cash.CoreNote,
      BuildRegistryRows(ids),
      BuildLogisticsRows(world, worldSnap, result.Credits),
      BuildBriefingMoneyRows(result, world, ids),
      BuildBriefingAgentRows(result.Agents),
      BuildMegaRows(result, ids, result.Agents),
      curtain);
  }

  private readonly record struct MapProjection(
    IReadOnlyList<StarMapPoint> Points,
    IReadOnlyList<StarMapEdge> Edges,
    IReadOnlyDictionary<string, HubDetail> HubDetails);

  private static MapProjection BuildMapProjection(CampaignWorld.Ids ids)
  {
    var catalog = SinsCatalog.Load();
    var hubDetails = new Dictionary<string, HubDetail>(StringComparer.OrdinalIgnoreCase);
    var points = new List<StarMapPoint>(ids.Bridge.Hubs.Count);
    foreach (var hub in ids.Bridge.Hubs)
    {
      hubDetails[hub.SystemId] = new HubDetail(
        hub.SystemId,
        hub.Name,
        hub.Role.ToString(),
        $"Ag {hub.Profile.Potential.Agriculture:0.##} · Ind {hub.Profile.Potential.Industry:0.##} · Mine {hub.Profile.Potential.Mining:0.##}");

      if (!catalog.TryGet(new SystemId(hub.SystemId), out var star) || star is null)
        continue;

      points.Add(new StarMapPoint
      {
        Id = hub.SystemId,
        Label = $"{hub.Name} ({hub.Role})",
        X = star.Coords.X,
        Y = star.Coords.Y,
      });
    }

    return new MapProjection(points, BuildMapEdges(ids), hubDetails);
  }

  private static List<StarMapEdge> BuildMapEdges(CampaignWorld.Ids ids)
  {
    var edges = new List<StarMapEdge>();
    var seen = new HashSet<string>(StringComparer.Ordinal);
    foreach (var (fromId, list) in ids.Bridge.Graph.Adjacency)
    {
      foreach (var edge in list)
      {
        var a = fromId;
        var b = edge.To.Value;
        var key = string.CompareOrdinal(a, b) <= 0 ? $"{a}|{b}" : $"{b}|{a}";
        if (!seen.Add(key))
          continue;
        edges.Add(new StarMapEdge { FromId = a, ToId = b, BandTag = edge.BandTag });
      }
    }

    return edges;
  }

  private static List<FeedLine> BuildBriefingFeed(
    CampaignRunner.Result result,
    EconomySimulation sim,
    VoxBank.Line curtain)
  {
    var feed = new List<FeedLine>();
    foreach (var line in VoxBank.SessionOverture(sim.State.Seed, result.RequestedHours, result.DramaEnabled))
      feed.Add(new FeedLine(line.Voice, line.Text));

    foreach (var m in result.Milestones.Entries.OrderBy(e => e.Day).ThenBy(e => e.Kind))
    {
      var vox = VoxBank.ForMilestone(m.Kind, m.Detail);
      feed.Add(new FeedLine(vox.Voice, vox.Text, $"d{m.Day}"));
    }

    feed.Add(new FeedLine(curtain.Voice, curtain.Text, "end"));
    return feed;
  }

  private readonly record struct CashSummaries(string OpsCash, string OpsNote, string CoreCash, string CoreNote);

  private static CashSummaries BuildCashSummaries(
    WorldReportSnapshot worldSnap)
  {
    var opsCash = $"{worldSnap.Ops.Ledgers.OpsTotalCash.Amount:0.####}";
    var opsNote =
      $"firms {worldSnap.Ops.Ledgers.FirmCount} · invoice AR {worldSnap.Ops.Ledgers.InvoiceOpenReceivables.Amount:0}";
    if (worldSnap.Core is { } core)
    {
      return new CashSummaries(
        opsCash,
        opsNote,
        $"{core.Snapshot.TotalCash.Amount:0.####}",
        $"deposits {core.Snapshot.TotalDeposits.Amount:0} · broad {core.Snapshot.BroadMoney.Amount:0}");
    }

    return new CashSummaries(opsCash, opsNote, "—", "(no Core entities)");
  }

  private static List<MetricRow> BuildRegistryRows(CampaignWorld.Ids ids) =>
    ids.Registry.Entries
      .OrderBy(e => e.RegistryName)
      .Select(e => new MetricRow(
        e.RegistryName,
        e.StandingLabel,
        $"life {e.LifeFraction * 100m:0}% · OH {e.OverhaulCount} · P/S/Std {e.PriorityLegs}/{e.SlowLegs}/{e.StandardLegs}"))
      .ToList();

  private static List<MetricRow> BuildLogisticsRows(
    EconomyWorld world,
    WorldReportSnapshot worldSnap,
    CreditCirculation credits)
  {
    var waiting = world.Shipments.Count(s => !s.IsLegacy && s.Phase == ShipmentPhase.WaitingBerth);
    var loading = world.Shipments.Count(s => !s.IsLegacy && s.Phase == ShipmentPhase.Loading);
    return
    [
      new("Shipments", $"{worldSnap.Ops.Logistics.ShipmentCount}"),
      new("Cargo in flight", $"{worldSnap.Ops.Logistics.CargoQuantityInFlight:0.####}"),
      new("WaitingBerth / Loading", $"{waiting} / {loading}"),
      new("Delivered / Departed", $"{world.TransportStats.CargoDelivered.Value:0} / {credits.Departed}"),
      new("Fuel burned", $"{world.TransportStats.FuelBurned.Value:0.#}"),
      new("Drive wear", $"{world.TransportStats.DriveWearAccumulated:0.#}"),
      new("Plan fails", $"{world.TransportStats.FailedPlans}"),
    ];
  }

  private static List<MetricRow> BuildBriefingMoneyRows(
    CampaignRunner.Result result,
    EconomyWorld world,
    CampaignWorld.Ids ids)
  {
    var credits = result.Credits;
    var hh = world.Cohorts.Sum(c => c.BudgetRemaining.Amount);
    var liquidDelta = credits.LiquidStock - result.OpeningLiquid;
    return
    [
      new("Ops liquid", $"{credits.LiquidStock:0}", $"opening {result.OpeningLiquid:0} · Δ {liquidDelta:0}"),
      new("Household budgets", $"{hh:0}"),
      new("Inv book $", $"{credits.InventoryBookValue:0}"),
      new("Wages → hh", $"{credits.WagesDistributed:0}"),
      new("Imports / Exports", $"{credits.ImportSpend:0} / {credits.ExportRevenue:0}"),
      new("Tolls → treasury", $"{credits.TollsToTreasury:0.##}"),
      new("Claims paid (UW)", $"{ids.Registry.ClaimsPaid:0}"),
      new("Actuarial load", $"{ids.Registry.ActuarialLoad:0.##}"),
    ];
  }

  private static List<MetricRow> BuildBriefingAgentRows(SinsAgents.Bundle agents)
  {
    var agentRows = new List<MetricRow>
    {
      new("Mining", agents.Mining.LastDecision),
      new("Industry", agents.Industry.LastDecision),
      new("Station", agents.Station.LastDecision),
      new("Treasury", agents.Treasury.LastDecision),
      new("Capacity", agents.Capacity.LastDecision),
      new("Loan repay", agents.LoanRepay.LastDecision),
      new("Sol export", agents.SolExport.LastDecision),
      new("Mega hauler", agents.MegaHauler.LastDecision),
      new("Ventures", agents.VenturesAgent.LastDecision),
    };
    for (var i = 0; i < Math.Min(3, agents.Carriers.Count); i++)
    {
      var label = i == 0 ? CampaignWorld.PlayerHullName : $"Tramp{i + 1}";
      var decision = i == 0 ? agents.CarrierPulse.LastDecision : agents.Carriers[i].LastDecision;
      agentRows.Add(new MetricRow(label, decision));
    }

    return agentRows;
  }

  private static List<MetricRow> BuildMegaRows(
    CampaignRunner.Result result,
    CampaignWorld.Ids ids,
    SinsAgents.Bundle agents)
  {
    var mega = result.Biographies.ForFirm(ids.MegaHauler).TakeLast(12)
      .Select(leg => new MetricRow(
        $"d{leg.Day}",
        $"{leg.Qty:0.#} {leg.Product}",
        $"{leg.Note} · {leg.Profile}"))
      .ToList();
    if (mega.Count == 0)
      mega.Add(new MetricRow("—", agents.MegaHauler.LastDecision, "no legs logged"));
    return mega;
  }

  private static CampaignBriefingModel Assemble(BriefingAssembly a)
  {
    var result = a.Result;
    var sim = a.Sim;
    var ids = a.Ids;
    return new CampaignBriefingModel
    {
      TitleLine = "Sins of a Capitalism Tycoon",
      SubtitleLine =
        $"{CampaignWorld.PlayerMasterLabel} · day {a.Day} · {DurationArg.Format(result.RequestedHours)} · drama {(result.DramaEnabled ? "on" : "off")}",
      HashLine = $"hash {sim.State.Hash:X16} · wall {result.Wall.TotalSeconds:0.#}s · hubs {ids.Bridge.Hubs.Count}",
      MapPoints = a.MapPoints,
      MapEdges = a.MapEdges,
      HubDetails = a.HubDetails,
      Feed = a.Feed,
      Scorecard = a.ScoreRows,
      ScorecardTitle = $"Life moments {a.LifeHits}/{LifeMoments.Kinds.Length}",
      OpsCash = a.OpsCash,
      OpsNote = a.OpsNote,
      CoreCash = a.CoreCash,
      CoreNote = a.CoreNote,
      RegistryRows = a.Registry,
      LogisticsRows = a.Logistics,
      MoneyRows = a.Money,
      AgentRows = a.AgentRows,
      MegaRows = a.Mega,
      CurtainLine = VoxBank.Format(a.Curtain),
      RawReport = CampaignRunner.FormatReport(result),
      LifeMomentHits = a.LifeHits,
      MilestoneCount = a.MilestoneCount,
    };
  }
}
