using Avalonia.Platform.Storage;
using BooksWriterStudio.Services;
using BooksWriterStudio.Ui;

namespace BooksWriterStudio.Shell;

/// <summary>Hosts the independent cartography workspace without touching book state.</summary>
internal sealed class CartographyScreen
{
    readonly WriterShell _shell;
    CartographyWorkspace? _workspace;
    CartographyCatalogVolume _catalogVolume = CartographyCatalogVolume.HygFull500pc;

    public CartographyScreen(WriterShell shell) => _shell = shell;

    public void Wire() => _shell.Surface.CartographyRequested += (_, _) => Show();

    public void Show()
    {
        _shell.View.Place = StudioPlace.Cartography;
        _shell.Surface.ActiveMenu = "Cartography";
        _workspace ??= CreateWorkspace();
        _shell.Surface.ShowCartography(_workspace);
    }

    CartographyWorkspace CreateWorkspace()
    {
        var workspace = new CartographyWorkspace(
            CartographyProject.CreateGeneratedCatalog(_catalogVolume),
            _catalogVolume);
        workspace.BackRequested += (_, _) => _shell.Library.Show();
        workspace.ExportRequested += async (_, kind) => await ExportAsync(workspace, kind);
        workspace.CatalogVolumeRequested += (_, volume) =>
        {
            _catalogVolume = volume;
            _workspace = CreateWorkspace();
            _shell.Surface.ShowCartography(_workspace);
        };
        return workspace;
    }

    async Task ExportAsync(CartographyWorkspace workspace, CartographyExportKind kind)
    {
        try
        {
            var png = kind == CartographyExportKind.Png;
            using var destination = await _shell.Window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = png ? "Export cartography PNG" : "Export cartography SVG",
                SuggestedFileName = png ? "stellar-cartography.png" : "stellar-cartography.svg",
                DefaultExtension = png ? "png" : "svg",
                ShowOverwritePrompt = true,
                FileTypeChoices =
                [
                    png
                        ? new FilePickerFileType("PNG image")
                        {
                            Patterns = ["*.png"],
                            MimeTypes = ["image/png"],
                        }
                        : new FilePickerFileType("SVG image")
                        {
                            Patterns = ["*.svg"],
                            MimeTypes = ["image/svg+xml"],
                        },
                ],
            });
            var path = destination?.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(path))
                return;

            var saved = png ? workspace.TryExportPng(path) : workspace.TryExportSvg(path);
            if (saved)
                _shell.Feedback.Flash($"Exported {destination!.Name}.");
            else
                _shell.Feedback.FlashError("The cartography rendering could not be exported.");
        }
        catch (Exception ex)
        {
            _shell.Feedback.FlashError($"Could not export cartography: {ex.Message}");
        }
    }
}
