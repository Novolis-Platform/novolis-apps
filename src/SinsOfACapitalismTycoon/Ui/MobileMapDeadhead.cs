namespace SinsOfACapitalismTycoon.Ui;

/// <summary>
/// Stable accessibility names for empty/deadhead map actions. Visual chrome may be shorter;
/// <see cref="AccessibleDepartEmpty"/> must remain the content-desc / Automation Name.
/// </summary>
internal static class MobileMapDeadhead
{
  public const string AccessiblePrefix = "Depart empty → ";

  public static string AccessibleDepartEmpty(string destinationName) =>
    AccessiblePrefix + destinationName.Trim();

  /// <summary>Compact on-screen label; destination still visible when space allows.</summary>
  public static string VisualDepartEmpty(string destinationName)
  {
    var name = destinationName.Trim();
    if (name.Length <= 22)
      return "Empty → " + name;
    var cut = name.IndexOf('(', StringComparison.Ordinal);
    if (cut > 4)
      name = name[..cut].Trim();
    if (name.Length > 22)
      name = name[..21].TrimEnd() + "…";
    return "Empty → " + name;
  }
}
