using SinsOfACapitalismTycoon.Ui;

namespace SinsOfACapitalismTycoon.Unit;

public sealed class MobileNeighborhoodMapLayoutTests
{
  [Test]
  public async Task Project_is_deterministic_and_marks_current_selected_and_routes()
  {
    var systems = new MobileNeighborhoodMapLayout.SystemInput[]
    {
      new("sol", "Sol", 0, 0, 0, "Current", false, true),
      new("proxima-centauri", "Proxima Centauri", 1.2, -0.4, 4.23, "Safer", true, true),
      new("barnards-star", "Barnard's Star", -0.8, 1.1, 5.95, "Standard", false, true),
      new("wolf-359", "Wolf 359", 2.0, 1.5, 7.80, "Riskier", false, true),
    };
    var edges = new MobileNeighborhoodMapLayout.EdgeInput[]
    {
      new("sol", "proxima-centauri", "surveyed", OnSelectedPath: true),
      new("sol", "barnards-star", "trade", OnSelectedPath: false),
      new("sol", "wolf-359", "danger", OnSelectedPath: false),
    };

    var a = MobileNeighborhoodMapLayout.Project(systems, edges, "sol", "proxima-centauri", 980, 280);
    var b = MobileNeighborhoodMapLayout.Project(systems, edges, "sol", "proxima-centauri", 980, 280);

    await Assert.That(a.Nodes.Count).IsEqualTo(4);
    await Assert.That(a.Routes.Count).IsEqualTo(3);
    await Assert.That(a.Nodes.Select(n => (n.SystemId, n.ScreenX, n.ScreenY)).SequenceEqual(
      b.Nodes.Select(n => (n.SystemId, n.ScreenX, n.ScreenY)))).IsTrue();

    var current = a.Nodes.Single(n => n.SystemId == "sol");
    await Assert.That(current.Role).IsEqualTo(MobileNeighborhoodMapLayout.NodeRole.Current);
    var selected = a.Nodes.Single(n => n.SystemId == "proxima-centauri");
    await Assert.That(selected.Role).IsEqualTo(MobileNeighborhoodMapLayout.NodeRole.Selected);
    await Assert.That(selected.TradeSignal).IsTrue();

    var selectedRoute = a.Routes.Single(r => r.OnSelectedPath);
    await Assert.That(selectedRoute.FromId is "sol" or "proxima-centauri").IsTrue();
    await Assert.That(selectedRoute.ToId is "sol" or "proxima-centauri").IsTrue();
    await Assert.That(a.SelectedRouteSummary).Contains("Proxima Centauri");
    await Assert.That(a.SelectedRouteSummary).Contains("trade signal");
    await Assert.That(MobileNeighborhoodMapLayout.Title).IsEqualTo("Neighborhood map");
  }

  [Test]
  public async Task Project_keeps_nodes_inside_viewport_padding()
  {
    var systems = new MobileNeighborhoodMapLayout.SystemInput[]
    {
      new("a", "A", -10, -10, 0, "Safer", false, true),
      new("b", "B", 40, 25, 12, "Standard", true, true),
      new("c", "C", 5, 30, 8, "Riskier", false, true),
    };
    var edges = new MobileNeighborhoodMapLayout.EdgeInput[]
    {
      new("a", "b", "surveyed", false),
      new("a", "c", "surveyed", false),
    };
    var layout = MobileNeighborhoodMapLayout.Project(systems, edges, "a", "b", 980, 280, padding: 36);
    foreach (var node in layout.Nodes)
    {
      await Assert.That(node.ScreenX).IsGreaterThanOrEqualTo(20);
      await Assert.That(node.ScreenX).IsLessThanOrEqualTo(960);
      await Assert.That(node.ScreenY).IsGreaterThanOrEqualTo(20);
      await Assert.That(node.ScreenY).IsLessThanOrEqualTo(260);
    }

    await Assert.That(layout.Nodes.Single(n => n.SystemId == "a").Role)
      .IsEqualTo(MobileNeighborhoodMapLayout.NodeRole.Current);
    await Assert.That(layout.Nodes.Single(n => n.SystemId == "b").Role)
      .IsEqualTo(MobileNeighborhoodMapLayout.NodeRole.Selected);
  }

