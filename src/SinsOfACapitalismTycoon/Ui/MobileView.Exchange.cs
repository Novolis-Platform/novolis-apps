using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Avalonia.StarMap;
using Novolis.Agent.Core;
using SinsOfACapitalismTycoon.Universe;

namespace SinsOfACapitalismTycoon.Ui;

internal sealed partial class MobileView
{
    private readonly StackPanel _exchangePanel = new() { Spacing = 8 };
    private string? _selectedMarket;
    private string? _selectedGoods;
    private string? _exchangeDock;
    private bool _showCharters;
    private bool _allMarkets;
    private bool _showOnward;
    private bool _tradeMath;
    private bool _neighborhoodOpen;
    private bool _travelDetails;
    private bool _reviewedSale;
    private string? _tradeError;

    private void ShowExchange(CaptainBridgeModel bridge)
    {
        _exchangePanel.Children.Clear();
        if (bridge.Exchange is not { } board)
            return;
        if (bridge.CurrentSystemId != _exchangeDock)
        {
            _exchangeDock = bridge.CurrentSystemId;
            _selectedMarket = null;
            _selectedGoods = null;
            _allMarkets = _showOnward = false;
            _neighborhoodOpen = _travelDetails = false;
        }
        if (board.Cargo is not null)
            _showCharters = false;
        if (bridge.Complete)
            return;
        if (_showCharters || bridge.ManifestUsed > 0m || _receiptOpen)
        {
            if (bridge.DockedIdle && bridge.ManifestUsed == 0m && !_receiptOpen)
                AddTradeButton("Station market", "calypso.stationMarket", CalypsoButtonKind.Quiet,
                    () => { _showCharters = false; Refresh(); });
            return;
        }

        _offers.IsVisible = _accept.IsVisible = _depart.IsVisible = _step.IsVisible = _receipt.IsVisible = false;
        _hint.Text = "";
        _status.Text = $"Cash {ParseCash(bridge.CashLine):0.00}";
        _manifest.IsVisible = false;
        _goal.Text += $" · Reserve {StationExchange.CashReserve:0}";
        if (_tradeError is { Length: > 0 } error)
            _exchangePanel.Children.Add(Card("Order not filled", MarketText(error)));

        if (board.InFlight || !bridge.DockedIdle)
        {
            if (board.Cargo is { } flying)
                _exchangePanel.Children.Add(Card($"Carrying {flying.Units} {flying.Commodity.Name}",
                    MarketText(board.PassageStatus ?? "In passage · next decision at the dock")));
            else if (board.PassageStatus is { } passage)
                _exchangePanel.Children.Add(Card("In passage", MarketText(passage)));
            return;
        }

        if (board.Receipt is { } receipt && !_reviewedSale)
        {
            _exchangePanel.Children.Add(Card("Trade settled", MarketText($"{receipt.ArrivalText}\n{receipt.NetText}\n{receipt.CashText}")));
            TradeMath(receipt);
            if (!ShowDockLevy(bridge))
                AddTradeButton("Browse the new market", "calypso.browseMarket", CalypsoButtonKind.Primary,
                    () => { _reviewedSale = true; _tradeMath = false; Refresh(); });
            return;
        }

        if (board.Cargo is { } lot)
        {
            ShowOwnedCargo(bridge, board, lot);
            return;
        }

        if (ShowDockLevy(bridge))
            return;
        ShowMarketChoices(bridge, board);
        AddTradeButton("Charters · fixed delivery pay", "calypso.showCharters", CalypsoButtonKind.Quiet,
            () => { _showCharters = true; Refresh(); });
    }

