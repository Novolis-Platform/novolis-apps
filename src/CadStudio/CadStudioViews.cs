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
        var index = _w._host.Children.IndexOf(_w._sceneHost);
        _w._host.Children.Remove(_w._sceneHost);
        _w._sceneHost = next;
        _w._sceneHost.IsVisible = MainWindow.IsSceneWorkspace(_w._workspace);
        _w._host.Children.Insert(index < 0 ? 1 : index, _w._sceneHost);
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
        _w.FinishWorkspaceSwitch(sceneMode);
        if (workspace == StudioWorkspace.Simulation)
            _w.RefreshSimulation();
    }

    public void EnterShipWorkspace()
    {
        _w.StopScenePresenting();
        _w._cadHost.IsVisible = false;
        _w._sceneHost.IsVisible = false;
        _w._shipHost.IsVisible = true;
        _w.ShowSimulationManagers(false);
        _w._commandBar.IsVisible = false;
        _w._shipAttachment ??= ShipDesignChrome.Attach(_w._shipCad, _w._shipDesign);
        _w._modeBanner.Text = "Ship — PLAN / MODEL / ANALYZE · .shipjson is authoritative";
        _w.RefreshModeChrome();
        _w.RefreshTitle();
        _w._feedback.SetStatus(
            $"Ship · active={(_w._shipDesign.Path is null ? "new .shipjson" : Path.GetFileName(_w._shipDesign.Path))}");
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
        _w._cadHost.IsVisible = !sceneMode;
        if (sceneMode && !_w.SceneHostMatches(workspace))
            _w.ReplaceSceneHost();
        _w._sceneHost.IsVisible = sceneMode;
        _w._shipHost.IsVisible = false;
        _w.ShowSimulationManagers(workspace == StudioWorkspace.Simulation);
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
        _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetWorkspace,
            Workspace = CadWorkspaceMapping.ToStorage(cadWs),
        });
        if (workspace is not (StudioWorkspace.Draft3D or StudioWorkspace.Simulation))
            return;
        _w._cadEditor.Draft3DViewport.Fit();
        Dispatcher.UIThread.Post(() => _w._cadEditor.Draft3DViewport.Fit(), DispatcherPriority.Loaded);
        Dispatcher.UIThread.Post(() => _w._cadEditor.Draft3DViewport.Fit(), DispatcherPriority.Render);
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

    public void BeginSceneBridge(StudioWorkspace workspace)
    {
        var generation = ++_w._bridgeGeneration;
        var snapshot = CadDocumentFile.Clone(_w._doc.Document);
        _w._bridgePending = true;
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
        if (workspace is StudioWorkspace.Stage or StudioWorkspace.Rendering)
            _w._scene.Execute(new AgentCommand { ActionId = SceneSessionActionIds.EnsureStudioLights });
        _w.ApplyCadSelectionToScene();
        _w._sceneFitRetries = 0;
        Dispatcher.UIThread.Post(FitSceneViewport, DispatcherPriority.Loaded);
        Dispatcher.UIThread.Post(FitSceneViewport, DispatcherPriority.Render);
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
        _w._sceneEditor.Viewport.Fit();
        _w._sceneEditor.Viewport.RequestPresent();
        if (_w._workspace == StudioWorkspace.Stage)
            _w._stagePage?.EnsureDefaultCameras();
        if (_w._workspace == StudioWorkspace.Rendering)
            _w._renderingPage?.EnsureDefaultCameras();
    }

    public void ApplyCadSelectionToScene()
    {
        var name = _w._doc.SelectedEntity?.Name;
        if (string.IsNullOrWhiteSpace(name))
            return;
        var node = _w._scene.Document.Nodes.FirstOrDefault(candidate =>
            string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));
        if (node is null)
            return;
        _w._scene.Execute(new AgentCommand
        {
            ActionId = SceneSessionActionIds.Select,
            NodeId = node.Id.ToString(),
        });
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
        else
            _w._feedback.SetStatus(_w.DraftStatusLine());
        _w._commandBar.PromptLabel = _w._tools.PromptHint;
        _w._commandBar.Placeholder = _w._tools.PromptHint;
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
        foreach (var tool in _w._planTools)
            tool.IsVisible = _w._workspace == StudioWorkspace.Draft2D;
        foreach (var option in _w._planOptions)
            option.IsVisible = _w._workspace == StudioWorkspace.Draft2D;
        foreach (var tool in _w._draft3dTools)
            tool.IsVisible = _w._workspace == StudioWorkspace.Draft3D;
        MainWindow.StyleMode(_w._modePlan, _w._workspace == StudioWorkspace.Draft2D);
        MainWindow.StyleMode(_w._modeDraft3D, _w._workspace == StudioWorkspace.Draft3D);
        MainWindow.StyleMode(_w._modeModel, _w._workspace == StudioWorkspace.Model);
        MainWindow.StyleMode(_w._modeStage, _w._workspace == StudioWorkspace.Stage);
        MainWindow.StyleMode(_w._modeRendering, _w._workspace == StudioWorkspace.Rendering);
        MainWindow.StyleMode(_w._modeSimulation, _w._workspace == StudioWorkspace.Simulation);
        _w.StyleActiveTool();
        _w.SyncWorkingSetUi();
    }

    public Control BuildSceneHost(SceneEditorSurface surface)
    {
        MainWindow.Detach(surface.Viewport);
        MainWindow.Detach(surface.ObjectManager);
        MainWindow.Detach(surface.Properties);
        MainWindow.Detach(surface.MeshAttributes);
        MainWindow.Detach(surface.ModifierStack);
        if (_w._workspace == StudioWorkspace.Stage)
        {
            _w._stagePage = new StagePage(_w._scene, surface);
            _w._stagePage.SetStatus(text => _w._feedback.SetStatus(text));
            _w._stagePage.SetPreview(path =>
            {
                _w.ShowRenderPreview(path);
                return Task.CompletedTask;
            });
            _w._stagePage.SetMovie(move => _w.OnRenderMovieAsync(move));
            return _w._stagePage;
        }

        if (_w._workspace == StudioWorkspace.Rendering)
        {
            _w._renderingPage = new RenderingPage(_w._scene, surface);
            _w._renderingPage.SetStatus(text => _w._feedback.SetStatus(text));
            _w._renderingPage.SetPreview(path =>
            {
                _w.ShowRenderPreview(path);
                return Task.CompletedTask;
            });
            _w._renderingPage.SetSaveAs(() => _w.OnSaveCurrentViewAsync());
            _w._renderingPage.SetCycles(() => _w.OnExportCyclesAsync());
            _w._renderingPage.SetStill(engine => _w.OnRenderStillAsync(engine, "document"));
            _w._renderingPage.SetMovie(move => _w.OnRenderMovieAsync(move));
            return _w._renderingPage;
        }

        var rightRail = new ScrollViewer
        {
            Width = 300,
            Content = new StackPanel
            {
                Children =
                {
                    surface.MeshAttributes,
                    surface.ModifierStack,
                    surface.Properties,
                },
            },
        };

        var center = new Grid { ColumnDefinitions = new ColumnDefinitions("260,*,300") };
        Grid.SetColumn(surface.ObjectManager, 0);
        Grid.SetColumn(surface.Viewport, 1);
        Grid.SetColumn(rightRail, 2);
        center.Children.Add(surface.ObjectManager);
        center.Children.Add(surface.Viewport);
        center.Children.Add(rightRail);

        return new DockPanel
        {
            Background = GraphicalProfile.BackgroundBrush,
            Children = { center },
        };
    }

    public bool SceneHostMatches(StudioWorkspace workspace) =>
        workspace switch
        {
            StudioWorkspace.Stage => _w._sceneHost is StagePage,
            StudioWorkspace.Rendering => _w._sceneHost is RenderingPage,
            _ => _w._sceneHost is not StagePage and not RenderingPage,
        };

    public void ShowSimulationManagers(bool simulation)
    {
        if (_w._simulationPage is null || _w._simulationHost is null)
            return;
        _w._simulationPage.IsVisible = simulation;
        _w._simulationHost.IsVisible = simulation;
        _w._attributesHost.IsVisible = !simulation && _w._attributesVisible;
        _w._cadEditor.FeatureTimeline.IsVisible = !simulation;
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
        _w._cadEditor.Draft3DViewport.InvalidateVisual();
    }

}
