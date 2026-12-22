using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.Agent.Protocol;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Agent.Core;
using SinsOfACapitalismTycoon.Universe;

namespace SinsOfACapitalismTycoon.Ui;

internal sealed partial class MobileView
{
  private readonly MobileNavController _nav = new();
  private readonly Button _back = new();
  private readonly TextBlock _phaseTitle = new();
  private readonly StackPanel _phaseBody = new() { Spacing = 8 };
  private readonly StackPanel _bottomNav = new();
  private readonly StackPanel _settlementActions = new() { Spacing = 8 };
  private string? _mapDestinationFilter;
  private TrampContractBoard.BoardResult? _contractBoard;
  private int _contractFilter; // 0 all, 1 cargo, 2 pax, 3 mixed
  private bool _wasUnderway;

  /// <summary>Android / chrome back. Settlement and children return toward Dock.</summary>
  public bool TryHandleBack()
  {
    if (_receiptOpen || _nav.Current == MobilePhase.Settlement)
    {
      DismissSettlementToDock();
      return true;
    }

    // Station-market arrival / sale review is a modal over Dock — never exit the app.
    if (!_reviewedSale && _session?.Player.Exchange.Receipt is not null
        && _session.LastBridge is { DockedIdle: true, Underway: false })
    {
      _reviewedSale = true;
      _tradeMath = false;
      _nav.ResetToDock();
      PersistNav();
      Refresh();
      return true;
    }

    if (_session?.LastBridge is { DockedIdle: true, Exchange.Cargo: not null, Exchange.Sale: not null })
    {
      // Arrival sell-or-hold screen: back returns to Dock hub without forcing a sale.
      _nav.ResetToDock();
      _showOnward = false;
      PersistNav();
      Refresh();
      return true;
    }

    if (!_nav.TryHandleBack())
      return false;

    PersistNav();
    Refresh();
    return true;
  }

  private void DismissSettlementToDock()
  {
    _receiptDismissed = true;
    _receiptOpen = false;
    if (_session is not null)
      _session.Player.ArrivalNote = "";
    _nav.ResetToDock();
    PersistNav();
    Refresh();
  }

  private void PersistNav()
  {
    if (_session is not null)
      _session.Player.MobileNavState = _nav.Serialize();
  }

  private void RestoreNav()
  {
    if (_session is not null)
      _nav.Restore(_session.Player.MobileNavState);
  }

  private Control BuildPhaseChrome(Control scrollBody)
  {
    ConfigureButton(_back, "← Back", "calypso.back", CalypsoButtonKind.Quiet, () => _ = TryHandleBack());
    _back.HorizontalAlignment = HorizontalAlignment.Left;
    _back.MinWidth = 88;
    AgentProperties.SetId(_back, "calypso.back", AgentRoleNames.Button);
    AutomationProperties.SetName(_back, "Back");

    _phaseTitle.FontSize = 20;
    _phaseTitle.FontWeight = FontWeight.SemiBold;
    _phaseTitle.Foreground = HaulChrome.SkyInk;
    AgentProperties.SetId(_phaseTitle, "calypso.phaseTitle", AgentRoleNames.Other);

    var headerRow = new Grid
    {
      ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
      Children = { _back },
    };
    Grid.SetColumn(_back, 0);
    headerRow.Children.Add(_phaseTitle);
    Grid.SetColumn(_phaseTitle, 1);

    BuildBottomNav();

    var root = new Grid
    {
      RowDefinitions = new RowDefinitions("Auto,*,Auto"),
      Children = { HaulChrome.Starfield() },
    };
    var chrome = new StackPanel
    {
      Margin = new Thickness(12, 12, 12, 0),
      Spacing = 6,
      Children = { headerRow },
    };
    Grid.SetRow(chrome, 0);
    root.Children.Add(chrome);

    Grid.SetRow(scrollBody, 1);
    root.Children.Add(scrollBody);

    var bottom = new Border
    {
      Background = GraphicalProfile.SurfaceBrush,
      BorderBrush = GraphicalProfile.BorderBrush,
      BorderThickness = new Thickness(0, 1, 0, 0),
      Padding = new Thickness(6, 6, 6, 10),
      Child = _bottomNav,
    };
    Grid.SetRow(bottom, 2);
    root.Children.Add(bottom);
    return root;
  }

