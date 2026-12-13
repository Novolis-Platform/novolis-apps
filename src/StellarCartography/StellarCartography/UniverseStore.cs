using Novolis.Avalonia.Mobile;

namespace StellarCartography;

/// <summary>The universe file on this device, and a mirror in the books checkout when that folder is present.</summary>
public sealed class UniverseStore(IAppDataPaths paths)
{
    public string LocalPath { get; } = Path.Combine(paths.RootDirectory, "universe.cartography.json");

    public string SettingsPath { get; } = Path.Combine(paths.RootDirectory, "universe.settings.json");

    public UniverseSettings Settings { get; } = LoadSettings(paths);

    static UniverseSettings LoadSettings(IAppDataPaths paths)
    {
        Directory.CreateDirectory(paths.RootDirectory);
        var settingsPath = Path.Combine(paths.RootDirectory, "universe.settings.json");
        var settings = UniverseSettings.Load(settingsPath);
        settings.Save(settingsPath);
        return settings;
    }

    public UniverseDocument Load()
    {
        if (File.Exists(LocalPath))
        {
            try
            {
                return UniverseDocument.FromJson(File.ReadAllText(LocalPath));
            }
            catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or InvalidOperationException)
            {
                return UniverseDocument.Empty();
            }
        }

        var mirror = Settings.WorkingCopyPath();
        if (mirror is not null && File.Exists(mirror))
        {
            var document = UniverseDocument.FromJson(File.ReadAllText(mirror));
            File.WriteAllText(LocalPath, document.ToJson());
            return document;
        }

        return UniverseDocument.Empty();
    }

    public void Save(UniverseDocument document)
    {
        Directory.CreateDirectory(paths.RootDirectory);
        var json = document.ToJson();
        File.WriteAllText(LocalPath, json);
        var mirror = Settings.WorkingCopyPath();
        if (mirror is null)
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(mirror)!);
        File.WriteAllText(mirror, json);
    }
}
