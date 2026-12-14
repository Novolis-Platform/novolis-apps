using System.Text.Json;
using System.Text.Json.Serialization;

namespace StellarCartography;

/// <summary>Decisions about what a catalog star or an invented place is. The catalog itself stays untouched.</summary>
public sealed class UniverseDocument
{
    public int Revision { get; set; } = 1;

    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;

    /// <summary>150pc, 250pc, or 500pc.</summary>
    public string Catalog { get; set; } = "150pc";

    public List<UniversePlace> Places { get; set; } = [];

    public List<UniverseRoute> Routes { get; set; } = [];

    public static UniverseDocument Empty() => new();

    public UniversePlace? Find(string id) =>
        Places.FirstOrDefault(place => string.Equals(place.Id, id, StringComparison.OrdinalIgnoreCase));

    public void Upsert(UniversePlace place)
    {
        var index = Places.FindIndex(candidate => string.Equals(candidate.Id, place.Id, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
            Places.Add(place);
        else
            Places[index] = place;
        UpdatedUtc = DateTime.UtcNow;
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static UniverseDocument FromJson(string json)
    {
        var document = JsonSerializer.Deserialize<UniverseDocument>(json, JsonOptions)
            ?? throw new InvalidOperationException("The universe file was empty.");
        document.Places ??= [];
        document.Routes ??= [];
        if (string.IsNullOrWhiteSpace(document.Catalog))
            document.Catalog = "150pc";
        return document;
    }

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}