  private void BuildBottomNav()
  {
    _bottomNav.Orientation = Orientation.Horizontal;
    _bottomNav.Spacing = 4;
    _bottomNav.HorizontalAlignment = HorizontalAlignment.Stretch;
    void Tab(string label, string id, MobilePhase phase)
    {
      var button = new Button();
      ConfigureButton(button, label, id, CalypsoButtonKind.Quiet, () => OpenHubPhase(phase));
      button.MinHeight = 44;
      button.FontSize = 13;
      button.Padding = new Thickness(8, 6);
      button.HorizontalAlignment = HorizontalAlignment.Stretch;
      _bottomNav.Children.Add(button);
    }

    Tab("Dock", "calypso.nav.dock", MobilePhase.Dock);
    Tab("Map", "calypso.nav.map", MobilePhase.Map);
    Tab("Jobs", "calypso.nav.jobs", MobilePhase.Jobs);
    Tab("Ship", "calypso.nav.ship", MobilePhase.Ship);
    Tab("Ledger", "calypso.nav.ledger", MobilePhase.Ledger);
    // Narrow phones clip the fifth tab when padding is large — keep labels compact.
    foreach (var child in _bottomNav.Children)
    {
      if (child is Button tab)
      {
        tab.FontSize = 12;
        tab.Padding = new Thickness(4, 6);
        tab.MinWidth = 0;
      }
    }
  }

  private void PresentPhase(CaptainBridgeModel bridge)
  {
    SyncVoyagePhase(bridge);

    _back.IsVisible = _nav.CanGoBack || _nav.Current is MobilePhase.Settlement or MobilePhase.InFlight;
    _phaseTitle.Text = _nav.Current switch
    {
      MobilePhase.Settlement => "Voyage settled",
      MobilePhase.InFlight => bridge.Underway
        ? $"In transit · {bridge.CurrentSystemName}"
        : "Ready to cast off",
      MobilePhase.Dock => bridge.DockedIdle
        ? $"Docked at {bridge.CurrentSystemName}"
        : bridge.Underway ? $"Underway · {bridge.CurrentSystemName}" : bridge.CurrentSystemName,
      // Map chrome title matches the Dock hub verb; body must be surveyed routes, not Contracts.
      MobilePhase.Map => MobileDockHubActions.ExploreSystems,
      MobilePhase.Market => "Station market",
      MobilePhase.Jobs => MobileNavController.Label(MobilePhase.Jobs),
      MobilePhase.Ship => "Ship status",
      MobilePhase.Ledger => "Ledger & finances",
      MobilePhase.Departure => "Confirm departure",
      _ => MobileNavController.Label(_nav.Current),
    };
    AutomationProperties.SetName(_phaseTitle, _phaseTitle.Text);

    // Bottom-nav highlight
    var tabs = new[] { MobilePhase.Dock, MobilePhase.Map, MobilePhase.Jobs, MobilePhase.Ship, MobilePhase.Ledger };
    for (var i = 0; i < _bottomNav.Children.Count && i < tabs.Length; i++)
    {
      if (_bottomNav.Children[i] is Button button)
      {
        var active = _nav.Current == tabs[i]
                     || (_nav.Current == MobilePhase.Settlement && tabs[i] == MobilePhase.Dock)
                     || (_nav.Current == MobilePhase.InFlight && tabs[i] == MobilePhase.Dock);
        if (_nav.Current == MobilePhase.Market)
          active = tabs[i] == MobilePhase.Dock;
        CalypsoTheme.StyleButton(button, active ? CalypsoButtonKind.Secondary : CalypsoButtonKind.Quiet);
      }
    }

    // Dock hub buttons live only on Dock. Other phases must clear them so Jobs/Contracts
    // cannot keep a stale "Explore systems" action that looks like it owns the board.
    if (_nav.Current != MobilePhase.Dock && _nav.Current != MobilePhase.Settlement)
      ClearHubActionHost();

    switch (_nav.Current)
    {
      case MobilePhase.Settlement:
        PresentSettlement(bridge);
        break;
      case MobilePhase.InFlight:
        PresentInFlight(bridge);
        break;
      case MobilePhase.Map:
        PresentMap(bridge);
        break;
      case MobilePhase.Jobs:
        PresentJobs(bridge);
        break;
      case MobilePhase.Ship:
        PresentShip(bridge);
        break;
      case MobilePhase.Ledger:
        PresentLedger(bridge);
        break;
      case MobilePhase.Departure:
        PresentDeparture(bridge);
        break;
      case MobilePhase.Market:
        ClearHubActionHost();
        // Exchange panel already owns market UI when _showCharters is false.
        break;
      default:
        PresentDockActions(bridge);
        break;
    }
  }

  private void ClearHubActionHost()
  {
    _phaseBody.Children.Clear();
    _settlementActions.IsVisible = false;
  }

  /// <summary>
  /// Single hub navigation entry: Explore systems → Map, Jobs → Jobs/Contracts, etc.
  /// Dismisses settlement receipt so ShowReceipt cannot steal the destination phase.
  /// </summary>
  private void OpenHubPhase(MobilePhase phase)
  {
    _receiptDismissed = true;
    _receiptOpen = false;
    if (MobileDockHubActions.IsJobsPhase(phase))
      _showCharters = true;
    else if (phase is MobilePhase.Map or MobilePhase.Market or MobilePhase.Dock)
      _showCharters = false;

    _nav.Navigate(phase);
    PersistNav();
    Refresh();
  }

