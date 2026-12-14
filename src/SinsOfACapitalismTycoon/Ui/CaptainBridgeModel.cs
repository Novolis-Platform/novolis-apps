using Novolis.Avalonia.Briefing;
using Novolis.Avalonia.StarMap;
using Novolis.Economy;
using Novolis.Economy.Finance;
using Novolis.Economy.Logistics;
using Novolis.Economy.Simulation;
using SinsOfACapitalismTycoon.Universe;
using SinsOfACapitalismTycoon.Universe.Mesh.Sins;

namespace SinsOfACapitalismTycoon.Ui;

/// <summary>Calypso-centric captain projection: voyage + spot intel + charters + manifest.</summary>
internal sealed class CaptainBridgeModel
{
  public required string SubtitleLine { get; init; }
  public required string HashLine { get; init; }
  public required string VoyageLine { get; init; }
  public required string HoldLine { get; init; }
  public required string HullLine { get; init; }
  public required string StandingLine { get; init; }
  public required string CashLine { get; init; }
  /// <summary>Cap+ bleed visibility: cash ÷ daily premium (~days of standing).</summary>
  public required string RunwayLine { get; init; }
  public decimal RunwayDays { get; init; }
  public decimal DailyPremium { get; init; }
  public decimal ReputationScore { get; init; }
  /// <summary>TTD clockwork: open CCA principal while underway / staged.</summary>
  public required string EscrowClockLine { get; init; }
  public decimal EscrowPending { get; init; }
  public required string DecisionLine { get; init; }

  public string ArrivalLine { get; init; } = "";

  public string StandingHint { get; init; } = "";

  public bool ElectiveOverhaul { get; init; }
  public required string CoachLine { get; init; }
  public required string SoftFailLine { get; init; }
  public required string SurvivalLine { get; init; }
  public required string MeshLine { get; init; }
  public required string CurrentSystemId { get; init; }
  public required string CurrentSystemName { get; init; }
  public required bool Underway { get; init; }
  public required TransitProfile Profile { get; init; }
  public required IReadOnlyList<StarMapPoint> MapPoints { get; init; }
  public required IReadOnlyList<StarMapEdge> MapEdges { get; init; }
  public required IReadOnlyList<StarMapEdge> UnderwayRoute { get; init; }
  public required IReadOnlyDictionary<string, CampaignBriefingModel.HubDetail> HubDetails { get; init; }
  public required IReadOnlyList<FeedLine> Feed { get; init; }
  public required IReadOnlyList<ScorecardRow> Scorecard { get; init; }
  public required string ScorecardTitle { get; init; }
  public required IReadOnlyList<CaptainJobBoard.SpotCandidate> SpotJobs { get; init; }
  /// <summary>Never-empty berth wagers (Local / Rumor / Wait).</summary>
  public required IReadOnlyList<BerthOffer> BerthOffers { get; init; }
  public required bool MeshBoardUnlocked { get; init; }
  public required IReadOnlyList<CaptainJobBoard.CharterCandidate> Charters { get; init; }
  public required IReadOnlyList<CaptainJobBoard.MarketLot> MarketLots { get; init; }
  public StationExchange.Board? Exchange { get; init; }
  public required IReadOnlyList<string> ManifestLines { get; init; }
  public required decimal ManifestUsed { get; init; }
  public required decimal DockStock { get; init; }
  public required IReadOnlyList<MetricRow> RegistryRows { get; init; }
  public required IReadOnlyList<MetricRow> MoneyRows { get; init; }
  public required IReadOnlyList<MetricRow> AgentRows { get; init; }
  public required bool StandbyOffer { get; init; }
  public required bool SoftFail { get; init; }
  public required int Day { get; init; }
  public required bool Complete { get; init; }
  public required bool DockedIdle { get; init; }
  public PlayerActionResult? LastAction { get; init; }
  public string? TravelTargetSystemId { get; init; }
  /// <summary>Best empty-steam destination when the berth has no freight (coach / Travel arm).</summary>
  public string? SuggestedTravelSystemId { get; init; }
  public required IReadOnlyList<string> RouteSystemIds { get; init; }
  /// <summary>True when staged manifest lots match the current dock (can depart).</summary>
  public bool ManifestAtCurrentDock { get; init; }
  /// <summary>Origin system of the first staged lot (travel here before depart if elsewhere).</summary>
  public string? ManifestOriginSystemId { get; init; }
  public double ShipMapX { get; init; }
  public double ShipMapY { get; init; }
  public bool ShipMapVisible { get; init; }
  public required IReadOnlyList<string> IntentStackLines { get; init; }
  public required string AttentionLine { get; init; }
  public double SimSpeedScale { get; init; }
  /// <summary>Recent game hours advanced per real minute.</summary>
  public double GameHoursPerRealMinute { get; init; }
  /// <summary>Session-average game hours per real minute.</summary>
  public double SessionGameHoursPerRealMinute { get; init; }
  public required string PaceLine { get; init; }

