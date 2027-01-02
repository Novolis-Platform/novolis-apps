using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Novolis.Agent.Core;
using Novolis.Avalonia.Modeling.Session;

namespace FourDStudio;

internal static class StageFileActions
{
    private static readonly FilePickerFileType StageType = new("Stage (.stage.json)")
    {
        Patterns = ["*.stage.json", "*.stagejson"],
        MimeTypes = ["application/json"],
    };

    private static readonly FilePickerFileType SceneDumpType = new("Scene dump (.nov3djson)")
    {
        Patterns = ["*.nov3djson"],
        MimeTypes = ["application/json"],
    };

    public static async Task<bool> OpenAsync(Control host, FourDStudioSession session, Action<string>? notice = null)
    {
        var files = await Storage(host).OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open Stage",
            AllowMultiple = false,
            FileTypeFilter = [StageType, SceneDumpType, FilePickerFileTypes.All],
        }).ConfigureAwait(true);
        if (files.Count == 0)
            return false;
        var path = files[0].TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            notice?.Invoke("Could not resolve file path.");
            return false;
        }

        var result = await Task.Run(() => session.Execute(new AgentCommand
        {
            ActionId = SceneSessionActionIds.Open,
            Path = path,
        })).ConfigureAwait(true);
        notice?.Invoke(result.Ok ? result.Message : $"Open failed: {result.Message}");
        return result.Ok;
    }

    public static async Task SaveAsync(Control host, FourDStudioSession session, Action<string>? notice = null)
    {
        if (!FourDStudioProductInfo.IsStageFile(session.Scene.DocumentPath))
        {
            await SaveAsAsync(host, session, notice).ConfigureAwait(true);
            return;
        }

        var result = session.Execute(new AgentCommand
        {
            ActionId = SceneSessionActionIds.Save,
            Path = session.Scene.DocumentPath,
        });
        notice?.Invoke(result.Ok ? result.Message : $"Save failed: {result.Message}");
    }

    public static async Task SaveAsAsync(Control host, FourDStudioSession session, Action<string>? notice = null)
    {
        var suggested = SuggestedStageFileName(session);
        var file = await Storage(host).SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save Stage As",
            SuggestedFileName = suggested,
            DefaultExtension = "stage.json",
            FileTypeChoices = [StageType],
        }).ConfigureAwait(true);
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
            return;
        path = EnsureStageExtension(path);

        var result = session.Execute(new AgentCommand
        {
            ActionId = SceneSessionActionIds.Save,
            Path = path,
        });
        notice?.Invoke(result.Ok ? result.Message : $"Save As failed: {result.Message}");
    }

    private static IStorageProvider Storage(Control host) =>
        TopLevel.GetTopLevel(host)?.StorageProvider
        ?? throw new InvalidOperationException("Stage file picker needs a window.");

    private static string SuggestedStageFileName(FourDStudioSession session)
    {
        if (string.IsNullOrWhiteSpace(session.Scene.DocumentPath))
            return Sanitize(session.Scene.Document.Name) + FourDStudioProductInfo.Document;

        var name = Path.GetFileName(session.Scene.DocumentPath);
        if (name.EndsWith(FourDStudioProductInfo.Document, StringComparison.OrdinalIgnoreCase))
            return name;
        if (name.EndsWith(FourDStudioProductInfo.LegacyDocument, StringComparison.OrdinalIgnoreCase))
            return name[..^FourDStudioProductInfo.LegacyDocument.Length] + FourDStudioProductInfo.Document;
        if (name.EndsWith(".nov3djson", StringComparison.OrdinalIgnoreCase))
            return name[..^".nov3djson".Length] + FourDStudioProductInfo.Document;
        return Path.GetFileNameWithoutExtension(name) + FourDStudioProductInfo.Document;
    }

    private static string EnsureStageExtension(string path)
    {
        if (path.EndsWith(FourDStudioProductInfo.Document, StringComparison.OrdinalIgnoreCase))
            return path;
        if (path.EndsWith(FourDStudioProductInfo.LegacyDocument, StringComparison.OrdinalIgnoreCase))
            return path[..^FourDStudioProductInfo.LegacyDocument.Length] + FourDStudioProductInfo.Document;
        if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            return path[..^".json".Length] + FourDStudioProductInfo.Document;
        return path + FourDStudioProductInfo.Document;
    }

    private static string Sanitize(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "stage" : name;
    }
}