    private void ShowMarketChoices(CaptainBridgeModel bridge, StationExchange.Board board)
    {
        var routes = board.Routes;
        if (bridge.CurrentSystemId == "sol" && _selectedGoods is null)
            _selectedGoods = "provisions";
        var sku = _selectedGoods ?? routes.FirstOrDefault()?.Local.Commodity.Id ?? "provisions";
        var matching = routes.Where(r => r.Local.Commodity.Id == sku).ToArray();
        var active = matching.FirstOrDefault(r => r.DestSystemId == _selectedMarket);
        if (active is null && bridge.CurrentSystemId == "sol")
            active = matching.FirstOrDefault(r => r.DestSystemId == "proxima-centauri");
        active ??= matching.FirstOrDefault();
        _selectedMarket = active?.DestSystemId;

        _exchangePanel.Children.Add(MarketText("Station market", 19, sky: true));
        if (active is not null)
        {
            ShowRoutes(matching, active, opening: bridge.CurrentSystemId == "sol");
            AddTradeButton(active.CanBuy
                    ? $"Buy {active.Units} {active.Local.Commodity.Name} · {active.Trade.CargoCost:0.00}"
                    : "No affordable lot",
                "calypso.buyCargo", CalypsoButtonKind.Primary,
                () => ExecuteTrade(StationExchange.Buy, active), active.CanBuy);
            CompareMarkets(matching, active);
            RoutePlanner(bridge, active);
            TradeMath(active.Trade, forecast: true);
        }
        else
            _exchangePanel.Children.Add(Card("No surveyed route", MarketText("Wait for a local lot or check the charter board.")));

        var commodityRows = new StackPanel { Spacing = 5 };
        foreach (var row in board.Local)
        {
            var route = routes.FirstOrDefault(r => r.DestSystemId == _selectedMarket && r.Local.Commodity.Id == row.Commodity.Id)
                        ?? routes.FirstOrDefault(r => r.Local.Commodity.Id == row.Commodity.Id);
            var price = route is null
                ? $"Buy {row.Ask.Amount:0.00} · {row.Stock} in stock"
                : $"Buy {row.Ask.Amount:0.00} → Sell est. {route.Destination.Bid.Amount:0.00} · Net {StationExchange.Signed(route.Trade.Net)}";
            var label = $"{row.Commodity.Name} · {row.Stock} available\n{price}";
            var button = MarketButton(label, "calypso.goods." + row.Commodity.Id, CalypsoButtonKind.Secondary,
                () => { _selectedGoods = row.Commodity.Id; Refresh(); });
            commodityRows.Children.Add(button);
        }
        _exchangePanel.Children.Add(commodityRows);
        AddTradeButton("Wait a day · market may move", "calypso.holdMarket", CalypsoButtonKind.Quiet,
            () => ExecuteTrade(AgentActionIds.Step));
    }

    private void ShowRoutes(IReadOnlyList<StationExchange.Route> routes, StationExchange.Route active, bool opening,
        StationExchange.CargoLot? cargo = null)
    {
        var comparison = opening
            ? routes.FirstOrDefault(r => r.DestSystemId == (active.DestSystemId == "alpha-centauri"
                ? "proxima-centauri" : "alpha-centauri"))
            : null;
        comparison ??= routes.FirstOrDefault(r => r.DestSystemId != active.DestSystemId);
        var visible = comparison is null ? [active] : new[] { active, comparison };
        foreach (var route in visible)
        {
            var selected = route.DestSystemId == active.DestSystemId;
            var trade = route.Trade;
            var name = $"{(selected ? "Selected · " : "")}{route.DestName}";
            var lines = $"{name}\n{route.Timing.Summary}\n{route.Risk} · {route.Destination.Confidence}% confidence"
                + $"\nEst. {trade.NetText} · {route.Units}/{CampaignWorld.HullCargoCapacity:0} units";
            if (selected)
            {
                var acquisition = cargo is null ? $"Buy {route.Local.Ask.Amount:0.00}" : $"Paid {cargo.Paid.Amount / cargo.Units:0.00}";
                var sell = cargo?.HedgeDestination is null
                    ? $"Sell est. {route.Destination.Bid.Amount:0.00}" : $"Fixed sale {cargo.HedgeBid.Amount:0.00}";
                lines += $"\n{acquisition} → {sell} / unit\n{route.Destination.Reason} · {route.RiskNote}";
            }
            AddTradeButton(lines, $"calypso.market.{route.DestSystemId}",
                selected ? CalypsoButtonKind.Secondary : CalypsoButtonKind.Quiet,
                () => { _selectedMarket = route.DestSystemId; Refresh(); });
        }
    }

    private void CompareMarkets(IReadOnlyList<StationExchange.Route> routes, StationExchange.Route selected)
    {
        if (routes.Count <= 2)
            return;
        AddTradeButton(_allMarkets ? "Hide station list" : "Compare more stations", "calypso.compareMarkets",
            CalypsoButtonKind.Quiet, () => { _allMarkets = !_allMarkets; Refresh(); });
        if (!_allMarkets)
            return;
        foreach (var route in routes.Where(r => r != selected).OrderBy(r => r.Timing.DistanceLy))
        {
            AddTradeButton($"{route.DestName}\n{route.Timing.Summary} · {route.Risk}\nEst. {route.Trade.NetText}",
                $"calypso.compare.{route.DestSystemId}", CalypsoButtonKind.Quiet,
                () => { _selectedMarket = route.DestSystemId; _allMarkets = false; Refresh(); });
        }
    }

