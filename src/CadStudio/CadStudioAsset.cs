using System.Diagnostics;

namespace CadStudio;

/// <summary>Launches Asset Studio on a CAD stock or coating recipe.</summary>
internal static class CadStudioAsset
{
    public static string? FindExecutable()
    {
        var baseDir = AppContext.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(baseDir, "AssetStudio.exe"),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "AssetStudio", "debug", "AssetStudio.exe")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "AssetStudio", "release", "AssetStudio.exe")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "AssetStudio", "Debug", "AssetStudio.exe")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "AssetStudio", "Release", "AssetStudio.exe")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "AssetStudio", "bin", "Debug", "net11.0", "AssetStudio.exe")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "AssetStudio", "bin", "Release", "net11.0", "AssetStudio.exe")),
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    public static ProcessStartInfo CreateStart(string exe, string? recipeId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exe);
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        if (!string.IsNullOrWhiteSpace(recipeId))
        {
            start.ArgumentList.Add("--recipe");
            start.ArgumentList.Add(recipeId);
        }

        return start;
    }
}