  [Test]
  public async Task Explore_hub_still_routes_to_Map_phase_and_map_title_is_Neighborhood_map()
  {
    await Assert.That(MobileDockHubActions.PhaseFor(MobileDockHubActions.ExploreSystems))
      .IsEqualTo(MobilePhase.Map);
    await Assert.That(MobileNeighborhoodMapLayout.Title).IsEqualTo("Neighborhood map");
    await Assert.That(MobileNeighborhoodMapLayout.AutomationId).IsEqualTo("calypso.neighborhoodMap");
    var nav = new MobileNavController();
    nav.Navigate(MobileDockHubActions.PhaseFor(MobileDockHubActions.ExploreSystems));
    await Assert.That(nav.Current).IsEqualTo(MobilePhase.Map);
    await Assert.That(nav.TryHandleBack()).IsTrue();
    await Assert.That(nav.Current).IsEqualTo(MobilePhase.Dock);
  }

  [Test]
  public async Task Dense_spoke_labels_do_not_overlap_and_short_labels_keep_full_names()
  {
    // Mimic Sol neighborhood: Proxima and Rigil sit almost on top of each other.
    var systems = new MobileNeighborhoodMapLayout.SystemInput[]
    {
      new("sol", "Sol", 0, 0, 0, "Current", false, true),
      new("proxima-centauri", "Proxima Centauri", 1.25, -0.35, 4.23, "Safer", true, true),
      new("rigil-kentaurus", "Rigil Kentaurus (Alpha Centauri)", 1.28, -0.32, 4.32, "Safer", true, true),
      new("ross-154", "Ross 154", 0.9, -1.1, 9.7, "Standard", true, true),
      new("barnards-star", "Barnard's Star", -0.8, 1.1, 5.95, "Standard", false, true),
    };
    var edges = systems.Skip(1)
      .Select(s => new MobileNeighborhoodMapLayout.EdgeInput("sol", s.SystemId, "surveyed", false))
      .ToArray();

    var layout = MobileNeighborhoodMapLayout.Project(systems, edges, "sol", "proxima-centauri", 980, 280);
    var labeled = layout.Nodes.Where(n => n.ShowLabel).ToArray();
    await Assert.That(labeled.Length).IsGreaterThanOrEqualTo(2);

    var prox = layout.Nodes.Single(n => n.SystemId == "proxima-centauri");
    var rigil = layout.Nodes.Single(n => n.SystemId == "rigil-kentaurus");
    await Assert.That(prox.Name).IsEqualTo("Proxima Centauri");
    await Assert.That(rigil.Name).Contains("Rigil Kentaurus");
    await Assert.That(prox.DisplayLabel.Length).IsLessThanOrEqualTo(10);
    await Assert.That(rigil.DisplayLabel).DoesNotContain("(");
    await Assert.That(layout.SelectedRouteSummary).Contains("Proxima Centauri");

    if (prox.ShowLabel && rigil.ShowLabel)
    {
      var aw = prox.DisplayLabel.Length * 6.4 + 2;
      var bw = rigil.DisplayLabel.Length * 6.4 + 2;
      var overlap = prox.LabelX < rigil.LabelX + bw
                    && prox.LabelX + aw > rigil.LabelX
                    && prox.LabelY < rigil.LabelY + 13
                    && prox.LabelY + 13 > rigil.LabelY;
      await Assert.That(overlap).IsFalse();
    }

    await Assert.That(MobileNeighborhoodMapLayout.ShortDisplayLabel("Rigil Kentaurus (Alpha Centauri)"))
      .IsEqualTo("Rigil Ken…");
  }
}
