using Novolis.Economy.Logistics;

namespace SinsOfACapitalismTycoon.Universe;

/// <summary>Shared captain bridge state for Calypso when <see cref="Enabled"/>.</summary>
internal sealed class PlayerControlState
{
  public bool Enabled { get; init; }

  public bool Autopilot { get; set; }

  /// <summary>
  /// When set with <see cref="Autopilot"/>, berth decisions use a dense network
  /// (<see cref="NeuralSurvivalCaptain"/>) instead of the rule SurvivalCaptain.
  /// </summary>
  public NeuralCaptainBrain? NeuralBrain { get; set; }

  public TransitProfile DefaultProfile { get; set; } = TransitProfile.StandardCommercial;

  /// <summary>
  /// When true, Spot intel filters to the current dock system only.
  /// Default false — see mesh digests; accept still requires dock at origin.
  /// </summary>
  public bool DockBoardOnly { get; set; }

  /// <summary>
  /// Mesh/Dock board filter unlocked after first Calypso escrow payday (release).
  /// Until then Avalonia forces dock-only berth offers.
  /// </summary>
  public bool MeshBoardUnlocked { get; set; }

  public PlayerOrderQueue Orders { get; } = new();

  /// <summary>Visible multi-decision stack (Calypso / James).</summary>
  public CaptainIntentStack IntentStack { get; } = new();

  /// <summary>Default <see cref="DecisionAttention.RunAlways"/> — no hard pause on dock.</summary>
  public DecisionAttention Attention { get; set; } = DecisionAttention.RunAlways;

  /// <summary>0 = crawl (~1 real min / game hour), 1 = max CPU.</summary>
  public double SimSpeedScale { get; set; } = 1.0;

  public DockManifest Manifest { get; } = new();
  public PassengerManifest Passengers { get; } = new();
  public StationExchange Exchange { get; } = new();
  /// <summary>Serialized mobile phase stack (Dock/Settlement/Map/…).</summary>
  public string MobileNavState { get; set; } = "0";

  public OpportunitiesPool? Opportunities { get; set; }

  /// <summary>Map / CLI travel target system id.</summary>
  public string? TravelTargetSystemId { get; set; }

  /// <summary>
  /// When true, HardPause skips mid-hop voyage beats until the next dock decision
  /// (explicit Arrive action). Cleared when <see cref="CampaignRunner.LiveSession.NeedsPlayerDecision"/> becomes true.
  /// </summary>
  public bool VoyageFastForward { get; set; }

  /// <summary>Last structured captain action result (travel, market, accept, …).</summary>
  public PlayerActionResult? LastAction { get; set; }

  /// <summary>Consecutive days Calypso cannot operate (soft-fail tracker).</summary>
  public int SoftFailGroundedDays { get; set; }

  public bool SoftFailRaised { get; set; }

  /// <summary>Memoir mode: thin rival tramps; win when Calypso is sole operable light-commercial.</summary>
  public bool LastTrampMode { get; set; }

  public bool LastTrampWon { get; set; }

  public bool LastTrampLost { get; set; }

  public TrampSurvival.Snapshot? LastSurvival { get; set; }

  /// <summary>Copied from the session so the captain tick can arm the fuel levy.</summary>
  public bool Drama { get; set; }

  public string? HomeSystemId { get; set; }

  public LevyState Levy { get; set; }

  public int LevyDay { get; set; }

  /// <summary>True once the dock pause has shown the levy, so a day already spent sailing does not clear it.</summary>
  public bool LevyPresented { get; set; }

  /// <summary>Set by Wait one day. The clock stays put until this or a depart.</summary>
  public bool LevyWait { get; set; }

  public string? LevySystemId { get; set; }

  public VoyageSlip? OpenVoyage { get; set; }

  /// <summary>Ledger length when the route card was last quoted. Copied onto the voyage at depart.</summary>
  public int QuoteEntryCount { get; set; }

  /// <summary>Bank cash when the route card was last quoted. Arrival on the card is this plus the quoted change.</summary>
  public decimal QuoteCash { get; set; }

  public string ArrivalNote { get; set; } = "";

  public int? LevyResolvedDay { get; set; }

  public string LevyNote { get; set; } = "";
}
