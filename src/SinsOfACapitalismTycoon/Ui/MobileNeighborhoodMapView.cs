using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.Agent.Protocol;
using Novolis.Avalonia.GraphicalProfile;

namespace SinsOfACapitalismTycoon.Ui;

/// <summary>
/// Portrait Avalonia Canvas neighborhood map: surveyed routes, current/selected nodes,
/// legend, and tappable destinations with stable automation names.
/// </summary>
internal static class MobileNeighborhoodMapView
{
  public static Control Build(
    MobileNeighborhoodMapLayout.Layout layout,
    Action<string> onSelectDestination)
  {
    var root = new Border
    {
      Background = new SolidColorBrush(Color.Parse("#0b1220")),
      BorderBrush = GraphicalProfile.BorderBrush,
      BorderThickness = new Thickness(1),
      CornerRadius = new CornerRadius(12),
      Padding = new Thickness(10, 8, 10, 10),
      MinHeight = layout.Height + 72,
    };
    AutomationProperties.SetName(root, MobileNeighborhoodMapLayout.Title);
    AgentProperties.SetId(root, MobileNeighborhoodMapLayout.AutomationId, AgentRoleNames.Other);

    var stack = new StackPanel { Spacing = 6 };
    var title = new TextBlock
    {
      Text = MobileNeighborhoodMapLayout.Title,
      FontSize = 17,
      FontWeight = FontWeight.SemiBold,
      Foreground = HaulChrome.SkyInk,
    };
    AutomationProperties.SetName(title, MobileNeighborhoodMapLayout.Title);
    AgentProperties.SetId(title, "calypso.neighborhoodMap.title", AgentRoleNames.Other);
    stack.Children.Add(title);

    stack.Children.Add(BuildLegend());

    var canvas = new Canvas
    {
      Width = layout.Width,
      Height = layout.Height,
      ClipToBounds = true,
      Background = new SolidColorBrush(Color.Parse("#071018")),
      HorizontalAlignment = HorizontalAlignment.Stretch,
    };
    AutomationProperties.SetName(canvas, "Neighborhood map canvas");
    AgentProperties.SetId(canvas, "calypso.neighborhoodMap.canvas", AgentRoleNames.Other);

    foreach (var route in layout.Routes)
    {
      var pen = RoutePen(route);
      var line = new Line
      {
        StartPoint = new Point(route.X1, route.Y1),
        EndPoint = new Point(route.X2, route.Y2),
        Stroke = pen.Brush,
        StrokeThickness = pen.Thickness,
        StrokeLineCap = PenLineCap.Round,
        IsHitTestVisible = false,
      };
      canvas.Children.Add(line);
    }

    foreach (var node in layout.Nodes)
    {
      var fill = NodeBrush(node);
      var radius = node.Role switch
      {
        MobileNeighborhoodMapLayout.NodeRole.Current => 9,
        MobileNeighborhoodMapLayout.NodeRole.Selected => 8,
        _ => node.TradeSignal ? 6.5 : 5.5,
      };
      var ring = new Ellipse
      {
        Width = radius * 2 + 6,
        Height = radius * 2 + 6,
        Stroke = node.Role == MobileNeighborhoodMapLayout.NodeRole.Current
          ? new SolidColorBrush(Color.Parse("#ffb088"))
          : node.Role == MobileNeighborhoodMapLayout.NodeRole.Selected
            ? new SolidColorBrush(Color.Parse("#ffd166"))
            : Brushes.Transparent,
        StrokeThickness = node.Role is MobileNeighborhoodMapLayout.NodeRole.Current
          or MobileNeighborhoodMapLayout.NodeRole.Selected
          ? 2
          : 0,
        IsHitTestVisible = false,
      };
      Canvas.SetLeft(ring, node.ScreenX - radius - 3);
      Canvas.SetTop(ring, node.ScreenY - radius - 3);
      canvas.Children.Add(ring);

      var dot = new Ellipse
      {
        Width = radius * 2,
        Height = radius * 2,
        Fill = fill,
        IsHitTestVisible = false,
      };
      Canvas.SetLeft(dot, node.ScreenX - radius);
      Canvas.SetTop(dot, node.ScreenY - radius);
      canvas.Children.Add(dot);

      if (node.ShowLabel)
      {
        var text = new TextBlock
        {
          Text = node.DisplayLabel,
          FontSize = 11,
          FontWeight = FontWeight.SemiBold,
          Foreground = new SolidColorBrush(Color.Parse("#e8eef8")),
          IsHitTestVisible = false,
        };
        Canvas.SetLeft(text, node.LabelX);
        Canvas.SetTop(text, node.LabelY);
        canvas.Children.Add(text);
      }

      // Large hit target for finger + accessibility tree (system name visible to UI dump).
      var hit = new Button
      {
        Width = 44,
        Height = 44,
        Opacity = 0.01,
        Background = Brushes.Transparent,
        BorderThickness = new Thickness(0),
        Padding = new Thickness(0),
        Cursor = new Cursor(StandardCursorType.Hand),
        Tag = node.SystemId,
      };
      AutomationProperties.SetName(hit, node.Name);
      AgentProperties.SetId(hit, $"calypso.neighborhoodMap.system.{node.SystemId}", AgentRoleNames.Button);
      var captured = node.SystemId;
      hit.Click += (_, _) => onSelectDestination(captured);
      Canvas.SetLeft(hit, node.ScreenX - 22);
      Canvas.SetTop(hit, node.ScreenY - 22);
      canvas.Children.Add(hit);
    }

    stack.Children.Add(canvas);

    if (!string.IsNullOrWhiteSpace(layout.SelectedRouteSummary))
    {
      var selected = new TextBlock
      {
        Text = layout.SelectedRouteSummary,
        FontSize = 13,
        TextWrapping = TextWrapping.Wrap,
        Foreground = new SolidColorBrush(Color.Parse("#ffd166")),
      };
      AutomationProperties.SetName(selected, layout.SelectedRouteSummary);
      AgentProperties.SetId(selected, MobileNeighborhoodMapLayout.SelectedRouteAutomationId, AgentRoleNames.Other);
      stack.Children.Add(selected);
    }

    // Stable a11y roster so headless dumps prove plotted systems without relying on Canvas paint alone.
    var roster = string.Join(" · ",
      layout.Nodes
        .OrderBy(n => n.Role == MobileNeighborhoodMapLayout.NodeRole.Current ? 0
          : n.Role == MobileNeighborhoodMapLayout.NodeRole.Selected ? 1 : 2)
        .ThenBy(n => n.Name, StringComparer.Ordinal)
        .Select(n => n.Role switch
        {
          MobileNeighborhoodMapLayout.NodeRole.Current => $"Current {n.Name}",
          MobileNeighborhoodMapLayout.NodeRole.Selected => $"Selected {n.Name}",
          _ => n.Name,
        }));
    var rosterBlock = new TextBlock
    {
      Text = $"Plotted systems · {roster}",
      FontSize = 12,
      TextWrapping = TextWrapping.Wrap,
      Foreground = HaulChrome.SkyMuted,
    };
    AutomationProperties.SetName(rosterBlock, rosterBlock.Text);
    AgentProperties.SetId(rosterBlock, "calypso.neighborhoodMap.systems", AgentRoleNames.Other);
    stack.Children.Add(rosterBlock);

    root.Child = stack;
    return root;
  }

