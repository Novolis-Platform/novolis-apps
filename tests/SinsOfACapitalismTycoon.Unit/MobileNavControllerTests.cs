using SinsOfACapitalismTycoon.Ui;

namespace SinsOfACapitalismTycoon.Unit;

public sealed class MobileNavControllerTests
{
  [Test]
  public async Task Settlement_back_returns_to_Dock_and_root_is_safe()
  {
    var nav = new MobileNavController();
    await Assert.That(nav.Current).IsEqualTo(MobilePhase.Dock);
    await Assert.That(nav.TryHandleBack()).IsFalse();

    nav.OpenSettlement();
    await Assert.That(nav.Current).IsEqualTo(MobilePhase.Settlement);
    await Assert.That(nav.CanGoBack).IsTrue();
    await Assert.That(nav.TryHandleBack()).IsTrue();
    await Assert.That(nav.Current).IsEqualTo(MobilePhase.Dock);
    await Assert.That(nav.Stack.Count).IsEqualTo(1);
  }

  [Test]
  public async Task Child_screens_pop_to_parent_and_tabs_replace_stack()
  {
    var nav = new MobileNavController();
    nav.Navigate(MobilePhase.Map);
    await Assert.That(nav.Current).IsEqualTo(MobilePhase.Map);
    nav.Navigate(MobilePhase.Departure);
    await Assert.That(nav.Breadcrumb).Contains("Route map");
    await Assert.That(nav.TryHandleBack()).IsTrue();
    await Assert.That(nav.Current).IsEqualTo(MobilePhase.Map);

    nav.Navigate(MobilePhase.Jobs);
    await Assert.That(nav.Stack.SequenceEqual([MobilePhase.Dock, MobilePhase.Jobs])).IsTrue();
    nav.Navigate(MobilePhase.Ship);
    await Assert.That(nav.Stack.SequenceEqual([MobilePhase.Dock, MobilePhase.Ship])).IsTrue();
  }

  [Test]
  public async Task Arrival_receipt_path_survives_serialize_restore()
  {
    var nav = new MobileNavController();
    nav.OpenSettlement();
    var blob = nav.Serialize();
    var restored = new MobileNavController();
    restored.Restore(blob);
    await Assert.That(restored.Current).IsEqualTo(MobilePhase.Settlement);
    await Assert.That(restored.TryHandleBack()).IsTrue();
    await Assert.That(restored.Current).IsEqualTo(MobilePhase.Dock);

    restored.Navigate(MobilePhase.Map);
    restored.Navigate(MobilePhase.Departure);
    await Assert.That(restored.TryHandleBack()).IsTrue();
    await Assert.That(restored.Current).IsEqualTo(MobilePhase.Map);
  }

  [Test]
  public async Task InFlight_back_is_consumed_without_leaving_stack()
  {
    var nav = new MobileNavController();
    nav.OpenInFlight();
    await Assert.That(nav.Current).IsEqualTo(MobilePhase.InFlight);
    await Assert.That(nav.Breadcrumb).Contains("In transit");
    await Assert.That(nav.TryHandleBack()).IsTrue();
    await Assert.That(nav.Current).IsEqualTo(MobilePhase.InFlight);

    var blob = nav.Serialize();
    var restored = new MobileNavController();
    restored.Restore(blob);
    await Assert.That(restored.Current).IsEqualTo(MobilePhase.InFlight);
  }

  [Test]
  public async Task Dock_hub_accessible_labels_cover_Explore_Jobs_Ship_Ledger()
  {
    await Assert.That(MobileDockHubActions.AccessibleLabels.SequenceEqual(
    [
      "Explore systems",
      "Jobs",
      "Ship",
      "Ledger",
    ])).IsTrue();
    await Assert.That(MobileDockHubActions.AccessibleLabels.Contains("Station market")).IsFalse();
  }

  [Test]
  public async Task Explore_systems_routes_to_Map_and_Jobs_routes_to_Jobs_with_Back()
  {
    await Assert.That(MobileDockHubActions.PhaseFor(MobileDockHubActions.ExploreSystems))
      .IsEqualTo(MobilePhase.Map);
    await Assert.That(MobileDockHubActions.PhaseFor(MobileDockHubActions.Jobs))
      .IsEqualTo(MobilePhase.Jobs);
    await Assert.That(MobileDockHubActions.IsMapPhase(MobilePhase.Map)).IsTrue();
    await Assert.That(MobileDockHubActions.IsJobsPhase(MobilePhase.Jobs)).IsTrue();
    await Assert.That(MobileDockHubActions.IsJobsPhase(MobilePhase.Map)).IsFalse();

    var nav = new MobileNavController();
    nav.Navigate(MobileDockHubActions.PhaseFor(MobileDockHubActions.ExploreSystems));
    await Assert.That(nav.Current).IsEqualTo(MobilePhase.Map);
    await Assert.That(nav.Stack.SequenceEqual([MobilePhase.Dock, MobilePhase.Map])).IsTrue();
    await Assert.That(nav.TryHandleBack()).IsTrue();
    await Assert.That(nav.Current).IsEqualTo(MobilePhase.Dock);

    nav.Navigate(MobileDockHubActions.PhaseFor(MobileDockHubActions.Jobs));
    await Assert.That(nav.Current).IsEqualTo(MobilePhase.Jobs);
    await Assert.That(MobileNavController.Label(nav.Current)).IsEqualTo("Contracts");
    await Assert.That(nav.TryHandleBack()).IsTrue();
    await Assert.That(nav.Current).IsEqualTo(MobilePhase.Dock);

    // Settlement Explore systems must also land on Map, then Back → Dock.
    nav.OpenSettlement();
    nav.Navigate(MobileDockHubActions.PhaseFor(MobileDockHubActions.ExploreSystems));
    await Assert.That(nav.Current).IsEqualTo(MobilePhase.Map);
    await Assert.That(nav.TryHandleBack()).IsTrue();
    await Assert.That(nav.Current).IsEqualTo(MobilePhase.Dock);
  }

  [Test]
  public async Task Map_deadhead_accessible_name_includes_full_destination()
  {
    var access = MobileMapDeadhead.AccessibleDepartEmpty("Proxima Centauri");
    await Assert.That(access).IsEqualTo("Depart empty → Proxima Centauri");
    await Assert.That(access.StartsWith(MobileMapDeadhead.AccessiblePrefix, StringComparison.Ordinal)).IsTrue();
    var visual = MobileMapDeadhead.VisualDepartEmpty("Rigil Kentaurus (Alpha Centauri)");
    await Assert.That(visual.StartsWith("Empty → ", StringComparison.Ordinal)).IsTrue();
    await Assert.That(visual).DoesNotContain("Depart empty →");
  }
}
