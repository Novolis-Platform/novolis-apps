using System.Text.Json;

namespace StellarCartography;

/// <summary>Where the chart is stored and which books repository receives the copy.</summary>
public sealed class UniverseSettings
{
    public string RepositoryRoot { get; set; } = "";

    public string Owner { get; set; } = "frankhaugen";

    public string Repo { get; set; } = "books";

    public string GitHubPath { get; set; } = "src/Fiction/galactic-confederation/universe.cartography.json";

    public string GitHubClientId { get; set; } = "Iv23lieombuYLqbFAsY9";

    public static UniverseSettings Load(string path)
    {
        if (!File.Exists(path))
            return Discover();
        try
        {
            var settings = JsonSerializer.Deserialize<UniverseSettings>(File.ReadAllText(path), UniverseDocument.JsonOptions)
                ?? Discover();
            if (string.IsNullOrWhiteSpace(settings.RepositoryRoot))
                settings.RepositoryRoot = Discover().RepositoryRoot;
            return settings;
        }
        catch (JsonException)
        {
            return Discover();
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, UniverseDocument.JsonOptions));
    }

    public static UniverseSettings Discover()
    {
        var settings = new UniverseSettings();
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var candidate in new[]
        {
            Environment.GetEnvironmentVariable("NOVOLIS_BOOKS_ROOT"),
            string.IsNullOrWhiteSpace(profile) ? null : Path.Combine(profile, "repos", "books"),
            Path.Combine("D:", "repos", "books"),
        })
        {
            if (string.IsNullOrWhiteSpace(candidate) || !Directory.Exists(candidate))
                continue;
            if (!Directory.Exists(Path.Combine(candidate, "src", "Fiction")))
                continue;
            settings.RepositoryRoot = candidate;
            break;
        }

        return settings;
    }

    public string? WorkingCopyPath()
    {
        if (string.IsNullOrWhiteSpace(RepositoryRoot) || !Directory.Exists(RepositoryRoot))
            return null;
        return Path.Combine(RepositoryRoot, GitHubPath.Replace('/', Path.DirectorySeparatorChar));
    }
}
