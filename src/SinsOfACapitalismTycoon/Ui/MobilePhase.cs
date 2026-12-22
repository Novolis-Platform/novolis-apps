namespace SinsOfACapitalismTycoon.Ui;

/// <summary>Persistent captain bridge phases for the Android / mobile head.</summary>
internal enum MobilePhase
{
  Dock = 0,
  Settlement = 1,
  Map = 2,
  Market = 3,
  Jobs = 4,
  Ship = 5,
  Ledger = 6,
  Departure = 7,
  /// <summary>Queued cast-off or in-FTL voyage beat (empty or loaded).</summary>
  InFlight = 8,
}