  // Compat for older binders
  public IReadOnlyList<CaptainJobBoard.SpotCandidate> Jobs => SpotJobs;

  public static CaptainBridgeModel From(CampaignRunner.LiveSession session) =>
    Assemble(CollectAssembly(session));

  private sealed record BridgeAssembly(
    CampaignRunner.LiveSession Session,
    EconomySimulation Sim,
    CampaignWorld.Ids Ids,
    int Day,
    ShipRegistryEntry? Entry,
    decimal Cash,
    TransitProfile Profile,
    string CurrentSystem,
    string CurrentName,
    ActiveShipment? Ship,
    bool Underway,
    string Voyage,
    IReadOnlyList<BerthOffer> BerthOffers,
    IReadOnlyList<CaptainJobBoard.SpotCandidate> Spot,
    IReadOnlyList<CaptainJobBoard.CharterCandidate> Charters,
    IReadOnlyList<CaptainJobBoard.MarketLot> Market,
    decimal DockStock,
    MeshCaptainInbox.Snapshot MeshSnap,
    bool InFtl,
    string HoldLine,
    IReadOnlyList<string> ManifestLines,
    IReadOnlyList<StarMapEdge> UnderwayRoute,
    IReadOnlyList<StarMapPoint> MapPoints,
    IReadOnlyList<StarMapEdge> MapEdges,
    IReadOnlyDictionary<string, CampaignBriefingModel.HubDetail> HubDetails,
    IReadOnlyList<FeedLine> Feed,
    int LifeHits,
    IReadOnlyList<ScorecardRow> ScoreRows,
    string Decision,
    HullFinance Finance,
    string Standing,
    CaptainCoach.Advice Advice,
    IReadOnlyList<MetricRow> Registry,
    IReadOnlyList<MetricRow> Money,
    IReadOnlyList<MetricRow> AgentRows,
    bool Standby,
    bool DockedIdle,
    string? SuggestedTravel,
    string? TravelTarget,
    string? ManifestOrigin,
    bool ManifestAtDock,
    IReadOnlyList<string> RouteIds,
    double ShipX,
    double ShipY,
    bool ShipVis);

  private static BridgeAssembly CollectAssembly(CampaignRunner.LiveSession session)
  {
    var core = CollectCoreState(session);
    var freight = CollectFreightIntel(session, core.Sim, core.Ids, core.Profile, core.CurrentSystem);
    var map = CollectMapState(session, core, freight.DockStock);
    var metrics = CollectMetricsState(session, core, map.MeshSnap, map.InFtl);
    var nav = CollectNavigationState(session, core, freight.SuggestedTravel, map.UnderwayRoute, core.Ship, map.Points);

    return new BridgeAssembly(
      session, core.Sim, core.Ids, core.Day, core.Entry, core.Cash, core.Profile, core.CurrentSystem,
      core.CurrentName, core.Ship, core.Underway, core.Voyage,
      freight.BerthOffers, freight.Spot, freight.Charters, freight.Market, freight.DockStock,
      map.MeshSnap, map.InFtl, map.Hold, map.ManifestLines, map.UnderwayRoute, map.Points, map.Edges,
      map.HubDetails, map.Feed, metrics.LifeHits, metrics.ScoreRows, metrics.Decision, metrics.Finance,
      metrics.Standing, metrics.Advice, metrics.Registry, metrics.Money, metrics.AgentRows,
      metrics.Standby, metrics.DockedIdle, freight.SuggestedTravel, nav.TravelTarget, nav.ManifestOrigin,
      nav.ManifestAtDock, nav.RouteIds, nav.ShipX, nav.ShipY, nav.ShipVis);
  }

