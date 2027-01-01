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
using Novolis.Simulation.View;

namespace CadStudio;

internal sealed class CadStudioViews
{
    private readonly MainWindow _w;
    public CadStudioViews(MainWindow window) => _w = window;

    public void SetSceneBackend(SceneViewportBackendKind backend)
    {
        if (_w._sceneBackend == backend)
            return;
        if (_w._scenePresenting)
        {
            _w._sceneEditor.StopPresenting();
            _w._scenePresenting = false;
        }

        _w._sceneBackend = backend;
        _w._sceneEditor = new SceneEditorSurface(_w._scene, composeDefaultLayout: false, _w._sceneBackend);
        var next = _w.BuildSceneHost(_w._sceneEditor);
        _w._viewportHost.Children.Remove(_w._sceneHost);
        _w._sceneHost = next;
        _w._sceneHost.IsVisible = MainWindow.IsSceneWorkspace(_w._workspace);
        _w._viewportHost.Children.Add(_w._sceneHost);
        _w._chrome.RebuildSceneManagers();
        if (MainWindow.IsSceneWorkspace(_w._workspace))
        {
            _w._sceneEditor.StartPresenting();
            _w._scenePresenting = true;
            _w._sceneEditor.SetShadedPreview(true);
        }

        _w._feedback.SetStatus($"Stage presenter {backend}.");
    }

    public void SetStudioWorkspace(StudioWorkspace workspace)
    {
        CaptureLiveCamera();
        _w._workspace = workspace;
        if (workspace == StudioWorkspace.Ship)
        {
            _w.EnterShipWorkspace();
            return;
        }

        _w.LeaveShipWorkspace();
        var sceneMode = MainWindow.IsSceneWorkspace(workspace);
        _w.ShowGenericHosts(workspace, sceneMode);
        if (sceneMode)
            _w.EnterSceneWorkspace(workspace);
        else
            _w.EnterDraftWorkspace(workspace);
        RestoreLiveCamera(workspace);
        _w.FinishWorkspaceSwitch(sceneMode);
        if (workspace == StudioWorkspace.Simulation)
            _w.RefreshSimulation();
    }

    public void EnterShipWorkspace()
    {
        _w.StopScenePresenting();
        _w._cadHost.IsVisible = false;
        _w._sceneHost.IsVisible = false;
        _w._cadEditor.IsVisible = false;
        _w._shipHost.IsVisible = true;
        _w.ShowSimulationManagers(false);
        _w._commandBar.IsVisible = false;
        _w._shipAttachment ??= ShipDesignChrome.Attach(_w._shipCad, _w._shipDesign);
        _w._ship.SeedCreateFromCad();
        Dispatcher.UIThread.Post(_w._ship.SeedCreateFromCad, DispatcherPriority.Loaded);
        var cadName = string.IsNullOrWhiteSpace(_w._doc.DocumentPath)
            ? _w._doc.Document.Name
            : Path.GetFileName(_w._doc.DocumentPath);
        _w._modeBanner.Text = string.IsNullOrWhiteSpace(cadName)
            ? "Ship — PLAN / MODEL / ANALYZE · .shipjson is authoritative"
            : $"Ship — PLAN / MODEL / ANALYZE · .shipjson is authoritative · CAD {cadName} stays in Plan and Draft 3D";
        _w.RefreshModeChrome();
        _w.RefreshTitle();
        var shipStatus = $"Ship · active={(_w._shipDesign.Path is null ? "new .shipjson" : Path.GetFileName(_w._shipDesign.Path))}";
        if (!_w._shipDesign.HasShip && CadStudioShipSeed.TryFromDocument(_w._doc.Document, out var seed))
            shipStatus += $" · envelope {seed.LengthM:0.##} × {seed.BeamM:0.##} × {seed.HeightM:0.##} m";
        _w._feedback.SetStatus(shipStatus);
        CadStudioRaylibHosts.ReleaseHidden(_w._cadEditor, _w._shipEditor, cadVisible: false, shipVisible: true);
    }

    public void LeaveShipWorkspace()
    {
        if (_w._shipAttachment is null)
            return;
        _w._shipAttachment.Dispose();
        _w._shipAttachment = null;
    }

