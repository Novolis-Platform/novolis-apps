using Novolis.Cad.Primitives;
using Novolis.Cad.Query;

namespace CadStudio;

/// <summary>Measured CAD envelope used to seed a new ship definition.</summary>
internal readonly record struct CadStudioShipSeed(
    string Name,
    float LengthM,
    float BeamM,
    float HeightM,
    int DeckCount)
{
    public static bool TryFromDocument(CadDocument document, out CadStudioShipSeed seed)
    {
        ArgumentNullException.ThrowIfNull(document);
        seed = default;
        if (!CadQuery.TryBounds(document, out var bounds))
            return false;

        var size = bounds.Size;
        var beam = MathF.Max(size.X, 1f);
        var height = MathF.Max(size.Y, 1f);
        var length = MathF.Max(size.Z, 1f);
        var decks = System.Math.Clamp((int)MathF.Round(height / 4f), 1, 20);
        var name = string.IsNullOrWhiteSpace(document.Name) ? "New Ship" : document.Name.Trim();
        seed = new CadStudioShipSeed(name, length, beam, height, decks);
        return true;
    }
}
