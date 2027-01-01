using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Novolis.Agent.Core;
using Novolis.Avalonia.Modeling.Session;

namespace FourDStudio;

internal static class StageFileActions
{
    private static readonly FilePickerFileType StageType = new("Stage (.stagejson)")
    {
        Patterns = ["*.stagejson"],
        MimeTypes = ["application/json"],
    };

    private static readonly FilePickerFileType SceneDumpType = new("Scene dump (.nov3djson)")
    {
        Patterns = ["*.nov3djson"],
        MimeTypes = ["application/json"],
    };

    public static async Task OpenAsync(Control host, FourDStudioSession session, Action<string>? notice = null)
    {
        var files = await Storage(host).OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open Stage",
            AllowMultiple = false,
            FileTypeFilter = [StageType, SceneDumpType, FilePickerFileTypes.All],
        }).ConfigureAwait(true);
        if (files.Count == 0)
            return;
        var path = files[0].TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            notice?.Invoke("Could not resolve file path.");
            return;
        }

        var result = session.Execute(new AgentCommand
        {
            ActionId = SceneSessionActionIds.Open,
            Path = path,
        });
        notice?.Invoke(result.Ok ? result.Message : $"Open failed: {result.Message}");
    }

    public static async Task SaveAsync(Control host, FourDStudioSession session, Action<string>? notice = null)
    {
        if (string.IsNullOrWhiteSpace(session.Scene.DocumentPath)
            || session.Scene.DocumentPath.EndsWith(".nov3djson", StringComparison.OrdinalIgnoreCase))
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
        var suggested = string.IsNullOrWhiteSpace(session.Scene.DocumentPath)
            ? $"{Sanitize(session.Scene.Document.Name)}.stagejson"
            : Path.ChangeExtension(Path.GetFileName(session.Scene.DocumentPath), ".stagejson");
        var file = await Storage(host).SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save Stage As",
            SuggestedFileName = suggested,
            DefaultExtension = "stagejson",
            FileTypeChoices = [StageType],
        }).ConfigureAwait(true);
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
            return;
        if (!path.EndsWith(".stagejson", StringComparison.OrdinalIgnoreCase))
            path += ".stagejson";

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

    private static string Sanitize(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "stage" : name;
    }
}
