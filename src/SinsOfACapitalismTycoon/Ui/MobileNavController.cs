namespace SinsOfACapitalismTycoon.Ui;

/// <summary>
/// Explicit mobile phase stack. Root is always <see cref="MobilePhase.Dock"/>.
/// Settlement back returns to Dock; child screens pop to parent; modals pop.
/// </summary>
internal sealed class MobileNavController
{
  private readonly List<MobilePhase> _stack = [MobilePhase.Dock];

  public MobilePhase Current => _stack[^1];

  public IReadOnlyList<MobilePhase> Stack => _stack;

  public bool CanGoBack => _stack.Count > 1;

  public string Breadcrumb => string.Join(" › ", _stack.Select(Label));

  public static string Label(MobilePhase phase) => phase switch
  {
    MobilePhase.Dock => "Dock",
    MobilePhase.Settlement => "Voyage settled",
    MobilePhase.Map => "Route map",
    MobilePhase.Market => "Market",
    MobilePhase.Jobs => "Contracts",
    MobilePhase.Ship => "Ship",
    MobilePhase.Ledger => "Ledger",
    MobilePhase.Departure => "Depart",
    MobilePhase.InFlight => "In transit",
    _ => phase.ToString(),
  };

  public void ResetToDock()
  {
    _stack.Clear();
    _stack.Add(MobilePhase.Dock);
  }

  /// <summary>Open a child phase. Replaces if already current; clears Settlement when leaving it.</summary>
  public void Navigate(MobilePhase phase)
  {
    if (phase == MobilePhase.Dock)
    {
      ResetToDock();
      return;
    }

    if (Current == phase)
      return;

    // Settlement is a modal overlay over Dock — opening a root tab replaces it.
    if (Current == MobilePhase.Settlement && IsRootTab(phase))
    {
      _stack.Clear();
      _stack.Add(MobilePhase.Dock);
      if (phase != MobilePhase.Dock)
        _stack.Add(phase);
      return;
    }

    if (IsRootTab(phase))
    {
      _stack.Clear();
      _stack.Add(MobilePhase.Dock);
      if (phase != MobilePhase.Dock)
        _stack.Add(phase);
      return;
    }

    _stack.Add(phase);
  }

  /// <summary>Push Settlement on top of Dock without losing Dock as root.</summary>
  public void OpenSettlement()
  {
    _stack.Clear();
    _stack.Add(MobilePhase.Dock);
    _stack.Add(MobilePhase.Settlement);
  }

  /// <summary>Replace the stack with Dock → InFlight for a voyage beat.</summary>
  public void OpenInFlight()
  {
    _stack.Clear();
    _stack.Add(MobilePhase.Dock);
    _stack.Add(MobilePhase.InFlight);
  }

  /// <summary>
  /// Android / chrome back. Settlement → Dock. InFlight stays (voyage owns the beat).
  /// Child → parent. At Dock root returns false (host may exit or ignore).
  /// </summary>
  public bool TryHandleBack()
  {
    if (_stack.Count <= 1)
      return false;

    if (Current == MobilePhase.Settlement)
    {
      ResetToDock();
      return true;
    }

    // Underway / cast-off screen: back is a no-op consume so Android does not leave the app.
    if (Current == MobilePhase.InFlight)
      return true;

    _stack.RemoveAt(_stack.Count - 1);
    if (_stack.Count == 0)
      _stack.Add(MobilePhase.Dock);
    return true;
  }

  public string Serialize() => string.Join(',', _stack.Select(p => ((int)p).ToString()));

  public void Restore(string? serialized)
  {
    if (string.IsNullOrWhiteSpace(serialized))
    {
      ResetToDock();
      return;
    }

    var parts = serialized.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    var restored = new List<MobilePhase>();
    foreach (var part in parts)
    {
      if (!int.TryParse(part, out var value) || !Enum.IsDefined(typeof(MobilePhase), value))
      {
        ResetToDock();
        return;
      }

      restored.Add((MobilePhase)value);
    }

    if (restored.Count == 0 || restored[0] != MobilePhase.Dock)
    {
      ResetToDock();
      return;
    }

    _stack.Clear();
    _stack.AddRange(restored);
  }

  private static bool IsRootTab(MobilePhase phase) =>
    phase is MobilePhase.Dock or MobilePhase.Map or MobilePhase.Market
      or MobilePhase.Jobs or MobilePhase.Ship or MobilePhase.Ledger;
}
