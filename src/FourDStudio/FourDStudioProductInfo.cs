namespace FourDStudio;

public static class FourDStudioProductInfo
{
    public const string ApplicationName = "Novolis 4D Studio";
    public const string GraphicalProfile = "Novolis.GraphicalProfile";
    public const string Document = ".stage.json";
    public const string LegacyDocument = ".stagejson";

    public static bool IsStageFile(string? path) =>
        !string.IsNullOrWhiteSpace(path)
        && (path.EndsWith(Document, StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(LegacyDocument, StringComparison.OrdinalIgnoreCase));
}