  private readonly record struct CoreBridgeState(
    EconomySimulation Sim,
    CampaignWorld.Ids Ids,
    int Day,
    ShipRegistryEntry? Entry,
    decimal Cash,
    TransitProfile Profile,
    string CurrentSystem,
    string CurrentName,
    ActiveShipment? Ship,
    bool Underway,
    string Voyage);

  private static CoreBridgeState CollectCoreState(CampaignRunner.LiveSession session)
  {
    var sim = session.Sim;
    var ids = session.Ids;
    if (session.Player.Enabled)
      MeshBoardUnlock.Sync(session.Player, session.Milestones);

    var day = sim.State.Clock.Date.DayIndex;
    var entry = ids.Registry.TryGet(ids.Carrier);
    var cash = sim.State.World.Ledgers.TryGetValue(ids.Carrier, out var led)
      ? led.Cash.Amount
      : 0m;
    var profile = session.Player.DefaultProfile;
    var currentSystem = session.CurrentSystemId;
    var currentName = ids.Sites.TryGetValue(currentSystem, out var site) ? site.Hub.Name : currentSystem;
    var ship = sim.State.World.Shipments.FirstOrDefault(s =>
      !s.IsLegacy && s.FirmId.Equals(ids.Carrier) && s.Status == ShipmentStatus.InTransit);
    var underway = ship is not null;
    var voyage = BuildVoyageLine(ids, ship, currentName, currentSystem, day, entry);
    return new CoreBridgeState(sim, ids, day, entry, cash, profile, currentSystem, currentName, ship, underway, voyage);
  }

  private readonly record struct MapBridgeState(
    MeshCaptainInbox.Snapshot MeshSnap,
    bool InFtl,
    string Hold,
    IReadOnlyList<string> ManifestLines,
    IReadOnlyList<StarMapEdge> UnderwayRoute,
    IReadOnlyList<StarMapPoint> Points,
    IReadOnlyList<StarMapEdge> Edges,
    IReadOnlyDictionary<string, CampaignBriefingModel.HubDetail> HubDetails,
    IReadOnlyList<FeedLine> Feed);

  private static MapBridgeState CollectMapState(
    CampaignRunner.LiveSession session,
    CoreBridgeState core,
    decimal dockStock)
  {
    var meshSnap = MeshCaptainInbox.ForCaptain(core.Ids.Mesh);
    var inFtl = MeshMailboxSync.IsInFtl(core.Ship);
    var (hold, manifestLines) = BuildHoldAndManifest(session, dockStock);
    var underwayRoute = core.Ship is null
      ? Array.Empty<StarMapEdge>()
      : RouteHighlight.FromShipment(core.Ids, core.Sim.State.World, core.Ship);
    var (points, edges, hubDetails) = CaptainMapProjection.Build(core.Ids);
    var feed = BuildFeed(session, meshSnap, inFtl);
    return new MapBridgeState(meshSnap, inFtl, hold, manifestLines, underwayRoute, points, edges, hubDetails, feed);
  }

  private readonly record struct MetricsBridgeState(
    int LifeHits,
    IReadOnlyList<ScorecardRow> ScoreRows,
    string Decision,
    HullFinance Finance,
    string Standing,
    CaptainCoach.Advice Advice,
    IReadOnlyList<MetricRow> Registry,
    IReadOnlyList<MetricRow> Money,
    IReadOnlyList<MetricRow> AgentRows,
    bool Standby,
    bool DockedIdle);

