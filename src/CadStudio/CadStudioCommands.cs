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

internal sealed class CadStudioCommands
{
    private readonly MainWindow _w;
    public CadStudioCommands(MainWindow window) => _w = window;

    public void InvalidateDraftViews()
    {
        if (_w._cadEditor is null)
            return;
        _w._cadEditor.DraftViewport.InvalidateVisual();
        _w._cadEditor.Draft3DViewport.Refresh();
    }

    public void ExecTool(string tool) =>
        _w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.SetTool, Tool = tool });

    public void ExecCadPose(string pose)
    {
        var result = _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.PoseMannequin,
            Mode = pose,
            Properties = new Dictionary<string, string> { ["pose"] = pose },
        });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
        {
            _w._feedback.SetStatus($"OK — pose {pose}");
            _w.InvalidateDraftViews();
        }
    }

    public async Task ExecFeatureAsync(string actionId, string title, float fallback, string property)
    {
        var value = await _w.AskNumberAsync(title, fallback);
        if (value is null)
            return;
        if (property == "height")
            _w.ExecCad(actionId, height: value);
        else if (property == "diameter")
            _w.ExecCad(actionId, diameter: value);
        else if (property == "radius")
            _w.ExecCad(actionId, radius: value);
        else if (property == "distance")
            _w.ExecCad(actionId, distance: value);
        else
            ExecProps(actionId, new Dictionary<string, string>
            {
                [property] = value.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
            });
    }

    public void ExecProps(string actionId, Dictionary<string, string> properties)
    {
        var result = _w._cad.Execute(new CadCommandDto { ActionId = actionId, Properties = properties });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
        {
            _w._feedback.SetStatus($"OK — {actionId}");
            _w.InvalidateDraftViews();
        }
    }

    public void ExecBoolean(string operation)
    {
        var result = _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.Boolean,
            Operation = operation,
        });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
        {
            _w._feedback.SetStatus($"OK — boolean {operation}");
            _w.InvalidateDraftViews();
        }
    }

    public async Task OnPaintFaceAsync()
    {
        if (_w._doc.SelectedComponent is not { Kind: CadComponentKind.Face })
        {
            _w._feedback.FlashError("Select a face first.");
            return;
        }

        var coating = await _w.AskTextAsync("Paint face coating", "primer");
        if (string.IsNullOrWhiteSpace(coating))
            return;
        var result = _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.Paint,
            Kind = coating.Trim(),
        });
        Report(result, CadSessionActionIds.Paint);
    }

    public async Task OnDecalAsync()
    {
        if (_w._doc.SelectedComponent is not { Kind: CadComponentKind.Face })
        {
            _w._feedback.FlashError("Select a face first.");
            return;
        }

        var artwork = await _w.AskTextAsync("Decal artwork", "mark");
        if (string.IsNullOrWhiteSpace(artwork))
            return;
        var result = _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.Decal,
            Kind = artwork.Trim(),
            Properties = new Dictionary<string, string>
            {
                ["u"] = "0",
                ["v"] = "0",
                ["width"] = "0.1",
                ["height"] = "0.1",
            },
        });
        Report(result, CadSessionActionIds.Decal);
    }

    public async Task OnMoveByDistanceAsync()
    {
        var text = await _w.AskTextAsync("Move by distance (dx, dy, dz meters)", "1, 0, 0");
        if (string.IsNullOrWhiteSpace(text))
            return;
        var result = _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.Move,
            Prompt = text,
        });
        Report(result, CadSessionActionIds.Move);
    }

    public async Task OnAlignAsync()
    {
        if (_w._doc.SelectedIds.Count >= 2)
        {
            var aligned = _w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.Align });
            Report(aligned, CadSessionActionIds.Align);
            return;
        }

        var text = await _w.AskTextAsync("Align to point (x, y, z meters)", "0, 0, 0");
        if (string.IsNullOrWhiteSpace(text))
            return;
        var result = _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.Align,
            Prompt = text,
        });
        Report(result, CadSessionActionIds.Align);
    }

    public void OnIsolateObjects()
    {
        Report(_w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.IsolateObjects }), CadSessionActionIds.IsolateObjects);
    }

    public void OnEndIsolateObjects()
    {
        Report(_w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.EndIsolateObjects }), CadSessionActionIds.EndIsolateObjects);
    }

    public void OnIsolateAsFile()
    {
        Report(_w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.IsolateAsFile }), CadSessionActionIds.IsolateAsFile);
    }

    public void OnReloadReferences()
    {
        Report(_w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.ReloadReferences }), CadSessionActionIds.ReloadReferences);
    }

    public async Task OnOpenReferenceAsync()
    {
        var result = _w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.OpenReference });
        if (!result.Ok || result.Paths is not { Length: > 0 })
        {
            _w._feedback.FlashError(result.Ok ? "Select a referenced CADJSON insert." : result.Message);
            return;
        }

        await _w.OnOpenRecentAsync(result.Paths[0]);
    }

    public void OnMeasure()
    {
        var result = _w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.Measure });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
            _w._feedback.Flash(result.Message);
    }

    private void Report(CadCommandResultDto result, string actionId)
    {
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
        {
            _w._feedback.SetStatus($"OK — {result.Message}");
            _w.InvalidateDraftViews();
        }
    }

    public void SetDisplayMode(CadDraftDisplayMode mode)
    {
        if (_w._workspace != StudioWorkspace.Draft3D)
            _w.SetStudioWorkspace(StudioWorkspace.Draft3D);
        var result = _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetDisplayMode,
            Kind = CadDraftDisplayModeParser.ToStorage(mode),
        });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
            _w._feedback.SetStatus(_w.DraftStatusLine());
        _w.InvalidateDraftViews();
    }

    public void ToggleDraft3DLayout()
    {
        if (_w._workspace != StudioWorkspace.Draft3D)
            _w.SetStudioWorkspace(StudioWorkspace.Draft3D);
        var next = _w._cadEditor.Draft3DViewport.CurrentLayout() == CadDraft3DLayout.Quad
            ? CadDraft3DLayout.Single
            : CadDraft3DLayout.Quad;
        var result = _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetDraft3DLayout,
            Kind = CadDraft3DLayoutParser.ToStorage(next),
        });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
            _w._feedback.SetStatus(_w.DraftStatusLine());
        _w.InvalidateDraftViews();
    }

    public void ExecCad(string actionId, float? height = null, float? diameter = null, float? radius = null, float? distance = null)
    {
        var props = new Dictionary<string, string>();
        if (height is { } h)
            props["height"] = h.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (diameter is { } d)
            props["diameter"] = d.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (radius is { } r)
            props["radius"] = r.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (distance is { } dist)
            props["distance"] = dist.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var result = _w._cad.Execute(new CadCommandDto { ActionId = actionId, Properties = props });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
        {
            _w._feedback.SetStatus($"OK — {actionId}");
            _w.InvalidateDraftViews();
        }
    }

    public void ExecPrompt(string prompt)
    {
        var result = _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.RunCommand,
            Prompt = prompt,
        });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
        {
            _w._feedback.SetStatus(result.Message is "OK." or ""
                ? $"OK — {prompt}"
                : $"OK — {result.Message}");
            _w.InvalidateDraftViews();
        }
    }

    public void SetElevation(float elevation)
    {
        _w._settings.Settings.DrawElevation = elevation;
        _w.SyncDraftOptionsUi();
        _w.InvalidateDraftViews();
        _w.RefreshTitle();
    }

    public void NudgeElevation(float delta) =>
        _w.SetElevation(_w._settings.Settings.DrawElevation + delta);













    public void OnUndo()
    {
        if (_w._workspace == StudioWorkspace.Ship)
            return;
        _w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.Undo });
    }

    public void OnRedo()
    {
        if (_w._workspace == StudioWorkspace.Ship)
            return;
        _w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.Redo });
    }

    public void OnDelete()
    {
        if (_w._workspace != StudioWorkspace.Draft2D && _w._workspace != StudioWorkspace.Draft3D)
            return;
        _w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.DeleteSelection });
    }

    public void FitActiveView()
    {
        if (_w._workspace == StudioWorkspace.Ship)
        {
            if (_w._shipDesign.Workspace == ShipWorkspaceKind.Model)
                _w._shipEditor.Fit();
            return;
        }

        if (_w._walkabout && _w._walkaboutWindow is { } walkabout)
        {
            walkabout.PlaceClear();
            return;
        }

        if (MainWindow.IsSceneWorkspace(_w._workspace))
            _w._scene.Execute(new AgentCommand { ActionId = SceneSessionActionIds.Fit });
        else
            _w._cadEditor.Fit();
        _w._views.CaptureLiveCamera();
    }

    public void OnOpened(object? sender, EventArgs e)
    {
        _w._cad.Editor = _w._cadEditor;
        if (!TryRestoreLastDocument())
            _w._doc.OpenEmpty();
        _w.SyncDraftOptionsUi();
        _w.SetStudioWorkspace(StudioWorkspace.Draft2D);
        if (!string.IsNullOrWhiteSpace(_w._doc.DocumentPath))
            _w._cadEditor.Fit();
        _w.RefreshTitle();
        _w._feedback.SetStatus(_w.DraftStatusLine());
        _w.SyncCommandHint();
        if (_w._migration.Failures.Count > 0)
            _w._feedback.FlashError($"Legacy data migration incomplete; originals were not changed. See {_w._migration.ManifestPath}");
        else if (_w._migration.FilesCopied > 0)
            _w._feedback.Flash(
                $"Imported {_w._migration.FilesCopied} legacy file(s) without conversion. Original formats remain under {_w._migration.ManifestPath}");
        _w._commandBar.FocusInput();
    }

    private bool TryRestoreLastDocument()
    {
        var path = _w._settings.Settings.LastDocumentPath;
        if (!CadStudioOpen.CanRestoreLastDocument(path))
            return false;

        var result = _w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.Open, Path = path });
        if (!result.Ok)
        {
            _w._feedback.FlashError(result.Message);
            return false;
        }

        _w._bridgeDirty = true;
        return true;
    }

    public void OnBridge()
    {
        if (_w._workspace == StudioWorkspace.Ship)
        {
            _w._feedback.FlashError("Use Ship mode's Export scene action for ship evaluation.");
            return;
        }

        var result = _w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.BridgeScene });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
        {
            _w._feedback.Flash(result.Message + " Open the publication in 4D Studio to dress the scene.");
            _w.SetStudioWorkspace(StudioWorkspace.Draft3D);
        }
    }

    public void OnSceneBridged(SceneDocument scene)
    {
        _w._scene.ReplaceDocument(scene);
        _w._bridgeDirty = false;
        _w._sceneBridgeStamp = CadDocumentStamp.Compute(_w._doc.Document);
        _w.RefreshTitle();
    }

    public void EnsureSceneFromCad(bool force)
    {
        if (!force && !_w._bridgeDirty)
            return;

        var scene = CadSceneBridge.ToSceneDocument(_w._doc.Document, new CadSceneBridgeOptions
        {
            EnsureStudioLights = true,
        });
        _w._scene.ReplaceDocument(scene);
        _w._bridgeDirty = false;
        _w._sceneBridgeStamp = CadDocumentStamp.Compute(_w._doc.Document);
    }

    public void RefreshTitle()
    {
        var dirty = _w._workspace == StudioWorkspace.Ship
            ? _w._shipDesign.IsDirty
            : _w._doc.IsDirty;
        var active = _w._workspace == StudioWorkspace.Ship
            ? (_w._shipDesign.Path is { } shipPath
                ? Path.GetFileName(shipPath)
                : _w._shipDesign.HasShip ? _w._shipDesign.Design.Ship.Name : "(untitled)")
            : Path.GetFileName(_w._doc.DocumentPath) ?? _w._scene.Document.Name;
        if (_w._workspace != StudioWorkspace.Ship && !MainWindow.IsSceneWorkspace(_w._workspace) && _w._doc.InWorkingSet)
        {
            var mode = CadWorkFrame.IsLocal(_w._doc.Document) ? "local" : "document";
            active = $"{Path.GetFileName(_w._doc.ParentPath ?? _w._doc.DocumentPath)} / {_w._doc.Document.Name} [{mode}]";
        }

        _w.Title = $"Novolis CAD Studio — {StudioWorkspaceIds.ToDisplay(_w._workspace)} — {active}{(dirty ? " *" : "")}";
        _w.SyncWorkingSetUi();
    }

    public void SetStandardView(CadStandardView view)
    {
        if (_w._workspace != StudioWorkspace.Draft3D)
            _w.SetStudioWorkspace(StudioWorkspace.Draft3D);
        var result = _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetStandardView,
            Kind = view.ToString(),
        });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
            _w._feedback.SetStatus(_w.DraftStatusLine());
        _w.InvalidateDraftViews();
    }

    public static string PortStatusLine()
    {
        var cad = Program.CadSurface?.HttpBaseUrl is { } c
            ? $"Cad HTTP {c} TCP :{Program.CadSurface.TcpPort}"
            : "Cad session off";
        var scene = Program.SceneSurface?.HttpBaseUrl is { } s
            ? $"Scene HTTP {s} TCP :{Program.SceneSurface.TcpPort}"
            : "Scene session off";
        return $"{cad}  ·  {scene}";
    }

    public void FrameSelection()
    {
        var result = _w._cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.FrameSelection });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
    }

    public void OnHide() => ExecCad(CadSessionActionIds.Hide);

    public void OnShow() => ExecCad(CadSessionActionIds.Show);

    public void OnRename() => _w._cadEditor.PropertyPanel.FocusName();

    public void ToggleObjects()
    {
        _w._objectsVisible = !_w._objectsVisible;
        _w._objectsHost.IsVisible = _w._objectsVisible;
        _w.SyncManagerColumn();
    }

    public void ToggleFeatures()
    {
        _w._featuresVisible = !_w._featuresVisible;
        _w._cadEditor.FeatureTimeline.IsVisible = _w._featuresVisible;
    }

    public void ToggleAttributes()
    {
        _w._attributesVisible = !_w._attributesVisible;
        _w._attributesHost.IsVisible = _w._attributesVisible;
        _w.SyncManagerColumn();
    }

    public void SyncManagerColumn()
    {
        var open = _w._objectsVisible || _w._attributesVisible;
        _w._managersHost.IsVisible = open;
        _w._cadLayout.ColumnDefinitions[4].Width = new GridLength(open ? _w._managersWidth : 0);
        _w._cadLayout.ColumnDefinitions[3].Width = new GridLength(open ? 6 : 0);
        if (_w._objectsVisible && _w._attributesVisible)
            _w._managersHost.RowDefinitions = new RowDefinitions("2*,*");
        else if (_w._objectsVisible)
            _w._managersHost.RowDefinitions = new RowDefinitions("*,0");
        else
            _w._managersHost.RowDefinitions = new RowDefinitions("0,*");
    }

    public void SetSelectionMode(CadSelectionMode mode)
    {
        var result = _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetSelectionMode,
            SelectionMode = mode.ToString().ToLowerInvariant(),
        });
        if (!result.Ok)
            _w._feedback.FlashError(result.Message);
        else
            _w._feedback.SetStatus(_w.DraftStatusLine());
        _w.RefreshModeChrome();
        _w.InvalidateDraftViews();
    }

    public string DraftStatusLine()
    {
        var selection = MainWindow.IsSceneWorkspace(_w._workspace)
            ? _w.SceneSelectionLabel()
            : SelectionLabel();
        var snap = _w._settings.Settings.SnapToGrid ? "snap on" : "snap off";
        var pick = _w._isolatePick == "space"
            ? "Pick a space to isolate"
            : _w._isolatePick == "subgraph" ? "Pick an object to isolate" : selection;
        var level = _w._workspace == StudioWorkspace.Draft2D
            ? $"  ·  level {_w._settings.Settings.DrawElevation:0.##}"
            : "";
        return $"{StudioWorkspaceIds.ToDisplay(_w._workspace)}  ·  {pick}  ·  {_w._settings.Settings.DisplayUnit}{level}  ·  {snap}";
    }

    private string SelectionLabel()
    {
        var mode = _w._doc.SelectionMode switch
        {
            CadSelectionMode.Vertex => "Point",
            CadSelectionMode.Edge => "Edge",
            CadSelectionMode.Face => "Face",
            _ => "Object",
        };
        if (_w._doc.SelectedComponent is { } component)
            return $"{mode}  ·  {component.Label}";
        if (_w._doc.SelectedIds.Count > 1)
            return $"{mode}  ·  {_w._doc.SelectedIds.Count} selected";
        var name = _w._doc.SelectedEntity?.Name ?? (_w._doc.SelectedId is null ? "no selection" : "1 selected");
        return $"{mode}  ·  {name}";
    }

    public string SceneSelectionLabel()
    {
        if (_w._scene.Document.SelectionId is not { } id)
            return "no selection";
        return _w._scene.Document.Find(id)?.Name ?? "1 selected";
    }

}