    private void ShowOwnedCargo(CaptainBridgeModel bridge, StationExchange.Board board, StationExchange.CargoLot lot)
    {
        var loaded = $"Paid {lot.Paid.Amount:0.00} · {lot.Units}/{CampaignWorld.HullCargoCapacity:0} hold used";
        _exchangePanel.Children.Add(Card($"{lot.Units} {lot.Commodity.Name} aboard", MarketText(loaded)));
        var atSaleDock = board.AtTradeDestination && board.Sale is { };
        if (atSaleDock && board.Sale is { } sale)
        {
            _exchangePanel.Children.Add(Card("Arrival · sell or hold",
                MarketText($"{sale.ArrivalText} · Bid {sale.Gross / lot.Units:0.00} / unit\n"
                    + $"{sale.NetText}\n{sale.CashText}"
                    + (LevyDue(bridge) ? "\nBefore the dock levy · pay 40 or wait." : ""))));
            AddTradeButton($"{(lot.HedgeDestination is null ? "Sell cargo" : "Fulfill fixed delivery")} · {sale.Gross:0.00}",
                "calypso.sellCargo", CalypsoButtonKind.Primary, () => ExecuteTrade(StationExchange.Sell));
            TradeMath(sale);
            AddTradeButton("Hold cargo · wait a day", "calypso.holdCargo", CalypsoButtonKind.Secondary,
                () => ExecuteTrade(AgentActionIds.Step));
            if (LevyDue(bridge))
                return; // Selling is allowed at berth; the levy gates onward travel.
            ShowLevyNote(bridge);
        }
        else if (ShowDockLevy(bridge))
            return;

        var route = board.Routes.FirstOrDefault(r => r.DestSystemId == (lot.HedgeDestination ?? _selectedMarket))
                    ?? board.Routes.FirstOrDefault(r => r.DestSystemId == lot.SuggestedDestination)
                    ?? board.Routes.FirstOrDefault();
        if (route is not null && (!atSaleDock || _showOnward))
        {
            ShowRoutes(board.Routes, route, opening: false, lot);
            AddTradeButton($"Leave for {route.DestName}", "calypso.tradeTravel",
                atSaleDock ? CalypsoButtonKind.Secondary : CalypsoButtonKind.Primary,
                () => ExecuteTrade(AgentActionIds.Travel, route), route.CanBuy);
            CompareMarkets(board.Routes, route);
            if (lot.HedgeDestination is null)
                AddTradeButton($"Lock buyer · {route.HedgeBid.Amount:0.00} / unit", "calypso.hedgeWithContract",
                    CalypsoButtonKind.Secondary, () => ExecuteTrade(StationExchange.Hedge, route));
            else
                _exchangePanel.Children.Add(Card("Fixed buyer", MarketText($"{route.DestName} · {lot.HedgeBid.Amount:0.00} / unit")));
            RoutePlanner(bridge, route);
            TradeMath(route.Trade, forecast: true);
        }
        if (atSaleDock)
            AddTradeButton(_showOnward ? "Hide onward routes" : "Compare onward routes", "calypso.onward",
                CalypsoButtonKind.Quiet, () => { _showOnward = !_showOnward; Refresh(); });
        else if (board.Sale is { } local)
            AddTradeButton($"Sell here · {local.Gross:0.00}", "calypso.sellCargo", CalypsoButtonKind.Quiet,
                () => ExecuteTrade(StationExchange.Sell));
    }

    private void RoutePlanner(CaptainBridgeModel bridge, StationExchange.Route selected)
    {
        AddTradeButton(_neighborhoodOpen ? "Hide neighborhood map" : "Neighborhood map",
            "calypso.neighborhood", CalypsoButtonKind.Quiet,
            () => { _neighborhoodOpen = !_neighborhoodOpen; Refresh(); });
        if (!_neighborhoodOpen || _session?.Ids.Bridge is not { } network
            || !network.BySystemId.TryGetValue(bridge.CurrentSystemId, out var from))
            return;

        var nearby = network.Graph.Adjacency[from.SystemId].Take(5).ToArray();
        var path = selected.Timing.HubIds.Select(id => network.Hubs.First(hub => hub.HubId == id)).ToArray();
        var plotted = nearby.Select(edge => network.BySystemId[edge.To.Value]).Append(from).Concat(path)
            .DistinctBy(hub => hub.SystemId).ToArray();
        var map = new StarMapControl { Height = 190, IsHitTestVisible = false };
        var points = plotted.Select(hub => new StarMapPoint
        {
            Id = hub.SystemId,
            Label = hub.SystemId == from.SystemId || hub.SystemId == selected.DestSystemId ? hub.Name : "",
            X = hub.Star.Coords.X, Y = hub.Star.Coords.Y,
        }).ToArray();
        map.SetMap(points, nearby.Select(edge => new StarMapEdge { FromId = from.SystemId, ToId = edge.To.Value }).ToArray());
        map.SetShipMarker(from.Star.Coords.X, from.Star.Coords.Y);
        map.SetRoute(path.Zip(path.Skip(1), (a, b) => new StarMapEdge { FromId = a.SystemId, ToId = b.SystemId }).ToArray());
        map.SelectedId = selected.DestSystemId;
        Dispatcher.UIThread.Post(() => map.FitToPoints(0.19), DispatcherPriority.Loaded);
        var names = string.Join(" · ", nearby.Select(edge => $"{network.BySystemId[edge.To.Value].Name} {edge.DistanceLy:0.00} ly"));
        _exchangePanel.Children.Add(Card($"From {from.Name}", map,
            MarketText($"Selected: {selected.DestName}\nNearest hops: {names}")));
        AddTradeButton(_travelDetails ? "Hide travel calculation" : "How travel is calculated",
            "calypso.travelCalculation", CalypsoButtonKind.Quiet,
            () => { _travelDetails = !_travelDetails; Refresh(); });
        if (_travelDetails)
            _exchangePanel.Children.Add(Card("Calypso travel calculation", MarketText(selected.Timing.Calculation)));
    }