  private static MetricsBridgeState CollectMetricsState(
    CampaignRunner.LiveSession session,
    CoreBridgeState core,
    MeshCaptainInbox.Snapshot meshSnap,
    bool inFtl)
  {
    var lifeHits = LifeMoments.Count(session.Milestones);
    var scoreRows = LifeMoments.Score(session.Milestones)
      .Select(s => new ScorecardRow(s.Kind, s.Hits, s.Hook))
      .ToList();
    var decision = session.Agents.CarrierPulse.LastDecision;
    var finance = BuildHullFinance(core.Sim, core.Ids, core.Entry, core.Cash, core.Underway, core.Day, session);
    var standing = core.Entry?.StandingLabel ?? "—";
    var advice = CaptainCoach.For(session);
    var registry = core.Ids.Registry.Entries
      .OrderBy(e => e.RegistryName)
      .Select(e => new MetricRow(
        e.RegistryName,
        e.StandingLabel,
        $"life {e.LifeFraction * 100m:0}% · P/S/Std {e.PriorityLegs}/{e.SlowLegs}/{e.StandardLegs}"))
      .ToList();
    var money = BuildMoneyRows(session, core.Ids, core.Cash, standing, finance.EscrowPending, finance.RepScore, meshSnap, inFtl);
    var agentRows = BuildAgentRows(session, decision);
    var standby = session.Player.Opportunities?.ActiveStandbyTramp?.Equals(core.Ids.Carrier) == true;
    var dockedIdle = !core.Underway
                     && !core.Sim.State.World.PendingPlanShipments.Any(p => p.FirmId.Equals(core.Ids.Carrier))
                     && !core.Sim.State.World.PendingPlanRepositions.Any(p => p.FirmId.Equals(core.Ids.Carrier));
    return new MetricsBridgeState(
      lifeHits, scoreRows, decision, finance, standing, advice, registry, money, agentRows, standby, dockedIdle);
  }

  private readonly record struct NavBridgeState(
    string? TravelTarget,
    string? ManifestOrigin,
    bool ManifestAtDock,
    IReadOnlyList<string> RouteIds,
    double ShipX,
    double ShipY,
    bool ShipVis);

  private static NavBridgeState CollectNavigationState(
    CampaignRunner.LiveSession session,
    CoreBridgeState core,
    string? suggestedTravel,
    IReadOnlyList<StarMapEdge> underwayRoute,
    ActiveShipment? ship,
    IReadOnlyList<StarMapPoint> points)
  {
    var travelTarget = ResolveTravelTarget(session, core.CurrentSystem, suggestedTravel);
    var manifestOrigin = session.Player.Manifest.Lots.Count > 0
      ? session.Player.Manifest.Lots[0].OriginSystemId
      : null;
    var manifestAtDock = string.IsNullOrEmpty(manifestOrigin)
      || manifestOrigin.Equals(core.CurrentSystem, StringComparison.OrdinalIgnoreCase);
    var routeIds = BuildRouteSystemIds(core.Ids, core.CurrentSystem, travelTarget, underwayRoute);
    var (shipX, shipY, shipVis) = ShipMapPose.Compute(core.Ids, core.Sim.State.World, core.CurrentSystem, ship, points);
    return new NavBridgeState(travelTarget, manifestOrigin, manifestAtDock, routeIds, shipX, shipY, shipVis);
  }

  private readonly record struct FreightIntel(
    IReadOnlyList<BerthOffer> BerthOffers,
    IReadOnlyList<CaptainJobBoard.SpotCandidate> Spot,
    IReadOnlyList<CaptainJobBoard.CharterCandidate> Charters,
    IReadOnlyList<CaptainJobBoard.MarketLot> Market,
    decimal DockStock,
    string? SuggestedTravel);