  private void OpenHubLabel(string hubLabel) =>
    OpenHubPhase(MobileDockHubActions.PhaseFor(hubLabel));

  private void SyncVoyagePhase(CaptainBridgeModel bridge)
  {
    if (bridge.Underway)
    {
      _wasUnderway = true;
      if (_nav.Current != MobilePhase.InFlight)
        _nav.OpenInFlight();
      return;
    }

    if (_nav.Current == MobilePhase.InFlight && bridge.DockedIdle && _session is not null)
    {
      var target = _session.Player.TravelTargetSystemId;
      var atTarget = !string.IsNullOrWhiteSpace(target)
                     && target.Equals(bridge.CurrentSystemId, StringComparison.OrdinalIgnoreCase);
      var queued = _session.Player.Orders.Count > 0
                   || _session.NeedsVoyageBeat();
      // Still waiting to cast off at the origin.
      if (!_wasUnderway && !atTarget)
        return;

      if (!queued)
      {
        _wasUnderway = false;
        _session.Player.VoyageFastForward = false;
        _session.Player.TravelTargetSystemId = null;
        if (string.IsNullOrWhiteSpace(bridge.ArrivalLine))
          _nav.ResetToDock();
      }

      return;
    }

    if (!_wasUnderway || !bridge.DockedIdle)
      return;

    _wasUnderway = false;
    if (_session is not null)
      _session.Player.VoyageFastForward = false;
    if (_nav.Current == MobilePhase.InFlight && string.IsNullOrWhiteSpace(bridge.ArrivalLine))
      _nav.ResetToDock();
  }

  private void BeginEmptyVoyage(string destSystemId)
  {
    if (_session is null)
      return;

    var dest = destSystemId.Trim();
    var bridge = _session.LastBridge ?? _session.CaptureBridge();
    if (!bridge.DockedIdle)
    {
      SetFeedback("Hull busy — wait for dock", ok: false);
      _receipt.IsVisible = true;
      return;
    }

    if (dest.Equals(bridge.CurrentSystemId, StringComparison.OrdinalIgnoreCase))
    {
      SetFeedback("Already at that dock.", ok: false);
      _receipt.IsVisible = true;
      return;
    }

    if (RouteHighlight.BetweenSystems(_session.Ids, bridge.CurrentSystemId, dest).Count == 0)
    {
      SetFeedback($"No route → {dest}", ok: false);
      _receipt.IsVisible = true;
      return;
    }

    // Queue without Continue/interpret so the InFlight beat owns cast-off (no instant teleport).
    _session.Player.VoyageFastForward = false;
    _session.Player.TravelTargetSystemId = dest;
    _session.Player.Orders.Enqueue(new PlayerOrder(
      PlayerOrderKind.TravelTo, DestSystemId: dest, Profile: _session.Player.DefaultProfile));
    _mapDestinationFilter = dest;
    _destination.Text = dest;
    _nav.OpenInFlight();
    PersistNav();
    SetFeedback($"Queued deadhead → {dest}. Cast off to enter FTL.", ok: true);
    _receipt.IsVisible = true;
    Refresh();
  }

  private void CastOffVoyage()
  {
    if (_session is null)
      return;

    _session.Player.VoyageFastForward = false;
    _nav.OpenInFlight();
    PersistNav();
    SetFeedback("Casting off…", ok: true);
    // Wake the hour loop; HardPause voyage pacing pauses again while underway.
    var ordersBefore = Math.Max(0, _session.Player.Orders.Count - 1);
    _session.Continue();
    _session.WaitForOrderDrain(ordersBefore, TimeSpan.FromSeconds(2));
    Refresh();
  }

  private void ContinueVoyageDay()
  {
    if (_session is null)
      return;

    _session.Player.VoyageFastForward = false;
    _session.Continue();
    SetFeedback("Advancing one voyage day…", ok: true);
    Refresh();
  }

  private void ArriveVoyage()
  {
    if (_session is null)
      return;

    // Explicit arrive: keep canonical schedule math, skip mid-hop Continue gates until dock.
    _session.Player.VoyageFastForward = true;
    _session.Continue();
    SetFeedback("Running to arrival…", ok: true);
    Refresh();
  }