  private static Control BuildLegend()
  {
    var row = new WrapPanel { Orientation = Orientation.Horizontal };
    void Chip(string label, Color color)
    {
      var chip = new StackPanel
      {
        Orientation = Orientation.Horizontal,
        Spacing = 4,
        Margin = new Thickness(0, 0, 10, 4),
        Children =
        {
          new Ellipse { Width = 10, Height = 10, Fill = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Center },
          new TextBlock { Text = label, FontSize = 11, Foreground = HaulChrome.SkyMuted, VerticalAlignment = VerticalAlignment.Center },
        },
      };
      AutomationProperties.SetName(chip, $"Legend {label}");
      row.Children.Add(chip);
    }

    Chip("Current", Color.Parse("#ff6b35"));
    Chip("Selected", Color.Parse("#ffd166"));
    Chip("Surveyed route", Color.Parse("#5b8def"));
    Chip("Trade signal", Color.Parse("#6ecf8e"));
    AutomationProperties.SetName(row, "Neighborhood map legend");
    AgentProperties.SetId(row, "calypso.neighborhoodMap.legend", AgentRoleNames.Other);
    return row;
  }

  private static IBrush NodeBrush(MobileNeighborhoodMapLayout.Node node) =>
    node.Role switch
    {
      MobileNeighborhoodMapLayout.NodeRole.Current => new SolidColorBrush(Color.Parse("#ff6b35")),
      MobileNeighborhoodMapLayout.NodeRole.Selected => new SolidColorBrush(Color.Parse("#ffd166")),
      _ when node.TradeSignal => new SolidColorBrush(Color.Parse("#6ecf8e")),
      _ when LooksRisky(node.Risk) => new SolidColorBrush(Color.Parse("#e06c75")),
      _ => new SolidColorBrush(Color.Parse("#d0d8e8")),
    };

  private static (IBrush Brush, double Thickness) RoutePen(MobileNeighborhoodMapLayout.Route route)
  {
    if (route.OnSelectedPath)
      return (new SolidColorBrush(Color.Parse("#ffd166")), 3.0);
    if (route.BandTag.Contains("trade", StringComparison.OrdinalIgnoreCase)
        || route.BandTag.Contains("primary", StringComparison.OrdinalIgnoreCase))
      return (new SolidColorBrush(Color.Parse("#5b8def")), 1.8);
    if (route.BandTag.Contains("danger", StringComparison.OrdinalIgnoreCase))
      return (new SolidColorBrush(Color.Parse("#e06c75")), 1.6);
    return (new SolidColorBrush(Color.Parse("#3a5a88")), 1.4);
  }

  private static bool LooksRisky(string risk) =>
    risk.Contains("Risk", StringComparison.OrdinalIgnoreCase)
    || risk.Contains("Danger", StringComparison.OrdinalIgnoreCase)
    || risk.Contains("Hostile", StringComparison.OrdinalIgnoreCase);
}