    private bool ShowDockLevy(CaptainBridgeModel bridge)
    {
        if (LevyDue(bridge))
        {
            _exchangePanel.Children.Add(Card("Dock levy",
                MarketText("Pay 40 to leave today, or stay a day and take the new market prices.")));
            AddTradeButton("Leave today · pay 40", "calypso.depart", CalypsoButtonKind.Primary,
                () => ExecuteTrade(AgentActionIds.Depart), ParseCash(bridge.CashLine) >= HaulQuote.LevyCash);
            AddTradeButton("Wait a day · no levy", "calypso.step", CalypsoButtonKind.Secondary, () => ExecuteTrade(AgentActionIds.Step));
            return true;
        }
        ShowLevyNote(bridge);
        return false;
    }

    private void ShowLevyNote(CaptainBridgeModel bridge)
    {
        if (!_reviewedSale && _session?.Player is { } player
            && HaulQuote.LevyOutcome(player, bridge.CurrentSystemId, bridge.Day) is { Length: > 0 } note)
            _exchangePanel.Children.Add(Card("Dock decision", MarketText(note)));
    }

    private void TradeMath(StationExchange.TradeResult result, bool forecast = false)
    {
        AddTradeButton(_tradeMath ? "Hide trade math" : "Trade math", "calypso.tradeMath", CalypsoButtonKind.Quiet,
            () => { _tradeMath = !_tradeMath; Refresh(); });
        if (_tradeMath)
            _exchangePanel.Children.Add(Card("Trade math", MarketText(
                (forecast ? $"Projected cash on arrival {result.ArrivalCash:0.00}, before sale\n" : "")
                + $"Gross spread {StationExchange.Signed(result.Gross - result.CargoCost)}\n"
                + result.MathText + $"\n{result.NetText}")));
    }

    private void ExecuteTrade(string action, StationExchange.Route? route = null)
    {
        if (_bridgeService is null)
            return;
        var command = new AgentCommand { ActionId = action };
        if (route is not null)
        {
            command.With(AgentCommandKeys.DestSystemId, route.DestSystemId);
            if (action == StationExchange.Buy)
                command.With(AgentCommandKeys.Sku, route.Local.Commodity.Id);
        }
        var result = _bridgeService.Execute(command);
        _tradeError = result.Ok ? null : result.Message;
        _tradeMath = false;
        if (action is StationExchange.Buy or StationExchange.Sell)
            _reviewedSale = false;
        Refresh();
    }

    private void AddTradeButton(
        string text,
        string id,
        CalypsoButtonKind kind,
        Action action,
        bool enabled = true,
        string? accessibleName = null) =>
        _exchangePanel.Children.Add(MarketButton(text, id, kind, action, enabled, accessibleName));

    private static Button MarketButton(
        string text,
        string id,
        CalypsoButtonKind kind,
        Action action,
        bool enabled = true,
        string? accessibleName = null)
    {
        var button = new Button();
        ConfigureButton(button, text, id, kind, action);
        button.IsEnabled = enabled;
        button.HorizontalContentAlignment = kind == CalypsoButtonKind.Primary ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        button.Content = new TextBlock
        {
            Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 19,
            Foreground = kind == CalypsoButtonKind.Quiet ? HaulChrome.SkyInk : button.Foreground,
        };
        var access = (accessibleName ?? text).Replace('\n', ' ').Trim();
        AutomationProperties.SetName(button, access);
        return button;
    }

    private static TextBlock MarketText(string text, double size = 15, bool sky = false) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        FontSize = size,
        LineHeight = size + 5,
        Foreground = sky ? HaulChrome.SkyInk : GraphicalProfile.TextBrush,
    };
}