  private static FreightIntel CollectFreightIntel(
    CampaignRunner.LiveSession session,
    EconomySimulation sim,
    CampaignWorld.Ids ids,
    TransitProfile profile,
    string currentSystem)
  {
    var spotBoard = CaptainJobBoard.ListSpot(
      sim, ids, profile, currentSystem, dockOnly: session.Player.DockBoardOnly, mesh: ids.Mesh);
    var live = CaptainJobBoard.ListLiveFreight(sim, ids, profile, currentSystem, take: 24);
    var suggestedTravel = live.FirstOrDefault(s => !s.AtOrigin && s.Margin > 0m)?.OriginSystemId;
    var (berthOffers, spot) = BerthOfferBoard.Build(
      spotBoard, live, dockBoardOnly: session.Player.DockBoardOnly);
    var charters = CaptainJobBoard.ListCharters(sim, ids, session.Player, currentSystem);
    var market = CaptainJobBoard.ListMarket(sim, ids, currentSystem);
    var dockStock = CaptainJobBoard.DockStock(sim, ids, currentSystem);
    return new FreightIntel(berthOffers, spot, charters, market, dockStock, suggestedTravel);
  }

  private static (string HoldLine, IReadOnlyList<string> ManifestLines) BuildHoldAndManifest(
    CampaignRunner.LiveSession session,
    decimal dockStock)
  {
    var manifestLines = session.Player.Manifest.Lots
      .Select(l =>
        $"{l.SkuLabel} → {l.DestSystemId} ×{l.Quantity:0} · pay {l.DestBid * l.Quantity:0} · lift {l.LiftLimit * l.Quantity:0} [{l.Profile}]")
      .ToList();
    var room = Math.Max(0m, CampaignWorld.HullCargoCapacity - session.Player.Manifest.Used - dockStock);
    var hold =
      $"hold manifest {session.Player.Manifest.Used:0}/{CampaignWorld.HullCargoCapacity:0} · dock stock {dockStock:0} · room {room:0}";
    return (hold, manifestLines);
  }

  private static string DecisionWithLevy(CampaignRunner.LiveSession session, string decision)
  {
    var note = HaulQuote.LevyOutcome(session.Player, session.CurrentSystemId, session.Sim.State.Clock.Date.DayIndex);
    if (string.IsNullOrWhiteSpace(note) || decision.Contains("levy", StringComparison.OrdinalIgnoreCase))
      return decision;
    return $"{decision} {note}";
  }

