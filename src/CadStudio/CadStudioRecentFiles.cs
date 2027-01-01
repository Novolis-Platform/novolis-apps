namespace CadStudio;

internal static class CadStudioRecentFiles
{
    public static string MenuHeader(string path, IReadOnlyList<string> paths)
    {
        var name = FileName(path);
        var duplicates = 0;
        foreach (var candidate in paths)
        {
            if (string.Equals(FileName(candidate), name, StringComparison.OrdinalIgnoreCase))
                duplicates++;
        }

        if (duplicates <= 1)
            return name;

        var folder = DirectoryName(path);
        return string.IsNullOrWhiteSpace(folder) ? name : $"{name} — {folder}";
    }

    static string FileName(string path)
    {
        var trimmed = path.TrimEnd('\\', '/');
        var slash = trimmed.LastIndexOfAny(['\\', '/']);
        return slash < 0 ? trimmed : trimmed[(slash + 1)..];
    }

    static string? DirectoryName(string path)
    {
        var trimmed = path.TrimEnd('\\', '/');
        var slash = trimmed.LastIndexOfAny(['\\', '/']);
        return slash <= 0 ? null : trimmed[..slash];
    }

    public static bool IsShipPath(string path) =>
        path.EndsWith(".shipjson", StringComparison.OrdinalIgnoreCase);
}