  private void PresentInFlight(CaptainBridgeModel bridge)
  {
    _offers.IsVisible = false;
    _accept.IsVisible = false;
    _depart.IsVisible = false;
    _step.IsVisible = false;
    _settlementActions.IsVisible = false;
    _exchangePanel.Children.Clear();
    _phaseBody.Children.Clear();

    var destId = _mapDestinationFilter
                 ?? _session?.Player.TravelTargetSystemId
                 ?? "";
    var card = _session is null || string.IsNullOrWhiteSpace(destId)
      ? null
      : NeighborhoodRouteBoard.ListFrom(
            _session.Sim, _session.Ids, bridge.CurrentSystemId, ParseCash(bridge.CashLine),
            bridge.ManifestUsed, take: 48)
          .FirstOrDefault(c => c.SystemId.Equals(destId, StringComparison.OrdinalIgnoreCase));

    // When underway, origin may no longer list dest as a neighbor — keep last timing text.
    var timing = card?.TimingSummary
                 ?? (string.IsNullOrWhiteSpace(bridge.VoyageLine) ? "FTL schedule active" : bridge.VoyageLine);
    var calc = card?.Calculation ?? "";
    var destName = card?.Name ?? destId;
    if (string.IsNullOrWhiteSpace(destName))
      destName = bridge.Underway ? "destination" : "selected system";

    var status = bridge.Underway
      ? $"In transit · day {bridge.Day} · {bridge.CurrentSystemName}"
      : $"Docked · deadhead queued → {destName}";
    _exchangePanel.Children.Add(Card("Voyage", MarketText(
      $"{status}\n{timing}"
      + (string.IsNullOrWhiteSpace(calc) ? "" : $"\n\n{calc}")
      + $"\n\nHold {bridge.ManifestUsed:0}/{CampaignWorld.HullCargoCapacity:0} · "
      + $"pax {_session?.Player.Passengers.BunksUsed ?? 0} bunks · Cash {bridge.CashLine}")));

    if (!bridge.Underway)
    {
      AddTradeButton("Cast off · enter FTL", "calypso.castOff", CalypsoButtonKind.Primary, CastOffVoyage);
      AddTradeButton("Cancel queue", "calypso.cancelVoyage", CalypsoButtonKind.Quiet, () =>
      {
        if (_session is not null)
        {
          _session.Player.Orders.Clear();
          _session.Player.IntentStack.Clear();
          _session.Player.TravelTargetSystemId = null;
          _session.Player.VoyageFastForward = false;
        }

        _wasUnderway = false;
        _nav.ResetToDock();
        PersistNav();
        Refresh();
      });
      return;
    }

    AddTradeButton("Continue voyage · 1 day", "calypso.continueVoyage", CalypsoButtonKind.Primary, ContinueVoyageDay);
    AddTradeButton("Arrive · run to dock", "calypso.arrive", CalypsoButtonKind.Secondary, ArriveVoyage);
  }

  private void PresentSettlement(CaptainBridgeModel bridge)
  {
    _offers.IsVisible = false;
    _accept.IsVisible = false;
    _depart.IsVisible = false;
    _step.IsVisible = false;
    // Settlement actions stay on the orders sibling host — never reparent into _phaseBody.
    _phaseBody.Children.Clear();
    _settlementActions.Children.Clear();
    _settlementActions.IsVisible = true;

    void SettleButton(string label, string id, CalypsoButtonKind kind, Action action)
    {
      var button = MarketButton(label, id, kind, action);
      AutomationProperties.SetName(button, label);
      AgentProperties.SetId(button, id, AgentRoleNames.Button);
      _settlementActions.Children.Add(button);
    }

    SettleButton("Return to dock", "calypso.returnDock", CalypsoButtonKind.Primary, DismissSettlementToDock);
    SettleButton(MobileDockHubActions.ExploreSystems, "calypso.exploreSystems", CalypsoButtonKind.Secondary,
      () => OpenHubLabel(MobileDockHubActions.ExploreSystems));
    SettleButton("Open route map", "calypso.openMap", CalypsoButtonKind.Quiet,
      () => OpenHubPhase(MobilePhase.Map));
    SettleButton("Market", "calypso.openMarket", CalypsoButtonKind.Quiet,
      () => OpenHubPhase(MobilePhase.Market));
    SettleButton(MobileDockHubActions.Jobs, "calypso.openJobs", CalypsoButtonKind.Quiet,
      () => OpenHubLabel(MobileDockHubActions.Jobs));
    SettleButton("Ship status", "calypso.openShip", CalypsoButtonKind.Quiet,
      () => OpenHubLabel(MobileDockHubActions.Ship));
    SettleButton("Ledger", "calypso.openLedger", CalypsoButtonKind.Quiet,
      () => OpenHubLabel(MobileDockHubActions.Ledger));
    SettleButton("Empty routes…", "calypso.departEmpty", CalypsoButtonKind.Secondary,
      () => OpenHubPhase(MobilePhase.Map));
  }

