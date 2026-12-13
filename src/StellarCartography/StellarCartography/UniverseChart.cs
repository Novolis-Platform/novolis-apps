using System.Globalization;

namespace StellarCartography;

/// <summary>Paints saved decisions onto a generated catalog.</summary>
internal static class UniverseChart
{
    public static CartographyCatalogVolume Volume(string catalog) => catalog switch
    {
        "250pc" => CartographyCatalogVolume.HygFull250pc,
        "500pc" => CartographyCatalogVolume.HygFull500pc,
        _ => CartographyCatalogVolume.HygFull150pc,
    };

    public static string CatalogName(CartographyCatalogVolume volume) => volume switch
    {
        CartographyCatalogVolume.HygFull250pc => "250pc",
        CartographyCatalogVolume.HygFull500pc => "500pc",
        _ => "150pc",
    };

    public static CartographyProject Open(UniverseDocument document)
    {
        var project = CartographyProject.CreateGeneratedCatalog(Volume(document.Catalog));
        foreach (var place in document.Places)
            Apply(project, place);
        return project;
    }

    public static void Apply(CartographyProject project, UniversePlace place)
    {
        var kind = Enum.TryParse<CartographyStarKind>(place.Kind, ignoreCase: true, out var parsed)
            ? parsed
            : CartographyStarKind.Star;
        var existing = project.Stars.FirstOrDefault(star => string.Equals(star.Id, place.Id, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            if (!place.Waypoint)
                return;
            var name = string.IsNullOrWhiteSpace(place.FictionName) ? place.Id : place.FictionName.Trim();
            project.AddStar(new CartographyStar(place.Id, name, place.X, place.Y, place.Z, kind));
            return;
        }

        var fiction = string.IsNullOrWhiteSpace(place.FictionName) ? existing.Name : place.FictionName.Trim();
        project.ReplaceStar(existing with { Name = fiction, Kind = kind });
    }

    public static UniversePlace Capture(CartographyStar star, string fictionName, CartographyStarKind kind, string note, bool waypoint) =>
        new()
        {
            Id = star.Id,
            FictionName = fictionName.Trim(),
            Kind = kind.ToString(),
            Note = note.Trim(),
            Waypoint = waypoint,
            X = star.X,
            Y = star.Y,
            Z = star.Z,
        };

    public static string Stamp(DateTime utc) =>
        utc.ToUniversalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC";
}