  private static CaptainBridgeModel Assemble(BridgeAssembly a)
  {
    var session = a.Session;
    var sim = a.Sim;
    var ids = a.Ids;
    var finance = a.Finance;
    return new CaptainBridgeModel
    {
      SubtitleLine =
        $"{CampaignWorld.PlayerMasterLabel} · day {a.Day} · {DurationArg.Format(session.HoursDone)}/{DurationArg.Format(session.RequestedHours)} · {session.PaceLine} · intel {(session.Player.DockBoardOnly ? "dock" : "mesh")}",
      HashLine = session.PreferMaxSpeedThroughput
        ? $"hash — · systems {ids.Bridge.Hubs.Count} · {CampaignWorld.PlayerFlavorId}"
        : $"hash {sim.State.Hash:X16} · systems {ids.Bridge.Hubs.Count} · {CampaignWorld.PlayerFlavorId}",
      VoyageLine = a.Voyage,
      HoldLine = a.HoldLine,
      HullLine = finance.HullLine,
      StandingLine = a.Standing,
      CashLine = $"{a.Cash:0.####}",
      RunwayLine = finance.RunwayLine,
      RunwayDays = finance.RunwayDays,
      DailyPremium = finance.Premium,
      ReputationScore = finance.RepScore,
      EscrowClockLine = finance.EscrowClock,
      EscrowPending = finance.EscrowPending,
      ArrivalLine = session.Player.ArrivalNote ?? "",
      StandingHint = HaulQuote.StandingCopy(finance.RepScore),
      ElectiveOverhaul = session.Ids.Registry.TryGet(session.Ids.Carrier) is { OverhaulDue: true, BurnedOut: false },
      DecisionLine = DecisionWithLevy(session, string.IsNullOrWhiteSpace(session.Player.ArrivalNote) ? a.Decision : session.Player.ArrivalNote),
      CoachLine = a.Advice.CoachLine,
      SoftFailLine = a.Advice.SoftFailEnrichment,
      SurvivalLine = TrampSurvival.FormatLine(
        session.Player.LastSurvival ?? TrampSurvival.Capture(ids),
        session.Player.LastTrampMode,
        session.Player.LastTrampWon,
        session.Player.LastTrampLost,
        a.Day,
        ids),
      MeshLine = a.InFtl
        ? "mesh offline · FTL — no node link"
        : $"mesh inbox {a.MeshSnap.FeedInboxCount} · emergency {a.MeshSnap.EmergencyCount} · mesh digests {a.MeshSnap.SpotDigestCount} · push {a.MeshSnap.MailboxPushCount}",
      CurrentSystemId = a.CurrentSystem,
      CurrentSystemName = a.CurrentName,
      Underway = a.Underway,
      Profile = a.Profile,
      MapPoints = a.MapPoints,
      MapEdges = a.MapEdges,
      UnderwayRoute = a.UnderwayRoute,
      HubDetails = a.HubDetails,
      Feed = a.Feed,
      Scorecard = a.ScoreRows,
      ScorecardTitle = $"Life moments {a.LifeHits}/{LifeMoments.Kinds.Length}",
      SpotJobs = a.Spot,
      BerthOffers = a.BerthOffers,
      MeshBoardUnlocked = session.Player.MeshBoardUnlocked,
      Charters = a.Charters,
      MarketLots = a.Market,
      Exchange = a.Session.Player is { Enabled: true, Autopilot: false }
        ? a.Session.Player.Exchange.Project(a.Session, !a.DockedIdle)
        : null,
      ManifestLines = a.ManifestLines,
      ManifestUsed = session.Player.Manifest.Used,
      DockStock = a.DockStock,
      RegistryRows = a.Registry,
      MoneyRows = a.Money,
      AgentRows = a.AgentRows,
      StandbyOffer = a.Standby,
      SoftFail = session.Player.SoftFailRaised,
      Day = a.Day,
      Complete = session.IsComplete,
      DockedIdle = a.DockedIdle,
      LastAction = session.Player.LastAction,
      TravelTargetSystemId = !a.ManifestAtDock && !string.IsNullOrEmpty(a.ManifestOrigin)
        ? a.ManifestOrigin
        : a.TravelTarget,
      SuggestedTravelSystemId = a.SuggestedTravel,
      RouteSystemIds = a.RouteIds,
      ManifestAtCurrentDock = a.ManifestAtDock,
      ManifestOriginSystemId = a.ManifestOrigin,
      ShipMapX = a.ShipX,
      ShipMapY = a.ShipY,
      ShipMapVisible = a.ShipVis,
      IntentStackLines = session.Player.IntentStack.FormatLines(),
      AttentionLine = SessionClock.FormatAttention(session.Player.Attention),
      SimSpeedScale = session.Player.SimSpeedScale,
      GameHoursPerRealMinute = session.GameHoursPerRealMinute,
      SessionGameHoursPerRealMinute = session.SessionGameHoursPerRealMinute,
      PaceLine = session.PaceLine,
    };
  }

  private static string BuildVoyageLine(
    CampaignWorld.Ids ids,
    ActiveShipment? ship,
    string currentName,
    string currentSystem,
    int day,
    ShipRegistryEntry? entry)
  {
    string voyage;
    if (ship is null)
      voyage = $"DOCK · {currentName} ({currentSystem})";
    else if (ship.Quantity.Value <= 0m)
      voyage =
        $"REPOSITION · {ship.Phase} @ {HubLabel(ids, ship.CurrentHubId)} · [{ship.TransitProfile}]";
    else
      voyage =
        $"UNDERWAY · {CampaignWorld.SkuLabel(ship.ProductId, ids)} ×{ship.Quantity.Value:0} · {ship.Phase} @ {HubLabel(ids, ship.CurrentHubId)} · [{ship.TransitProfile}]";

    if (ship is null
        && day <= CampaignWorld.LienServiceGraceDays
        && entry is { LienPrincipal: > 0.05m })
    {
      var left = Math.Max(0, CampaignWorld.LienServiceGraceDays - day);
      voyage += $" · Lien in {left} days";
    }

    return voyage;
  }