  private void PresentDockActions(CaptainBridgeModel bridge)
  {
    _settlementActions.IsVisible = false;
    if (bridge.Complete || bridge.Underway || !bridge.DockedIdle)
    {
      ClearHubActionHost();
      return;
    }

    // Hub actions live in _phaseBody (above _exchangePanel) so Explore/Jobs/Ship/Ledger
    // stay text-stable in the accessibility tree without scrolling past market cards.
    _phaseBody.Children.Clear();
    void DockBtn(string label, string id, CalypsoButtonKind kind, Action action)
    {
      var button = MarketButton(label, id, kind, action);
      AutomationProperties.SetName(button, label);
      AgentProperties.SetId(button, id, AgentRoleNames.Button);
      _phaseBody.Children.Add(button);
    }

    DockBtn(MobileDockHubActions.ExploreSystems, "calypso.exploreSystems", CalypsoButtonKind.Secondary,
      () => OpenHubLabel(MobileDockHubActions.ExploreSystems));
    DockBtn(MobileDockHubActions.Jobs, "calypso.openJobs", CalypsoButtonKind.Secondary,
      () => OpenHubLabel(MobileDockHubActions.Jobs));
    DockBtn(MobileDockHubActions.Ship, "calypso.openShip", CalypsoButtonKind.Quiet,
      () => OpenHubLabel(MobileDockHubActions.Ship));
    DockBtn(MobileDockHubActions.Ledger, "calypso.openLedger", CalypsoButtonKind.Quiet,
      () => OpenHubLabel(MobileDockHubActions.Ledger));
    DockBtn("Station market", "calypso.stationMarket", CalypsoButtonKind.Quiet,
      () => OpenHubPhase(MobilePhase.Market));
    // Avoid colliding with map deadhead a11y prefix "Depart empty → …".
    DockBtn("Empty routes…", "calypso.departEmpty", CalypsoButtonKind.Quiet,
      () => OpenHubPhase(MobilePhase.Map));
  }

  private void PresentMap(CaptainBridgeModel bridge)
  {
    _offers.IsVisible = false;
    _accept.IsVisible = false;
    _depart.IsVisible = false;
    _exchangePanel.Children.Clear();
    ClearHubActionHost();
    if (_session is null)
      return;

    var cash = ParseCash(bridge.CashLine);
    var cards = NeighborhoodRouteBoard.ListFrom(
      _session.Sim, _session.Ids, bridge.CurrentSystemId, cash, bridge.ManifestUsed, take: 16);

    // Spatial neighborhood first (visible in portrait without scrolling past a blank), then cards.
    var mapLayout = BuildNeighborhoodMapLayout(bridge, cards);
    _exchangePanel.Children.Add(MobileNeighborhoodMapView.Build(mapLayout, SelectMapDestination));

    _exchangePanel.Children.Add(MarketText(
      $"From {bridge.CurrentSystemName} · {cards.Count} surveyed routes", 18, sky: true));
    foreach (var card in cards)
    {
      var body =
        $"{card.Name}\n{card.TimingSummary}\nFuel {card.FuelCost:0.00} · Tolls {card.Tolls:0.00} · Daily {card.DailyCost:0.00}"
        + $"\n{card.Risk} · Est. arrival cash {card.ExpectedArrivalCash:0.00} · Net {StationExchange.Signed(card.NetAfterCosts)}"
        + $"\n{card.MarketHighlight}\n{card.JobDemand}"
        + (card.CanDepartEmpty ? "" : $"\nBlocked: {card.WhyBlocked}");
      var dest = card.SystemId;
      var selected = _mapDestinationFilter is { } sel
                     && sel.Equals(dest, StringComparison.OrdinalIgnoreCase);
      AddTradeButton(body, $"calypso.route.{dest}",
        selected ? CalypsoButtonKind.Primary
          : card.CanDepartEmpty ? CalypsoButtonKind.Secondary : CalypsoButtonKind.Quiet,
        () => SelectMapDestination(dest),
        enabled: true);
      if (card.CanDepartEmpty)
      {
        AddTradeButton(
          MobileMapDeadhead.VisualDepartEmpty(card.Name),
          $"calypso.deadhead.{dest}",
          CalypsoButtonKind.Primary,
          () => BeginEmptyVoyage(dest),
          accessibleName: MobileMapDeadhead.AccessibleDepartEmpty(card.Name));
      }
      else
      {
        AddTradeButton($"Why this route? · {card.Name}", $"calypso.why.{dest}", CalypsoButtonKind.Quiet, () =>
        {
          SetFeedback(card.Calculation + (string.IsNullOrEmpty(card.WhyBlocked) ? "" : $"\n\n{card.WhyBlocked}"), ok: false);
          _receipt.IsVisible = true;
        });
      }
    }
  }

  private void SelectMapDestination(string systemId)
  {
    if (_session?.LastBridge is { CurrentSystemId: { } here }
        && here.Equals(systemId, StringComparison.OrdinalIgnoreCase))
      return;

    _mapDestinationFilter = systemId;
    _destination.Text = systemId;
    _nav.Navigate(MobilePhase.Departure);
    PersistNav();
    Refresh();
  }

