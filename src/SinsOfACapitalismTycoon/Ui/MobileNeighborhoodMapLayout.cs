namespace SinsOfACapitalismTycoon.Ui;

/// <summary>
/// Deterministic orthographic projection of real HYG / Cartographer world coords
/// into a fixed portrait viewport for the mobile Neighborhood map.
/// </summary>
internal static class MobileNeighborhoodMapLayout
{
  public const string Title = "Neighborhood map";
  public const string AutomationId = "calypso.neighborhoodMap";
  public const string SelectedRouteAutomationId = "calypso.neighborhoodMap.selectedRoute";
  /// <summary>Portrait content width ≈ 1080 minus chrome margins.</summary>
  public const double DefaultWidth = 980;
  public const double DefaultHeight = 280;

  public enum NodeRole
  {
    Neighbor = 0,
    Current = 1,
    Selected = 2,
  }

  public sealed record SystemInput(
    string SystemId,
    string Name,
    double WorldX,
    double WorldY,
    double DistanceLy,
    string Risk,
    bool TradeSignal,
    bool Reachable);

  public sealed record EdgeInput(string FromId, string ToId, string BandTag, bool OnSelectedPath);

  public sealed record Node(
    string SystemId,
    string Name,
    string DisplayLabel,
    double WorldX,
    double WorldY,
    double ScreenX,
    double ScreenY,
    double LabelX,
    double LabelY,
    bool ShowLabel,
    NodeRole Role,
    string Risk,
    bool TradeSignal,
    double DistanceLy,
    bool Reachable);

  public sealed record Route(
    string FromId,
    string ToId,
    double X1,
    double Y1,
    double X2,
    double Y2,
    string BandTag,
    bool OnSelectedPath);

  public sealed record Layout(
    IReadOnlyList<Node> Nodes,
    IReadOnlyList<Route> Routes,
    string CurrentSystemId,
    string? SelectedSystemId,
    double Width,
    double Height,
    string SelectedRouteSummary);

  public static Layout Project(
    IReadOnlyList<SystemInput> systems,
    IReadOnlyList<EdgeInput> edges,
    string currentSystemId,
    string? selectedSystemId,
    double width = DefaultWidth,
    double height = DefaultHeight,
    double padding = 36)
  {
    if (systems.Count == 0)
    {
      return new Layout([], [], currentSystemId, selectedSystemId, width, height, "");
    }

    var minX = systems.Min(s => s.WorldX);
    var maxX = systems.Max(s => s.WorldX);
    var minY = systems.Min(s => s.WorldY);
    var maxY = systems.Max(s => s.WorldY);
    var spanX = Math.Max(maxX - minX, 1e-3);
    var spanY = Math.Max(maxY - minY, 1e-3);
    var usableW = Math.Max(width - 2 * padding, 1);
    var usableH = Math.Max(height - 2 * padding, 1);
    var scale = Math.Min(usableW / spanX, usableH / spanY);
    var cx = (minX + maxX) / 2;
    var cy = (minY + maxY) / 2;

    double ToScreenX(double wx) => width / 2 + (wx - cx) * scale;
    // Flip Y so +galactic north reads upward on screen (catalog Y often increases "north").
    double ToScreenY(double wy) => height / 2 - (wy - cy) * scale;

    var byId = new Dictionary<string, SystemInput>(StringComparer.OrdinalIgnoreCase);
    foreach (var s in systems.OrderBy(s => s.SystemId, StringComparer.Ordinal))
      byId[s.SystemId] = s;

    var draft = new List<(SystemInput Sys, NodeRole Role, double Sx, double Sy)>();
    foreach (var s in byId.Values.OrderBy(s => s.SystemId, StringComparer.Ordinal))
    {
      var role = s.SystemId.Equals(currentSystemId, StringComparison.OrdinalIgnoreCase)
        ? NodeRole.Current
        : selectedSystemId is not null
          && s.SystemId.Equals(selectedSystemId, StringComparison.OrdinalIgnoreCase)
          ? NodeRole.Selected
          : NodeRole.Neighbor;
      // Selected overrides Current only when distinct; current stays Current when same.
      if (role == NodeRole.Selected
          && s.SystemId.Equals(currentSystemId, StringComparison.OrdinalIgnoreCase))
        role = NodeRole.Current;

      draft.Add((s, role, Round(ToScreenX(s.WorldX)), Round(ToScreenY(s.WorldY))));
    }

    var nodes = PlaceLabels(draft, width, height);
    var nodeLookup = nodes.ToDictionary(n => n.SystemId, StringComparer.OrdinalIgnoreCase);
    var routes = new List<Route>();
    var seen = new HashSet<string>(StringComparer.Ordinal);
    foreach (var edge in edges.OrderBy(e => e.FromId, StringComparer.Ordinal)
               .ThenBy(e => e.ToId, StringComparer.Ordinal))
    {
      if (!nodeLookup.TryGetValue(edge.FromId, out var a)
          || !nodeLookup.TryGetValue(edge.ToId, out var b))
        continue;

      var key = string.CompareOrdinal(a.SystemId, b.SystemId) <= 0
        ? $"{a.SystemId}|{b.SystemId}"
        : $"{b.SystemId}|{a.SystemId}";
      if (!seen.Add(key))
        continue;

      routes.Add(new Route(
        a.SystemId, b.SystemId,
        a.ScreenX, a.ScreenY, b.ScreenX, b.ScreenY,
        string.IsNullOrWhiteSpace(edge.BandTag) ? "surveyed" : edge.BandTag,
        edge.OnSelectedPath));
    }

    var selectedSummary = "";
    if (selectedSystemId is not null
        && nodeLookup.TryGetValue(selectedSystemId, out var sel)
        && !sel.SystemId.Equals(currentSystemId, StringComparison.OrdinalIgnoreCase))
    {
      selectedSummary =
        $"Selected route · {sel.Name} · {sel.DistanceLy:0.00} ly · {sel.Risk}"
        + (sel.TradeSignal ? " · trade signal" : "");
    }

    return new Layout(
      nodes,
      routes,
      currentSystemId,
      selectedSystemId,
      width,
      height,
      selectedSummary);
  }

