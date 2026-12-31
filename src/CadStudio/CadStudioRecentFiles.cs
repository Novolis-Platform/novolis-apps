namespace CadStudio;

internal static class CadStudioRecentFiles
{
    public static string MenuHeader(string path, IReadOnlyList<string> paths)
    {
        var name = Path.GetFileName(path);
        var duplicates = 0;
        foreach (var candidate in paths)
        {
            if (string.Equals(Path.GetFileName(candidate), name, StringComparison.OrdinalIgnoreCase))
                duplicates++;
        }

        if (duplicates <= 1)
            return name;

        var folder = Path.GetDirectoryName(path);
        return string.IsNullOrWhiteSpace(folder) ? name : $"{name} — {folder}";
    }

    public static bool IsShipPath(string path) =>
        path.EndsWith(".shipjson", StringComparison.OrdinalIgnoreCase);
}