  private MobileNeighborhoodMapLayout.Layout BuildNeighborhoodMapLayout(
    CaptainBridgeModel bridge,
    IReadOnlyList<NeighborhoodRouteBoard.DestinationCard> cards)
  {
    var systems = new List<MobileNeighborhoodMapLayout.SystemInput>();
    var edges = new List<MobileNeighborhoodMapLayout.EdgeInput>();
    if (_session?.Ids.Bridge is not { } network
        || !network.BySystemId.TryGetValue(bridge.CurrentSystemId, out var here))
    {
      return MobileNeighborhoodMapLayout.Project(
        systems, edges, bridge.CurrentSystemId, _mapDestinationFilter);
    }

    systems.Add(new MobileNeighborhoodMapLayout.SystemInput(
      here.SystemId, here.Name, here.Star.Coords.X, here.Star.Coords.Y,
      DistanceLy: 0, Risk: "Current", TradeSignal: false, Reachable: true));

    var selected = _mapDestinationFilter;
    foreach (var card in cards)
    {
      if (!network.BySystemId.TryGetValue(card.SystemId, out var hub))
        continue;
      systems.Add(new MobileNeighborhoodMapLayout.SystemInput(
        hub.SystemId, hub.Name, hub.Star.Coords.X, hub.Star.Coords.Y,
        card.DistanceLy, card.Risk,
        TradeSignal: card.NetAfterCosts > 0m || card.MarketHighlight.Contains("demand", StringComparison.OrdinalIgnoreCase),
        Reachable: card.Reachable));

      var path = RouteHighlight.BetweenSystems(_session.Ids, bridge.CurrentSystemId, card.SystemId);
      if (path.Count == 0)
      {
        edges.Add(new MobileNeighborhoodMapLayout.EdgeInput(
          bridge.CurrentSystemId, card.SystemId,
          BandTag: card.Risk.Contains("Risk", StringComparison.OrdinalIgnoreCase) ? "danger" : "surveyed",
          OnSelectedPath: selected is not null
                          && selected.Equals(card.SystemId, StringComparison.OrdinalIgnoreCase)));
        continue;
      }

      var onSelected = selected is not null
                       && selected.Equals(card.SystemId, StringComparison.OrdinalIgnoreCase);
      foreach (var hop in path)
      {
        edges.Add(new MobileNeighborhoodMapLayout.EdgeInput(
          hop.FromId, hop.ToId,
          BandTag: card.NetAfterCosts > 0m ? "trade" : "surveyed",
          OnSelectedPath: onSelected));
      }
    }

    return MobileNeighborhoodMapLayout.Project(
      systems, edges, bridge.CurrentSystemId, selected,
      width: MobileNeighborhoodMapLayout.DefaultWidth,
      height: MobileNeighborhoodMapLayout.DefaultHeight);
  }

  private void PresentJobs(CaptainBridgeModel bridge)
  {
    ClearHubActionHost();
    _exchangePanel.Children.Clear();
    if (_session is null)
      return;

    _contractBoard = TrampContractBoard.Build(
      _session.Sim, _session.Ids, _session.Player, bridge.CurrentSystemId, _mapDestinationFilter);
    var board = _contractBoard;
    _exchangePanel.Children.Add(MarketText(
      board.Count == 0
        ? "0 contracts at this dock"
        : $"{board.Count} contracts · scroll for the full board",
      18, sky: true));

    var filters = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
    void Filter(string label, int code)
    {
      var button = MarketButton(label, $"calypso.filter.{code}",
        _contractFilter == code ? CalypsoButtonKind.Secondary : CalypsoButtonKind.Quiet,
        () => { _contractFilter = code; Refresh(); });
      button.MinWidth = 72;
      filters.Children.Add(button);
    }
    Filter("All", 0);
    Filter("Cargo", 1);
    Filter("Passengers", 2);
    Filter("Mixed", 3);
    _exchangePanel.Children.Add(filters);

    if (board.Count == 0)
    {
      foreach (var reason in board.ZeroReasons)
        _exchangePanel.Children.Add(Card("Why zero?", MarketText(reason)));
      foreach (var alt in board.Alternatives)
        AddTradeButton(alt, "calypso.zero." + alt.GetHashCode().ToString("x"), CalypsoButtonKind.Quiet, () =>
        {
          if (alt.Contains("Explore", StringComparison.OrdinalIgnoreCase)
              || alt.Contains("map", StringComparison.OrdinalIgnoreCase)
              || alt.Contains("destination", StringComparison.OrdinalIgnoreCase)
              || alt.Contains("empty", StringComparison.OrdinalIgnoreCase))
            OpenHubPhase(MobilePhase.Map);
          else if (alt.Contains("market", StringComparison.OrdinalIgnoreCase))
            OpenHubPhase(MobilePhase.Market);
          else if (alt.Contains("Wait", StringComparison.OrdinalIgnoreCase))
          {
            Execute(AgentActionIds.Step);
            PersistNav();
            Refresh();
          }
        });
      return;
    }

    var visible = board.Offers.Where(o => _contractFilter switch
    {
      1 => o.Kind == TrampContractKind.Cargo,
      2 => o.Kind == TrampContractKind.Passenger,
      3 => o.Kind == TrampContractKind.Mixed,
      _ => true,
    }).ToList();

    foreach (var offer in visible)
    {
      var body =
        $"[{offer.TypeBadge}] {offer.Title}\n{offer.OriginName} → {offer.DestName}"
        + $"\nPayout/fare {offer.Payout:0.00} · after-cost est. {offer.AfterCostEstimate:0.00}"
        + $"\n{offer.CapacityLine}"
        + $"\nDeadline day {offer.DeadlineDay} · priority {offer.Priority}"
        + (offer.IsBlocked ? $"\nBlocked: {offer.BlockReason}" : "")
        + $"\n{offer.Summary}";
      var captured = offer;
      AddTradeButton(body, $"calypso.contract.{offer.Id}",
        offer.IsBlocked ? CalypsoButtonKind.Quiet : CalypsoButtonKind.Secondary,
        () => AcceptContract(captured),
        enabled: !offer.IsBlocked);
    }
  }

