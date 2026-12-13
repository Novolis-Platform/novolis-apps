namespace StellarCartography;

/// <summary>Ctrl+click keeps the other stars. A plain click starts over.</summary>
internal static class UniverseSelection
{
    public static void Apply(HashSet<string> selected, string id, bool extend)
    {
        if (!extend)
        {
            selected.Clear();
            selected.Add(id);
            return;
        }

        if (!selected.Add(id))
            selected.Remove(id);
    }
}
