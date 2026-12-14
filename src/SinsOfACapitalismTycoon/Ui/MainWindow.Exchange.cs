using Avalonia.Controls;
using Avalonia.Media;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Agent.Core;
using SinsOfACapitalismTycoon.Universe;

namespace SinsOfACapitalismTycoon.Ui;

internal sealed partial class MainWindow
{
  private readonly ComboBox _exchangeRoutes = new() { MinWidth = 250 };
  private readonly TextBlock _exchangeStatus = ExchangeText();
  private readonly TextBlock _exchangeMath = ExchangeText();
  private readonly Button _exchangePrimary = CalypsoTheme.MakeButton("Buy cargo", "calypso.exchangePrimary", CalypsoButtonKind.Primary);
  private readonly Button _exchangeHedge = CalypsoTheme.MakeButton("Lock buyer", "calypso.hedgeWithContract", CalypsoButtonKind.Secondary);
  private readonly Button _exchangeTravel = CalypsoTheme.MakeButton("Leave with cargo", "calypso.tradeTravel", CalypsoButtonKind.Secondary);
  private IReadOnlyList<StationExchange.Route> _stationRoutes = [];
  private bool _refreshingExchange;

  private Control BuildExchangeBoard()
  {
    _exchangeRoutes.SelectionChanged += (_, _) =>
    {
      if (!_refreshingExchange)
        PresentExchange();
    };
    _exchangePrimary.Click += (_, _) => SendExchange(_bridge?.Exchange?.Cargo is null ? StationExchange.Buy : StationExchange.Sell);
    _exchangeHedge.Click += (_, _) => SendExchange(StationExchange.Hedge);
    _exchangeTravel.Click += (_, _) => SendExchange(AgentActionIds.Travel);
    return new StackPanel
    {
      Spacing = 8,
      Children =
      {
        _exchangeStatus,
        _exchangeRoutes,
        new WrapPanel { Children = { _exchangePrimary, _exchangeTravel, _exchangeHedge } },
        new Expander { Header = "Trade math", Content = _exchangeMath },
      },
    };
  }

  private static TextBlock ExchangeText() => new()
  {
    TextWrapping = TextWrapping.Wrap, Foreground = GraphicalProfile.TextBrush,
  };

  private StationExchange.Route? SelectedExchangeRoute() =>
    _exchangeRoutes.SelectedIndex is var index && index >= 0 && index < _stationRoutes.Count ? _stationRoutes[index] : null;

  private void UpdateExchangeBoard(CaptainBridgeModel bridge)
  {
    var selected = SelectedExchangeRoute();
    var cargo = bridge.Exchange?.Cargo;
    _stationRoutes = bridge.Exchange?.Routes ?? [];
    _refreshingExchange = true;
    _exchangeRoutes.ItemsSource = _stationRoutes.Select(route =>
      $"{route.Local.Commodity.Name} → {route.DestName} · {route.Timing.Summary} · {route.Risk}").ToArray();
    var match = _stationRoutes.ToList().FindIndex(route =>
      route.DestSystemId == (selected?.DestSystemId ?? cargo?.SuggestedDestination)
      && route.Local.Commodity.Id == (selected?.Local.Commodity.Id ?? cargo?.Commodity.Id));
    _exchangeRoutes.SelectedIndex = match < 0 && _stationRoutes.Count > 0 ? 0 : match;
    _refreshingExchange = false;
    PresentExchange();
  }

  private void PresentExchange()
  {
    var board = _bridge?.Exchange;
    var route = SelectedExchangeRoute();
    var cargo = board?.Cargo;
    var sale = board?.Sale;
    var canAct = _bridge is { DockedIdle: true, Complete: false } && board is not null;
    var noLevy = _session?.Player.Levy != LevyState.Due;
    _exchangePrimary.IsVisible = cargo is null || sale is not null;
    _exchangePrimary.IsEnabled = canAct && (cargo is null ? route?.CanBuy == true : sale is not null);
    _exchangePrimary.Content = sale is not null ? $"Sell cargo · {sale.Gross:0.00}" : "Buy cargo";
    _exchangeTravel.IsVisible = cargo is not null;
    _exchangeTravel.IsEnabled = canAct && noLevy && route?.CanBuy == true;
    _exchangeHedge.IsVisible = cargo is { HedgeDestination: null };
    _exchangeHedge.IsEnabled = canAct && route?.CanBuy == true;
    _exchangeHedge.Content = route is null ? "Lock buyer" : $"Lock buyer · {route.HedgeBid.Amount:0.00} / unit";
    _exchangeStatus.Text = cargo is not null
      ? $"{cargo.Units} {cargo.Commodity.Name} aboard · Paid {cargo.Paid.Amount:0.00}"
      : $"{_bridge?.CurrentSystemName} · Protect {StationExchange.CashReserve:0} cash\n"
        + string.Join(" · ", board?.Local.Select(q => $"{q.Commodity.Name}: {q.Ask.Amount:0.00} ({q.Stock} available)") ?? []);
    _exchangeMath.Text = board?.PassageStatus ?? (sale is not null ? $"{sale.ArrivalText}\n{sale.MathText}\n{sale.NetText}"
      : route is null ? board?.Receipt?.CashText ?? "No surveyed trade."
      : $"{route.Timing.Calculation}\n{route.Destination.Confidence}% confidence · {route.RiskNote}\n"
        + $"Buy {route.Local.Ask.Amount:0.00} → Sell est. {route.Destination.Bid.Amount:0.00} / unit\n"
        + $"Projected cash on arrival {route.Trade.ArrivalCash:0.00}, before sale\n{route.Trade.MathText}\n{route.Trade.NetText}");
    if (board?.Receipt is { } receipt)
      _exchangeStatus.Text += $"\nLast trade: {receipt.ArrivalText} · {receipt.CashText}";
  }

  private void SendExchange(string action)
  {
    var route = SelectedExchangeRoute();
    var command = new AgentCommand { ActionId = action };
    if (action != StationExchange.Sell && route is not null)
    {
      command.With(AgentCommandKeys.DestSystemId, route.DestSystemId);
      if (action == StationExchange.Buy)
        command.With(AgentCommandKeys.Sku, route.Local.Commodity.Id);
    }
    BridgeExec(command);
  }
}
