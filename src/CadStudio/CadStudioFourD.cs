using System.Diagnostics;

namespace CadStudio;

/// <summary>Launches 4D Studio on the current CAD document or an exported scene.</summary>
internal static class CadStudioFourD
{
    public static string? FindExecutable()
    {
        var baseDir = AppContext.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(baseDir, "FourDStudio.exe"),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "FourDStudio", "bin", "Debug", "net11.0", "FourDStudio.exe")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "FourDStudio", "bin", "Release", "net11.0", "FourDStudio.exe")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "FourDStudio", "debug", "FourDStudio.exe")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "FourDStudio", "release", "FourDStudio.exe")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "FourDStudio", "Debug", "FourDStudio.exe")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "FourDStudio", "Release", "FourDStudio.exe")),
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    public static ProcessStartInfo CreateStart(string exe, string cadOrScenePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exe);
        ArgumentException.ThrowIfNullOrWhiteSpace(cadOrScenePath);
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        if (cadOrScenePath.EndsWith(".cadjson", StringComparison.OrdinalIgnoreCase))
        {
            start.ArgumentList.Add("--link");
            start.ArgumentList.Add(cadOrScenePath);
        }
        else
        {
            start.ArgumentList.Add("--open");
            start.ArgumentList.Add(cadOrScenePath);
        }

        return start;
    }
}
