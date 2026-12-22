namespace SinsOfACapitalismTycoon.Ui;

/// <summary>
/// Stable Dock-phase hub labels and their <see cref="MobilePhase"/> targets.
/// Labels must not be remapped independently of <see cref="PhaseFor"/> — Explore systems
/// always opens Map (stellar neighborhood), never Jobs/Contracts.
/// </summary>
internal static class MobileDockHubActions
{
  public const string ExploreSystems = "Explore systems";
  public const string Jobs = "Jobs";
  public const string Ship = "Ship";
  public const string Ledger = "Ledger";

  /// <summary>Primary hub actions that must appear as explicit Dock buttons.</summary>
  public static readonly string[] AccessibleLabels =
  [
    ExploreSystems,
    Jobs,
    Ship,
    Ledger,
  ];

  /// <summary>
  /// Canonical label → phase routing. Explore systems → Map; Jobs → Jobs (Contracts title).
  /// </summary>
  public static MobilePhase PhaseFor(string hubLabel) => hubLabel switch
  {
    ExploreSystems => MobilePhase.Map,
    Jobs => MobilePhase.Jobs,
    Ship => MobilePhase.Ship,
    Ledger => MobilePhase.Ledger,
    _ => throw new ArgumentOutOfRangeException(nameof(hubLabel), hubLabel, "Unknown dock hub action."),
  };

  public static bool IsJobsPhase(MobilePhase phase) => phase == MobilePhase.Jobs;

  public static bool IsMapPhase(MobilePhase phase) => phase == MobilePhase.Map;
}