  /// <summary>Short on-map label; full <see cref="Node.Name"/> stays in roster / selected route.</summary>
  public static string ShortDisplayLabel(string name, int maxChars = 10)
  {
    var cut = name.IndexOf('(', StringComparison.Ordinal);
    var core = (cut > 2 ? name[..cut] : name).Trim();
    if (core.Length <= maxChars)
      return core;
    return core[..(maxChars - 1)].TrimEnd() + "…";
  }

  private static List<Node> PlaceLabels(
    List<(SystemInput Sys, NodeRole Role, double Sx, double Sy)> draft,
    double width,
    double height)
  {
    // Label priority: Current / Selected first, then trade signals, then others (usually unlabeled).
    var order = draft
      .OrderBy(d => d.Role switch
      {
        NodeRole.Current => 0,
        NodeRole.Selected => 1,
        _ when d.Sys.TradeSignal => 2,
        _ => 3,
      })
      .ThenBy(d => d.Sys.SystemId, StringComparer.Ordinal)
      .ToList();

    var placed = new List<(double L, double T, double R, double B)>();
    var nodes = new List<Node>(order.Count);
    const double labelH = 13;
    const double charW = 6.4;
    const double pad = 4;

    foreach (var d in order)
    {
      var display = ShortDisplayLabel(d.Sys.Name);
      var wantLabel = d.Role is NodeRole.Current or NodeRole.Selected || d.Sys.TradeSignal;
      var labelW = display.Length * charW + 2;
      double labelX = d.Sx + 10;
      double labelY = d.Sy - 7;
      var show = false;

      if (wantLabel)
      {
        // Prefer outward from map center so spokes do not stack names on the same side.
        var outwardRight = d.Sx >= width / 2;
        var outwardDown = d.Sy >= height / 2;
        var slots = new (double Ox, double Oy)[]
        {
          (outwardRight ? 10 : -(labelW + 8), outwardDown ? 4 : -10),
          (outwardRight ? -(labelW + 8) : 10, outwardDown ? -10 : 4),
          (outwardRight ? 10 : -(labelW + 8), outwardDown ? -12 : 8),
          (outwardRight ? -(labelW + 8) : 10, outwardDown ? 8 : -12),
          (0 - labelW / 2, outwardDown ? 12 : -(labelH + 6)),
          (0 - labelW / 2, outwardDown ? -(labelH + 6) : 12),
        };

        foreach (var (ox, oy) in slots)
        {
          var lx = d.Sx + ox;
          var ly = d.Sy + oy;
          lx = Math.Clamp(lx, pad, Math.Max(pad, width - labelW - pad));
          ly = Math.Clamp(ly, pad, Math.Max(pad, height - labelH - pad));
          var box = (L: lx, T: ly, R: lx + labelW, B: ly + labelH);
          if (OverlapsAny(box, placed) || OverlapsDot(box, d.Sx, d.Sy, radius: 11))
            continue;
          // Also avoid covering other node dots.
          if (draft.Any(o =>
                !o.Sys.SystemId.Equals(d.Sys.SystemId, StringComparison.OrdinalIgnoreCase)
                && OverlapsDot(box, o.Sx, o.Sy, radius: 8)))
            continue;

          labelX = Round(lx);
          labelY = Round(ly);
          placed.Add(box);
          show = true;
          break;
        }
      }

      nodes.Add(new Node(
        d.Sys.SystemId,
        d.Sys.Name,
        display,
        d.Sys.WorldX,
        d.Sys.WorldY,
        d.Sx,
        d.Sy,
        labelX,
        labelY,
        show,
        d.Role,
        d.Sys.Risk,
        d.Sys.TradeSignal,
        d.Sys.DistanceLy,
        d.Sys.Reachable));
    }

    // Stable output order by SystemId (same as before PlaceLabels priority shuffle).
    return nodes.OrderBy(n => n.SystemId, StringComparer.Ordinal).ToList();
  }

  private static bool OverlapsAny(
    (double L, double T, double R, double B) box,
    List<(double L, double T, double R, double B)> placed)
  {
    foreach (var p in placed)
    {
      if (box.L < p.R && box.R > p.L && box.T < p.B && box.B > p.T)
        return true;
    }

    return false;
  }

  private static bool OverlapsDot(
    (double L, double T, double R, double B) box,
    double cx,
    double cy,
    double radius)
  {
    var closestX = Math.Clamp(cx, box.L, box.R);
    var closestY = Math.Clamp(cy, box.T, box.B);
    var dx = cx - closestX;
    var dy = cy - closestY;
    return dx * dx + dy * dy < radius * radius;
  }

  private static double Round(double value) =>
    Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