    public void ShowGenericHosts(StudioWorkspace workspace, bool sceneMode)
    {
        _w._cad.Editor = _w._cadEditor;
        _w._commandBar.IsVisible = true;
        _w._cadHost.IsVisible = true;
        _w._cadEditor.IsVisible = !sceneMode;
        _w._sceneHost.IsVisible = sceneMode;
        _w._shipHost.IsVisible = false;
        _w.ShowSimulationManagers(workspace == StudioWorkspace.Simulation);
        ShowSceneManagers(workspace);
        _w._modeBanner.Text = MainWindow.WorkspaceBanner(workspace);
    }

    public static string WorkspaceBanner(StudioWorkspace workspace) =>
        workspace switch
        {
            StudioWorkspace.Draft2D => "Plan",
            StudioWorkspace.Draft3D => "Draft 3D",
            StudioWorkspace.Model => "Model",
            StudioWorkspace.Stage => "Stage",
            StudioWorkspace.Rendering => "Rendering",
            StudioWorkspace.Simulation => "Simulation",
            _ => StudioWorkspaceIds.ToDisplay(workspace),
        };

    public void EnterDraftWorkspace(StudioWorkspace workspace)
    {
        _w.StopScenePresenting();
        var cadWs = workspace is StudioWorkspace.Draft3D or StudioWorkspace.Simulation
            ? CadWorkspace.Modeling
            : CadWorkspace.Cad;
        _w._cadEditor.ModelRenderer.Walkabout = false;
        _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetWorkspace,
            Workspace = CadWorkspaceMapping.ToStorage(cadWs),
        });

        if (workspace is not (StudioWorkspace.Draft3D or StudioWorkspace.Simulation))
            return;
        if (!_w._viewReady)
        {
            _w._cadEditor.Draft3DViewport.Fit();
            Dispatcher.UIThread.Post(() => _w._cadEditor.Draft3DViewport.Fit(), DispatcherPriority.Loaded);
        }

        _w.SyncDraftOptionsUi();
    }

    public void EnterSceneWorkspace(StudioWorkspace workspace)
    {
        if (_w._bridgeDirty || _w._scene.Document.Nodes.Count == 0)
        {
            BeginSceneBridge(workspace);
            return;
        }

        CompleteSceneWorkspace(workspace);
    }

    public void RefreshLiveSceneFromCad()
    {
        var stamp = CadDocumentStamp.Compute(_w._doc.Document);
        if (!CadStudioSceneRefresh.NeedsRebuild(stamp, _w._sceneBridgeStamp, _w._scene.Document.Nodes.Count == 0))
        {
            _w._bridgeDirty = false;
            return;
        }

        BeginSceneBridge(_w._workspace);
    }

    public void BeginSceneBridge(StudioWorkspace workspace)
    {
        var generation = ++_w._bridgeGeneration;
        var snapshot = CadDocumentFile.Clone(_w._doc.Document);
        var stamp = CadDocumentStamp.Compute(snapshot);
        _w._bridgePending = true;
        if (!_w._scenePresenting)
            _w._feedback.SetStatus("Bridging scene…");
        _ = Task.Run(() => CadSceneBridge.ToSceneDocument(snapshot, new CadSceneBridgeOptions
        {
            EnsureStudioLights = true,
        })).ContinueWith(task =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (generation != _w._bridgeGeneration)
                    return;
                _w._bridgePending = false;
                if (!task.IsCompletedSuccessfully)
                {
                    _w._feedback.FlashError("Scene bridge failed.");
                    return;
                }

                _w._scene.ReplaceDocument(task.Result);
                _w._bridgeDirty = false;
                _w._sceneBridgeStamp = stamp;
                if (MainWindow.IsSceneWorkspace(_w._workspace))
                    CompleteSceneWorkspace(_w._workspace);
                _w.RefreshTitle();
            });
        });
        _ = workspace;
    }

    public void CompleteSceneWorkspace(StudioWorkspace workspace)
    {
        if (!_w._scenePresenting)
        {
            _w._sceneEditor.StartPresenting();
            _w._scenePresenting = true;
        }

        _w._sceneEditor.SetShadedPreview(true);
        if (MainWindow.IsSceneWorkspace(workspace))
            _w._scene.Execute(new AgentCommand { ActionId = SceneSessionActionIds.EnsureStudioLights });
        _w.ApplyCadSelectionToScene();
        _w._sceneFitRetries = 0;
        Dispatcher.UIThread.Post(FitSceneViewport, DispatcherPriority.Loaded);
        _w._feedback.SetStatus(_w.DraftStatusLine());
    }

    public void FitSceneViewport()
    {
        if (_w._sceneEditor.Viewport.Bounds.Width < 8 || _w._sceneEditor.Viewport.Bounds.Height < 8)
        {
            if (_w._sceneFitRetries++ < 12)
                Dispatcher.UIThread.Post(FitSceneViewport, DispatcherPriority.Background);
            return;
        }

        _w._sceneFitRetries = 0;
        if (!_w._viewReady)
            _w._sceneEditor.Viewport.Fit();
        _w._sceneEditor.Viewport.RequestPresent();
        if (_w._workspace == StudioWorkspace.Stage)
            _w._stagePage?.EnsureDefaultCameras();
        if (_w._workspace == StudioWorkspace.Rendering)
            _w._renderingPage?.EnsureDefaultCameras();
        CaptureLiveCamera();
    }

    public void ApplyCadSelectionToScene()
    {
        var selected = _w._doc.SelectedEntity;
        if (selected is null)
            return;
        var node = _w._scene.Document.Find(selected.Id)
            ?? _w._scene.Document.Nodes.FirstOrDefault(candidate =>
                string.Equals(candidate.Name, selected.Name, StringComparison.OrdinalIgnoreCase));
        if (node is null)
            return;
        if (_w._scene.Document.SelectionId == node.Id)
            return;
        _w._scene.Execute(new AgentCommand
        {
            ActionId = SceneSessionActionIds.Select,
            NodeId = node.Id.ToString(),
        });
    }

    public void ApplySceneSelectionToCad()
    {
        if (_w._scene.Document.SelectionId is not { } sceneId)
            return;
        var entity = _w._doc.Document.Entities.FirstOrDefault(candidate => candidate.Id == sceneId);
        if (entity is null)
        {
            var node = _w._scene.Document.Find(sceneId);
            if (node is null || string.IsNullOrWhiteSpace(node.Name))
                return;
            entity = _w._doc.Document.Entities.FirstOrDefault(candidate =>
                string.Equals(candidate.Name, node.Name, StringComparison.OrdinalIgnoreCase));
        }

        if (entity is null)
            return;
        if (_w._doc.SelectedIds.Count == 1 && _w._doc.IsSelected(entity.Id))
            return;
        _w._doc.SetSelection(entity.Id);
    }

    public void StopScenePresenting()
    {
        if (!_w._scenePresenting)
            return;
        _w._sceneEditor.StopPresenting();
        _w._scenePresenting = false;
    }

    public void FinishWorkspaceSwitch(bool sceneMode)
    {
        _w.RefreshModeChrome();
        _w.RefreshTitle();
        if (_w._workspace == StudioWorkspace.Simulation && _w._simulationRefreshing)
            _w._feedback.SetStatus("Simulation · checking geometry…");
        else if (_w._bridgePending)
            _w._feedback.SetStatus("Bridging scene…");
        else if (_w._walkabout)
            _w._feedback.SetStatus("Walkabout · WASD move · mouse look · Space/C up/down");
        else
            _w._feedback.SetStatus(_w.DraftStatusLine());
        _w.SyncCommandHint();
        CadStudioRaylibHosts.ReleaseHidden(_w._cadEditor, _w._shipEditor, cadVisible: !sceneMode, shipVisible: false);
    }

    public void RefreshModeChrome()
    {
        var ship = _w._workspace == StudioWorkspace.Ship;
        var scene = MainWindow.IsSceneWorkspace(_w._workspace);
        var draft = !ship && !scene;
        _w._exportPhysBtn.IsVisible = draft;
        _w._dumpBtn.IsVisible = draft;
        _w._undoBtn.IsVisible = draft;
        _w._redoBtn.IsVisible = draft;
        _w._deleteBtn.IsVisible = draft;
        _w._isolateSubgraphBtn.IsVisible = draft;
        _w._isolateSpaceBtn.IsVisible = draft;
        _w._toolbarIsolateSubgraphBtn.IsVisible = draft;
        _w._toolbarIsolateSpaceBtn.IsVisible = draft && !_w._doc.InWorkingSet;
        _w._commitWorkingSetBtn.IsVisible = draft;
        _w._bridgeBtn.IsVisible = !ship;
        _w._draftBarHost.IsVisible = draft;
        _w._commandBar.IsVisible = !ship;
        _w._portsLine.IsVisible = false;
        ShowTools(_w._planTools, _w._workspace == StudioWorkspace.Draft2D);
        ShowTools(_w._planOptions, _w._workspace == StudioWorkspace.Draft2D);
        ShowTools(_w._draft3dTools, _w._workspace is StudioWorkspace.Draft3D or StudioWorkspace.Simulation);
        var components = _w._workspace is StudioWorkspace.Draft3D or StudioWorkspace.Simulation;
        _w._selectModeSep.IsVisible = components;
        _w._selectObject.IsVisible = components;
        _w._selectPoint.IsVisible = components;
        _w._selectEdge.IsVisible = components;
        _w._selectFace.IsVisible = components;
        MainWindow.StyleMode(_w._selectObject, _w._doc.SelectionMode == CadSelectionMode.Object);
        MainWindow.StyleMode(_w._selectPoint, _w._doc.SelectionMode == CadSelectionMode.Vertex);
        MainWindow.StyleMode(_w._selectEdge, _w._doc.SelectionMode == CadSelectionMode.Edge);
        MainWindow.StyleMode(_w._selectFace, _w._doc.SelectionMode == CadSelectionMode.Face);
        MainWindow.StyleMode(_w._modePlan, _w._workspace == StudioWorkspace.Draft2D);
        MainWindow.StyleMode(_w._modeDraft3D, _w._workspace == StudioWorkspace.Draft3D);
        MainWindow.StyleMode(_w._modeWalkabout, _w._walkabout);
        MainWindow.StyleMode(_w._modeSimulation, _w._workspace == StudioWorkspace.Simulation);
        _w.StyleActiveTool();
        _w.SyncWorkingSetUi();
    }

    public Control BuildSceneHost(SceneEditorSurface surface)
    {
        MainWindow.Detach(surface.Viewport);
        MainWindow.Detach(surface.ObjectManager);
        AgentProperties.SetId(surface.Viewport, "cad.studio.viewport.scene");
        return surface.Viewport;
    }

    public bool SceneHostMatches(StudioWorkspace workspace) =>
        MainWindow.IsSceneWorkspace(workspace) || _w._sceneHost is SceneViewportControl;

    private static void ShowTools(List<Control> tools, bool visible)
    {
        foreach (var tool in tools)
            tool.IsVisible = visible;
    }

    public void ShowSceneManagers(StudioWorkspace workspace)
    {
        var stage = workspace == StudioWorkspace.Stage;
        var rendering = workspace == StudioWorkspace.Rendering;
        var model = workspace == StudioWorkspace.Model;
        var takeover = stage || rendering;
        if (_w._stagePage is not null)
        {
            _w._stagePage.IsVisible = stage;
            Grid.SetRow(_w._stagePage, stage ? 0 : 1);
            Grid.SetRowSpan(_w._stagePage, stage ? 2 : 1);
        }

        if (_w._renderingPage is not null)
        {
            _w._renderingPage.IsVisible = rendering;
            Grid.SetRow(_w._renderingPage, rendering ? 0 : 1);
            Grid.SetRowSpan(_w._renderingPage, rendering ? 2 : 1);
        }

        if (_w._objectsHost is not null)
            _w._objectsHost.IsVisible = _w._objectsVisible && !takeover;
        if (_w._modelManagers is not null)
            _w._modelManagers.IsVisible = model;
        _w._cadEditor.PropertyPanel.IsVisible = !model;
        if (_w._attributesHost is not null)
            _w._attributesHost.IsVisible = !takeover && workspace != StudioWorkspace.Simulation && _w._attributesVisible;
        if (stage)
            _w._stagePage?.RefreshLists();
        if (rendering)
            _w._renderingPage?.RefreshLists();
    }

    public void ResetViewMemory()
    {
        _w._viewReady = false;
    }

    public void CaptureLiveCamera()
    {
        if (_w._workspace is StudioWorkspace.Draft3D or StudioWorkspace.Simulation)
            Remember(_w._cadEditor.Draft3DViewport.Orbit);
        else if (MainWindow.IsSceneWorkspace(_w._workspace))
            Remember(_w._sceneEditor.Viewport.Camera.Orbit);
    }

    public void RestoreLiveCamera(StudioWorkspace workspace)
    {
        if (!_w._viewReady)
            return;
        if (workspace is StudioWorkspace.Draft3D or StudioWorkspace.Simulation)
            Apply(_w._cadEditor.Draft3DViewport.Orbit);
        else if (MainWindow.IsSceneWorkspace(workspace))
        {
            Apply(_w._sceneEditor.Viewport.Camera.Orbit);
            _w._sceneEditor.Viewport.RequestPresent();
        }
    }

    private void Remember(OrbitCameraRig orbit)
    {
        _w._viewYaw = orbit.Yaw;
        _w._viewPitch = orbit.Pitch;
        _w._viewDistance = orbit.Distance;
        _w._viewTarget = orbit.Target;
        _w._viewReady = true;
    }

    private void Apply(OrbitCameraRig orbit)
    {
        orbit.Yaw = _w._viewYaw;
        orbit.Pitch = _w._viewPitch;
        orbit.Distance = _w._viewDistance;
        orbit.Target = _w._viewTarget;
    }

    public void ShowSimulationManagers(bool simulation)
    {
        if (_w._simulationPage is null || _w._simulationHost is null)
            return;
        _w._simulationPage.IsVisible = simulation;
        _w._simulationHost.IsVisible = simulation;
        _w._attributesHost.IsVisible = !simulation && _w._attributesVisible;
        _w._cadEditor.FeatureTimeline.IsVisible = !simulation && _w._featuresVisible;
        if (simulation)
            _w._managersHost.RowDefinitions = new RowDefinitions("*,2*");
        else
            _w.SyncManagerColumn();
        if (!simulation)
        {
            _w._simulationPage.ClearMarks();
            _w._cadEditor.Draft3DViewport.SetFindingMarks(null);
        }
    }

    public void RefreshSimulation()
    {
        if (_w._simulationPage is null)
            return;

        var stamp = CadDocumentStamp.Compute(_w._doc.Document);
        var path = _w._doc.DocumentPath;
        if (_w._simulationPage.HasResults
            && stamp == _w._simulationStamp
            && string.Equals(path, _w._simulationPath, StringComparison.OrdinalIgnoreCase)
            && !_w._simulationRefreshing)
            return;

        var generation = ++_w._simulationGeneration;
        var snapshot = CadDocumentFile.Clone(_w._doc.Document);
        _w._simulationRefreshing = true;
        _w._simulationStamp = stamp;
        _w._simulationPath = path;
        _w._simulationPage.ShowPending();
        _w._feedback.SetStatus("Simulation · checking geometry…");
        _ = Task.Run(() => CadStudioSimulation.Check(snapshot, path)).ContinueWith(task =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (generation != _w._simulationGeneration || _w._simulationPage is null)
                    return;
                _w._simulationRefreshing = false;
                if (task.IsCompletedSuccessfully)
                    _w._simulationPage.Show(task.Result);
                else
                    _w._simulationPage.Show([new CadStudioFinding("error", "Simulation check failed.", null)]);
                if (_w._workspace == StudioWorkspace.Simulation)
                    _w._feedback.SetStatus(_w.DraftStatusLine());
            });
        });
    }

    public void ApplyFindingMarks(IReadOnlyList<string> names)
    {
        var ids = _w._doc.Document.Entities
            .Where(entity => entity.Name is not null
                && names.Contains(entity.Name, StringComparer.OrdinalIgnoreCase))
            .Select(entity => entity.Id)
            .ToList();
        _w._cadEditor.Draft3DViewport.SetFindingMarks(ids);
        _w._cadEditor.Draft3DViewport.Refresh();
    }

    public void ActivateFinding(string? entityName)
    {
        if (string.IsNullOrWhiteSpace(entityName))
            return;
        var entity = _w._doc.Document.Entities.FirstOrDefault(candidate =>
            string.Equals(candidate.Name, entityName, StringComparison.OrdinalIgnoreCase));
        if (entity is null)
            return;
        _w._doc.SetSelection(entity.Id);
        _w._cadEditor.FrameSelection();
    }

}
