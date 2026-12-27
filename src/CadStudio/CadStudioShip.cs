using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Novolis.Agent.Core;
using Novolis.Avalonia.Modeling;
using Novolis.Avalonia.Modeling.Services;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Avalonia.Modeling.Ui;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.Agent.Protocol;
using Novolis.Avalonia.Cad.Commands;
using Novolis.Avalonia.Cad.Core;
using Novolis.Avalonia.Cad.Services;
using Novolis.Avalonia.Cad.Session;
using Novolis.Avalonia.Cad.Ui;
using Novolis.Avalonia.GraphicalProfile;
using Novolis.Avalonia.Ship.Design;
using Novolis.Avalonia.Ship.Design.Services;
using Novolis.Avalonia.Ship.Design.Session;
using Novolis.Ship.Design;
using Novolis.Avalonia.Studio;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge;
using Novolis.Modeling;

namespace CadStudio;

internal sealed class CadStudioShip
{
    private readonly MainWindow _w;
    public CadStudioShip(MainWindow window) => _w = window;

    public async Task OnOpenShipAsync()
    {
        var files = await _w.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open Ship JSON",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Ship JSON") { Patterns = ["*.shipjson"] },
            ],
        });
        if (files.Count == 0)
            return;

        var path = files[0].TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            _w._feedback.FlashError("Could not open ship file");
            return;
        }

        _w.OpenShipPath(path);
    }

    public void OpenShipPath(string path)
    {
        try
        {
            _w._shipDesign.OpenFromPath(path);
            _w.SetStudioWorkspace(StudioWorkspace.Ship);
            _w._feedback.Flash($"Opened {Path.GetFileName(path)}");
            _w.RefreshTitle();
        }
        catch (Exception ex)
        {
            _w._feedback.FlashError($"Open ship failed: {ex.Message}");
        }
    }

    public async Task OnSaveShipAsAsync()
    {
        var suggested = _w._shipDesign.HasShip
            ? $"{_w._shipDesign.Design.Ship.Name}.shipjson"
            : "ship.shipjson";
        var file = await _w.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save Ship JSON As",
            SuggestedFileName = suggested,
            DefaultExtension = "shipjson",
            FileTypeChoices =
            [
                new FilePickerFileType("Ship JSON") { Patterns = ["*.shipjson"] },
            ],
        });
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
            return;

        if (!path.EndsWith(".shipjson", StringComparison.OrdinalIgnoreCase))
            path += ".shipjson";

        _w._shipDesign.SaveTo(path);
        _w._feedback.Flash($"Saved {Path.GetFileName(path)}");
        _w.RefreshTitle();
    }

}