  private void AcceptContract(TrampContractOffer offer)
  {
    if (_session is null || _bridgeService is null)
      return;

    if (offer.Spot is { } spot)
    {
      var index = (_session.LastBridge ?? _session.CaptureBridge()).SpotJobs
        .Select((j, i) => (j, i))
        .FirstOrDefault(x => x.j.LogicalKey == spot.LogicalKey
                             || (x.j.OriginSystemId == spot.OriginSystemId
                                 && x.j.DestSystemId == spot.DestSystemId
                                 && x.j.SkuLabel == spot.SkuLabel)).i;
      if (index >= 0)
      {
        _spotIndex = index;
        Execute(AgentActionIds.AcceptSpot, command => command.With(AgentCommandKeys.Index, index));
      }
    }

    if (offer.Kind is TrampContractKind.Passenger or TrampContractKind.Mixed)
    {
      if (!_session.Player.Passengers.TryBook(offer, _session.Sim.State.Clock.Date.DayIndex, out var fail))
      {
        SetFeedback($"Could not book passengers: {fail}", ok: false);
        _receipt.IsVisible = true;
        return;
      }

      if (offer.Kind == TrampContractKind.Mixed && offer.CargoMass > 0m && offer.Spot is null)
      {
        // Synthetic mixed: reserve cargo volume on the hold via a zero-pay placeholder lot when possible.
        SetFeedback(
          $"Booked {offer.PassengerBunks} bunks + {offer.CargoMass:0} cargo room toward {offer.DestName}. "
          + $"Advance {offer.Advance:0.00}. Depart when ready.",
          ok: true);
      }
      else
      {
        SetFeedback(
          $"Passengers boarded · {offer.PassengerBunks} bunks · fare {offer.Payout:0.00} due on arrival at {offer.DestName}.",
          ok: true);
      }

      _receipt.IsVisible = true;
    }

    Refresh();
  }

  private void PresentShip(CaptainBridgeModel bridge)
  {
    ClearHubActionHost();
    _exchangePanel.Children.Clear();
    _offers.IsVisible = false;
    var pax = _session?.Player.Passengers;
    var lines =
      $"{bridge.HoldLine}\n{bridge.HullLine}\n{_manifest.Text}"
      + $"\nPassengers: {pax?.SeatsUsed ?? 0} seats / {pax?.BunksUsed ?? 0} bunks · free bunks {pax?.FreeBunks ?? 0}"
      + $"\nService need: {pax?.ServiceNeed ?? 0}"
      + $"\nCash {bridge.CashLine} · runway {bridge.RunwayLine}"
      + $"\n{bridge.StandingHint}";
    _exchangePanel.Children.Add(Card("Ship & capacity", MarketText(lines)));
    if (pax is { Bookings.Count: > 0 })
    {
      foreach (var booking in pax.Bookings)
      {
        _exchangePanel.Children.Add(Card(
          booking.DisplayName,
          MarketText($"{booking.OriginSystemId} → {booking.DestSystemId}\n"
                     + $"Fare {booking.Fare:0.00} · {booking.Class} · deadline day {booking.DeadlineDay}")));
      }
    }

    foreach (var line in bridge.ManifestLines)
      _exchangePanel.Children.Add(MarketText(line));
  }

  private void PresentLedger(CaptainBridgeModel bridge)
  {
    ClearHubActionHost();
    _exchangePanel.Children.Clear();
    _offers.IsVisible = false;
    _exchangePanel.Children.Add(Card("Cash & debt", MarketText(
      $"Cash {bridge.CashLine}\n{bridge.RunwayLine}\nEscrow {bridge.EscrowClockLine}\n{ReputationLine(bridge)}")));
    foreach (var row in bridge.MoneyRows.Take(12))
      _exchangePanel.Children.Add(MarketText($"{row.Key}: {row.Value} · {row.Note}"));
  }

