using System.Diagnostics;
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

internal sealed class CadStudioFiles
{
    private readonly MainWindow _w;
    public CadStudioFiles(MainWindow window) => _w = window;

    public async Task OnImportDxfAsync()
    {
        if (_w._workspace == StudioWorkspace.Ship)
        {
            _w._feedback.FlashError("DXF import is available in generic CAD modes.");
            return;
        }

        var files = await _w.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import DXF",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("DXF") { Patterns = ["*.dxf"] },
            ],
        });
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (string.IsNullOrWhiteSpace(path))
            return;

        var result = _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.ImportDxf,
            Path = path,
        });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
        {
            _w._bridgeDirty = true;
            _w._feedback.Flash(result.Message);
            _w.InvalidateDraftViews();
            _w.RefreshTitle();
        }
    }

    public async Task OnImportMeshAsync(string actionId, string extension, string label)
    {
        if (_w._workspace == StudioWorkspace.Ship)
        {
            _w._feedback.FlashError($"{label} import is available in generic CAD modes.");
            return;
        }

        var files = await _w.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = $"Import {label}",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType(label) { Patterns = [$"*.{extension}"] },
            ],
        });
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (string.IsNullOrWhiteSpace(path))
            return;

        var result = _w._cad.Execute(new CadCommandDto
        {
            ActionId = actionId,
            Path = path,
        });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
        {
            _w._bridgeDirty = true;
            _w._feedback.Flash(result.Message);
            _w.InvalidateDraftViews();
            _w.RefreshTitle();
        }
    }

    public async Task OnExportCadAsync(string actionId, string extension, string label, string? view = null)
    {
        if (_w._workspace == StudioWorkspace.Ship)
        {
            _w._feedback.FlashError($"{label} export is available in generic CAD modes.");
            return;
        }

        var stem = Path.GetFileNameWithoutExtension(_w._doc.DocumentPath);
        if (string.IsNullOrWhiteSpace(stem))
            stem = "cad-document";
        var file = await _w.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = $"Export {label}",
            SuggestedFileName = $"{stem}.{extension}",
            DefaultExtension = extension,
            FileTypeChoices =
            [
                new FilePickerFileType(label) { Patterns = [$"*.{extension}"] },
            ],
        });
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
            return;

        var result = _w._cad.Execute(new CadCommandDto
        {
            ActionId = actionId,
            Path = path,
            Kind = view,
        });
        if (result.Ok)
            _w._feedback.Flash(result.Message);
        else
            _w._feedback.FlashError(result.Message);
    }

    public async Task OnInsertUnitAsync()
    {
        var files = await _w.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Insert CAD unit",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("CadJSON") { Patterns = ["*.cadjson", "*.json"] },
            ],
        });
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return;
        try
        {
            var name = Path.GetFileNameWithoutExtension(path);
            _w._doc.InsertUnit(path, name, 0f, 0f, 0f);
            _w._feedback.SetStatus($"Inserted {name}");
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or InvalidDataException)
        {
            _w._feedback.FlashError(ex.Message);
        }
    }

    public async Task OnInsertReferenceAsync()
    {
        var files = await _w.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Insert CADJSON reference",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("CadJSON") { Patterns = ["*.cadjson", "*.json"] },
            ],
        });
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return;
        var result = _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.InsertReference,
            Path = path,
            Prompt = Path.GetFileNameWithoutExtension(path),
        });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
        {
            _w._feedback.SetStatus(result.Message);
            _w.InvalidateDraftViews();
        }
    }

    public async Task OnSaveAsAsync()
    {
        if (_w._workspace == StudioWorkspace.Ship)
        {
            await _w.OnSaveShipAsAsync();
            return;
        }

        var file = await _w.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save CADJSON As",
            SuggestedFileName = string.IsNullOrWhiteSpace(_w._doc.DocumentPath)
                ? "untitled.cadjson"
                : Path.GetFileName(_w._doc.DocumentPath),
            DefaultExtension = "cadjson",
            FileTypeChoices =
            [
                new FilePickerFileType("CADJSON") { Patterns = ["*.cadjson"] },
            ],
        });
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
            return;

        if (!path.EndsWith(".cadjson", StringComparison.OrdinalIgnoreCase)
            && !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            path += ".cadjson";
        }

        try
        {
            _w._doc.SaveTo(path);
            _w._settings.Save();
            _w._feedback.Flash($"Saved {Path.GetFileName(path)}");
        }
        catch (Exception ex)
        {
            _w._feedback.FlashError($"Save As failed: {ex.Message}");
        }
    }

    public async Task OnExportPhysAsync()
    {
        if (_w._workspace == StudioWorkspace.Ship)
        {
            _w._feedback.FlashError("CAD Phys export is available in generic CAD modes.");
            return;
        }

        var suggested = Path.ChangeExtension(
                            Path.GetFileName(_w._doc.DocumentPath),
                            ".cadphys.json")
                        ?? "cad-document.cadphys.json";
        var file = await _w.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export CAD Phys JSON",
            SuggestedFileName = suggested,
            DefaultExtension = "cadphys.json",
            FileTypeChoices =
            [
                new FilePickerFileType("CAD Phys JSON") { Patterns = ["*.cadphys.json", "*.json"] },
            ],
        });
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
            return;

        var result = _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.ExportPhys,
            Path = path,
        });
        if (result.Ok)
            _w._feedback.Flash(result.Message);
        else
            _w._feedback.FlashError(result.Message);
    }

    public async Task OnDumpArtifactsAsync()
    {
        if (_w._workspace == StudioWorkspace.Ship)
        {
            _w._feedback.FlashError("Artifact dumps are available in generic CAD modes.");
            return;
        }

        if (_w._dumpBusy)
            return;

        _w._dumpBusy = true;
        try
        {
            var previous = _w._workspace;
            var result = await _w._artifacts.DumpAllAsync(
                _w,
                _w._cadEditor.DraftViewport,
                _w._cadEditor.ModelHost,
                ensureModelViewAsync: async () =>
                {
                    _w._cadHost.IsVisible = true;
                    _w._sceneHost.IsVisible = false;
                    _w._cadEditor.IsVisible = true;
                    _w._cad.Execute(new CadCommandDto
                    {
                        ActionId = CadSessionActionIds.SetWorkspace,
                        Workspace = CadWorkspaceMapping.ToStorage(CadWorkspace.Preview),
                    });
                    await Task.Delay(80);
                },
                ensureDraftViewAsync: async () =>
                {
                    _w.SetStudioWorkspace(StudioWorkspace.Draft2D);
                    await Task.Delay(40);
                });

            _w.SetStudioWorkspace(previous);
            var outputs = new List<string> { $"doc={Path.GetFileName(result.DocumentPath)}" };
            if (result.DraftPngPath is not null)
                outputs.Add("draft.png");
            if (result.ModelPngPath is not null)
                outputs.Add("model.png");
            if (result.WindowPngPath is not null)
                outputs.Add("window.png");
            _w._feedback.Flash($"Dump → {_w._artifacts.DumpsDirectory} ({string.Join(", ", outputs)})");
        }
        catch (Exception ex)
        {
            _w._feedback.FlashError($"Dump failed: {ex.Message}");
        }
        finally
        {
            _w._dumpBusy = false;
        }
    }

    public async Task OnExportSceneAsync()
    {
        if (_w._workspace == StudioWorkspace.Ship)
        {
            if (!_w._shipDesign.HasShip)
            {
                _w._feedback.FlashError("Create a ship before exporting a scene.");
                return;
            }

            var shipScenePath = Path.Combine(
                _w._shipDesign.DataRoot,
                "exports",
                "ship-analyze.nov3djson");
            Directory.CreateDirectory(Path.GetDirectoryName(shipScenePath)!);
            var evaluation = ShipDesignEvaluator.Evaluate(_w._shipDesign.Design, shipScenePath);
            _w._feedback.Flash(
                $"Scene export · {evaluation.MeshNodeCount} meshes · {evaluation.CutoutCount} cutouts → {shipScenePath}");
            return;
        }

        var suggested = Path.ChangeExtension(Path.GetFileName(_w._doc.DocumentPath), ".nov3djson") ?? "studio.nov3djson";
        var file = await _w.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export Scene (.nov3djson)",
            SuggestedFileName = suggested,
            DefaultExtension = "nov3djson",
            FileTypeChoices =
            [
                new FilePickerFileType("Novolis Scene") { Patterns = ["*.nov3djson"] },
            ],
        });
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
            return;

        var result = _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.ExportScene,
            Path = path,
        });
        if (result.Ok)
            _w._feedback.Flash(result.Message);
        else
            _w._feedback.FlashError(result.Message);
    }

    public void OnOpenInFourD()
    {
        if (_w._workspace == StudioWorkspace.Ship)
        {
            _w._feedback.FlashError("Export the ship scene, then open that publication in 4D Studio.");
            return;
        }

        var path = _w._doc.DocumentPath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            _w._feedback.FlashError("Save the CAD document before opening it in 4D Studio.");
            return;
        }

        var exe = CadStudioFourD.FindExecutable();
        if (exe is null)
        {
            _w._feedback.FlashError("4D Studio executable was not found.");
            return;
        }

        Process.Start(CadStudioFourD.CreateStart(exe, path));
        _w._feedback.Flash("Opened 4D Studio on " + Path.GetFileName(path));
    }

    public void OnOpenAssetStudio()
    {
        var exe = CadStudioAsset.FindExecutable();
        if (exe is null)
        {
            _w._feedback.FlashError("Asset Studio executable was not found.");
            return;
        }

        var recipeId = SelectedLookId();
        Process.Start(CadStudioAsset.CreateStart(exe, recipeId));
        _w._feedback.Flash(string.IsNullOrWhiteSpace(recipeId)
            ? "Opened Asset Studio."
            : "Opened Asset Studio · " + recipeId);
    }

    private string? SelectedLookId()
    {
        var selected = _w._doc.Document.Entities.FirstOrDefault(entity => entity.Id == _w._doc.SelectedId);
        if (selected is null)
            return null;
        if (!string.IsNullOrWhiteSpace(selected.Coating))
            return selected.Coating;
        return string.IsNullOrWhiteSpace(selected.Material) ? null : selected.Material;
    }

    public void OnSave()
    {
        if (_w._workspace == StudioWorkspace.Ship)
        {
            _w._shipDesign.Save();
            if (_w._shipDesign.Path is { } shipPath)
            {
                _w._settings.RememberRecentDocument(shipPath);
                _w._feedback.Flash($"Saved {Path.GetFileName(shipPath)}");
            }
            else
            {
                _w._feedback.Flash("Create a ship before saving.");
            }

            _w.RefreshTitle();
            return;
        }

        if (string.IsNullOrWhiteSpace(_w._doc.DocumentPath))
        {
            _ = OnSaveAsAsync();
            return;
        }

        _w._documentWatch?.IgnoreOwnWrite();
        var cad = _w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.Save });
        if (cad.Ok)
            _w._feedback.Flash(cad.Message);
        else
            _w._feedback.FlashError(cad.Message);
    }

    public async Task OnNewAsync()
    {
        if (_w._workspace == StudioWorkspace.Ship)
        {
            _w._shipDesign.ClearToBlank();
            _w._feedback.Flash("New ship design");
            _w.RefreshTitle();
            await Task.CompletedTask;
            return;
        }

        if (!await _w.ConfirmLeaveAsync())
            return;

        _w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.New });
        _w._bridgeDirty = true;
        _w._views.ResetViewMemory();
        _w.SetStudioWorkspace(StudioWorkspace.Draft2D);
        _w._feedback.Flash("New Cad document");
    }

    public async Task OnOpenAsync()
    {
        var files = await _w.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open CAD document",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("CadJSON") { Patterns = ["*.cadjson", "*.json"] },
                FilePickerFileTypes.All,
            ],
        });
        if (files.Count == 0)
            return;
        var path = files[0].TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            _w._feedback.FlashError("Could not open file");
            return;
        }

        await OpenDocumentPathAsync(path);
    }

    public async Task OnOpenRecentAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            _w._feedback.FlashError("Recent file is missing");
            return;
        }

        await OpenDocumentPathAsync(path);
    }

    public void OnClearRecent()
    {
        _w._settings.ClearRecentDocuments();
        _w._feedback.Flash("Cleared recent files");
    }

    private async Task OpenDocumentPathAsync(string path)
    {
        if (CadStudioRecentFiles.IsShipPath(path))
        {
            _w.OpenShipPath(path);
            return;
        }

        if (!await _w.ConfirmLeaveAsync())
            return;

        var result = _w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.Open, Path = path });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
        {
            _w._bridgeDirty = true;
            _w._views.ResetViewMemory();
            _w.SetStudioWorkspace(CadStudioOpen.WorkspaceAfterOpen(_w._workspace, _w._walkabout));
            _w._cadEditor.Fit();
            _w._feedback.Flash(result.Message);
        }
    }

}