  private static List<FeedLine> BuildFeed(
    CampaignRunner.LiveSession session,
    MeshCaptainInbox.Snapshot meshSnap,
    bool inFtl)
  {
    var feed = new List<FeedLine>();
    if (inFtl)
    {
      feed.Add(new FeedLine(
        "vox.mesh",
        "Mesh offline · FTL — no node link until in-system",
        "mesh"));
      if (session.LastBridge is { Feed: { Count: > 0 } prevFeed })
      {
        foreach (var line in prevFeed)
        {
          if (line.Voice.Equals("vox.mesh", StringComparison.OrdinalIgnoreCase)
              && line.Text.Contains("Mesh offline", StringComparison.OrdinalIgnoreCase))
          {
            continue;
          }

          feed.Add(line);
        }
      }

      return feed;
    }

    foreach (var subject in meshSnap.RecentSubjects.Take(6))
      feed.Add(new FeedLine("vox.mesh", subject, "mesh"));

    if (!session.Player.DockBoardOnly)
    {
      feed.Add(new FeedLine(
        "vox.mesh",
        $"Mesh intel is delayed · inbox {meshSnap.FeedInboxCount} · digests {meshSnap.SpotDigestCount}",
        "mesh"));
    }

    foreach (var m in session.Milestones.Entries.OrderBy(e => e.Day).ThenBy(e => e.Kind).TakeLast(40))
    {
      var vox = VoxBank.ForMilestone(m.Kind, m.Detail);
      feed.Add(new FeedLine(vox.Voice, vox.Text, $"d{m.Day}"));
    }

    return feed;
  }

  private readonly record struct HullFinance(
    decimal Premium,
    decimal RunwayDays,
    string RunwayLine,
    decimal RepScore,
    decimal EscrowPending,
    string EscrowClock,
    string HullLine);

  private static HullFinance BuildHullFinance(
    EconomySimulation sim,
    CampaignWorld.Ids ids,
    ShipRegistryEntry? entry,
    decimal cash,
    bool underway,
    int day,
    CampaignRunner.LiveSession session)
  {
    var listPremium = entry is null ? 0m : ids.Registry.QuotePremiumDue(entry);
    var operating = InsurancePulse.IsOperating(sim.State.World, ids.Carrier);
    var premium = operating
      ? listPremium
      : listPremium * CampaignWorld.IdleStandingPremiumFactor;
    var premiumHint = operating ? $"{premium:0.#}/d" : $"{premium:0.#}/d idle";
    var payable = entry?.PremiumPayable ?? 0m;
    var runwayDays = premium > 0.05m
      ? Math.Round(cash / premium, 1, MidpointRounding.AwayFromZero)
      : 999m;
    var runwayLine = premium > 0.05m
      ? $"~{runwayDays:0.#}d runway @ {premiumHint}"
      : "runway —";
    var repScore = ids.Reputation.Get(ids.Carrier);
    var escrowPending = ids.Escrow.OpenPrincipalFor(ids.Carrier);
    if (escrowPending < 0.5m && session.Player.Manifest.Lots.Count > 0)
      escrowPending = session.Player.Manifest.Lots.Sum(l => l.DestBid * l.Quantity);

    var escrowAge = ids.Escrow.OpenAgeDays(ids.Carrier, day);
    var escrowClock = escrowPending > 0.5m
      ? (underway
        ? $"CCA pending {escrowPending:0} · day {escrowAge} underway"
        : $"CCA staged ~{escrowPending:0} · opens on sail")
      : "";
    var lifeRemain = entry is null ? 0m : Math.Clamp((1m - entry.LifeFraction) * 100m, 0m, 100m);
    var hull = entry is null
      ? "—"
      : payable > 0.05m
        ? $"life {lifeRemain:0}% · premium {premiumHint} · payable {payable:0.#} · lien {entry.LienPrincipal:0} · OH {entry.OverhaulCount}"
        : $"life {lifeRemain:0}% · premium {premiumHint} · lien {entry.LienPrincipal:0} · OH {entry.OverhaulCount}";
    if (!string.IsNullOrEmpty(escrowClock))
      hull += $"\n{escrowClock}";

    return new HullFinance(premium, runwayDays, runwayLine, repScore, escrowPending, escrowClock, hull);
  }