  private void PresentDeparture(CaptainBridgeModel bridge)
  {
    _exchangePanel.Children.Clear();
    var dest = _destination.Text?.Trim() ?? _mapDestinationFilter ?? "";
    if (string.IsNullOrWhiteSpace(dest))
    {
      _exchangePanel.Children.Add(MarketText("Pick a system on the route map first."));
      return;
    }

    var card = _session is null
      ? null
      : NeighborhoodRouteBoard.ListFrom(
          _session.Sim, _session.Ids, bridge.CurrentSystemId, ParseCash(bridge.CashLine),
          bridge.ManifestUsed, take: 32)
        .FirstOrDefault(c => c.SystemId.Equals(dest, StringComparison.OrdinalIgnoreCase));

    if (card is null)
    {
      _exchangePanel.Children.Add(MarketText($"No timing card for {dest}."));
      return;
    }

    _exchangePanel.Children.Add(Card(
      $"Depart → {card.Name}",
      MarketText(
        $"{card.TimingSummary}\nFuel {card.FuelCost:0.00} · Tolls {card.Tolls:0.00} · Daily {card.DailyCost:0.00}"
        + $"\nLien forecast {card.LienForecast:0.00} · Drive wear ~{card.DriveWearEstimate:0}"
        + $"\nArrival cash {card.ExpectedArrivalCash:0.00} · Net {StationExchange.Signed(card.NetAfterCosts)}"
        + $"\nCapacity: cargo {bridge.ManifestUsed:0}/{CampaignWorld.HullCargoCapacity:0} · "
        + $"pax bunks {_session?.Player.Passengers.BunksUsed ?? 0}"
        + (card.CanDepartEmpty ? "\nReady for empty or loaded flight." : $"\nBlocked: {card.WhyBlocked}"))));
    AddTradeButton("Why this route?", "calypso.whyRoute", CalypsoButtonKind.Quiet, () =>
    {
      SetFeedback(card.Calculation, ok: true);
      _receipt.IsVisible = true;
    });
    AddTradeButton("Capacity plan", "calypso.capacityPlan", CalypsoButtonKind.Quiet, () =>
    {
      SetFeedback(
        $"Hold {bridge.ManifestUsed:0}/{CampaignWorld.HullCargoCapacity:0}. "
        + $"Cabin bunks share that envelope ({TrampContractBoard.CabinBunkCapacity:0} max). "
        + $"VehicleClass has no separate PassengerSeats field yet.",
        ok: true);
      _receipt.IsVisible = true;
    });
    var hasPax = (_session?.Player.Passengers.BunksUsed ?? 0) > 0;
    if (card.CanDepartEmpty || bridge.ManifestUsed >= 1m || hasPax)
    {
      var leaveVisual = bridge.ManifestUsed >= 1m || hasPax
        ? $"Leave for {card.Name}"
        : MobileMapDeadhead.VisualDepartEmpty(card.Name);
      var leaveAccess = bridge.ManifestUsed >= 1m || hasPax
        ? leaveVisual
        : MobileMapDeadhead.AccessibleDepartEmpty(card.Name);
      AddTradeButton(
        leaveVisual,
        "calypso.confirmDepart",
        CalypsoButtonKind.Primary,
        () =>
        {
          _mapDestinationFilter = card.SystemId;
          if (bridge.ManifestUsed >= 1m && bridge.ManifestAtCurrentDock && !hasPax)
          {
            if (_session is not null)
              _session.Player.VoyageFastForward = false;
            Execute(AgentActionIds.Depart);
            _nav.OpenInFlight();
            PersistNav();
            Refresh();
          }
          else
            BeginEmptyVoyage(card.SystemId);
        },
        accessibleName: leaveAccess);
    }
  }

  private string FormatSettlementWaterfall(CaptainBridgeModel bridge, string note)
  {
    var cash = ParseCash(bridge.CashLine);
    var lines = new List<string>
    {
      $"Voyage settled · {bridge.CurrentSystemName} · Day {bridge.Day}",
      note.Trim(),
      $"Cash now {cash:0.00}",
      $"Debt / lien · {(_session?.Ids.Registry.TryGet(_session.Ids.Carrier)?.LienPrincipal is { } lien ? HaulQuote.Credits(lien).ToString() : "0")} remaining",
      $"Reputation {WholeCredits(bridge.ReputationScore)}",
      $"Hold {bridge.ManifestUsed:0}/{CampaignWorld.HullCargoCapacity:0} · passengers {_session?.Player.Passengers.BunksUsed ?? 0} bunks",
    };
    return string.Join("\n", lines);
  }
}
