using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Novolis.Avalonia.Ship.Design.Ui;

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

    public void SeedCreateFromCad()
    {
        if (_w._shipDesign.HasShip || _w._shipHost is null)
            return;
        if (!CadStudioShipSeed.TryFromDocument(_w._doc.Document, out var seed))
        {
            _w._feedback.FlashError("Could not measure the CAD envelope for Create ship.");
            return;
        }

        ShipCreatePanel.ApplySeed(
            _w._shipHost,
            seed.Name,
            (decimal)seed.LengthM,
            (decimal)seed.BeamM,
            (decimal)seed.HeightM,
            seed.DeckCount);
        _w._feedback.Flash($"Create ship seeded from CAD · {seed.LengthM:0.##} × {seed.BeamM:0.##} × {seed.HeightM:0.##} m");
    }

}