  private static List<MetricRow> BuildMoneyRows(
    CampaignRunner.LiveSession session,
    CampaignWorld.Ids ids,
    decimal cash,
    string standing,
    decimal escrowPending,
    decimal repScore,
    MeshCaptainInbox.Snapshot meshSnap,
    bool inFtl) =>
  [
    new(CampaignWorld.PlayerHullName, $"{cash:0}", standing),
    new("Ops liquid", $"{session.Credits.LiquidStock:0}"),
    new("Claims / load", $"{ids.Registry.ClaimsPaid:0} / {ids.Registry.ActuarialLoad:0.##}"),
    new("Escrow open", escrowPending > 0.5m
      ? $"{ids.Escrow.OpenCount} · CCA {escrowPending:0}"
      : $"{ids.Escrow.OpenCount}"),
    new("Reputation", $"{repScore:0}"),
    new("Mesh inbox", inFtl
      ? "offline · FTL"
      : $"{meshSnap.FeedInboxCount} · em {meshSnap.EmergencyCount} · digests {meshSnap.SpotDigestCount}"),
  ];

  private static List<MetricRow> BuildAgentRows(CampaignRunner.LiveSession session, string decision) =>
  [
    new(CampaignWorld.PlayerHullName, decision),
    new("Mining", session.Agents.Mining.LastDecision),
    new("Industry", session.Agents.Industry.LastDecision),
    new("Station", session.Agents.Station.LastDecision),
    new("Mega", session.Agents.MegaHauler.LastDecision),
  ];

  private static string? ResolveTravelTarget(
    CampaignRunner.LiveSession session,
    string currentSystem,
    string? suggestedTravel)
  {
    var travelTarget = session.Player.TravelTargetSystemId;
    if (string.IsNullOrEmpty(travelTarget)
        || travelTarget.Equals(currentSystem, StringComparison.OrdinalIgnoreCase))
    {
      travelTarget = suggestedTravel;
      if (!string.IsNullOrEmpty(suggestedTravel))
        session.Player.TravelTargetSystemId = suggestedTravel;
    }

    return travelTarget;
  }

  private static List<string> BuildRouteSystemIds(
    CampaignWorld.Ids ids,
    string currentSystem,
    string? travelTarget,
    IReadOnlyList<StarMapEdge> underwayRoute)
  {
    var routeIds = new List<string>();
    if (underwayRoute.Count > 0)
    {
      foreach (var e in underwayRoute)
      {
        if (routeIds.Count == 0) routeIds.Add(e.FromId);
        routeIds.Add(e.ToId);
      }
    }
    else if (!string.IsNullOrEmpty(travelTarget))
    {
      foreach (var e in RouteHighlight.BetweenSystems(ids, currentSystem, travelTarget))
      {
        if (routeIds.Count == 0) routeIds.Add(e.FromId);
        routeIds.Add(e.ToId);
      }
    }

    return routeIds;
  }

  private static string HubLabel(CampaignWorld.Ids ids, TransportHubId hubId)
  {
    foreach (var s in ids.Sites.Values)
    {
      if (s.Hub.HubId.Equals(hubId))
      {
        return s.Hub.Name;
      }
    }

    return "?";
  }
}
