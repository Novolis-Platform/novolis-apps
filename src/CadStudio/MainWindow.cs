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

internal sealed class MainWindow : Window
{
    internal readonly CadSessionService _cad;
    internal readonly CadSessionService _shipCad;
    internal readonly SceneSessionService _scene;
    internal readonly CadDocumentSession _doc;
    internal readonly CadEditorSettings _settings;
    internal readonly CadCommandBus _bus;
    internal readonly CadCommandDispatcher _dispatcher;
    internal readonly CadToolController _tools;
    internal readonly CadToolController _shipTools;
    internal readonly CadModelRenderer _modelRenderer;
    internal readonly CadArtifactDumper _artifacts;
    internal readonly ShipDesignSession _shipDesign;
    internal readonly CadStudioDataMigration.Report _migration;

    internal CadEditorSurface _cadEditor = null!;
    internal CadEditorSurface _shipEditor = null!;
    internal SceneEditorSurface _sceneEditor = null!;
    internal Panel _host = null!;
    internal Control _cadHost = null!;
    internal Control _sceneHost = null!;
    internal Control _shipHost = null!;
    internal StagePage? _stagePage;
    internal RenderingPage? _renderingPage;
    internal SimulationPage? _simulationPage;
    internal CadStudioMenus _menus = null!;
    internal CadStudioRender _render = null!;
    internal CadStudioFiles _files = null!;
    internal CadStudioViews _views = null!;
    internal CadStudioKeys _keys = null!;
    internal CadStudioChrome _chrome = null!;
    internal CadStudioIsolate _isolate = null!;
    internal CadStudioDialogs _dialogs = null!;
    internal CadStudioShip _ship = null!;
    internal CadStudioCommands _commands = null!;

    internal CadDocumentSession Document => _doc;
    internal StudioFeedback Feedback => _feedback;
    internal Control _draftBarHost = null!;
    internal Control _toolPalette = null!;
    internal StudioFeedback _feedback = null!;
    internal StudioCommandBar _commandBar = null!;
    internal CheckBox _snapCheck = null!;
    internal ComboBox _gridCombo = null!;
    internal Button _lockNone = null!;
    internal Button _lockX = null!;
    internal Button _lockY = null!;
    internal Button _lockZ = null!;
    internal ComboBox _unitCombo = null!;
    internal CheckBox _continuousCheck = null!;
    internal CheckBox _isolateCheck = null!;
    internal NumericUpDown _elevationBox = null!;
    internal TextBlock _modeBanner = null!;
    internal TextBlock _portsLine = null!;
    internal Control _exportPhysBtn = null!;
    internal Control _dumpBtn = null!;
    internal Control _undoBtn = null!;
    internal Control _redoBtn = null!;
    internal Control _deleteBtn = null!;
    internal Control _isolateSubgraphBtn = null!;
    internal Control _isolateSpaceBtn = null!;
    internal Control _toolbarIsolateSubgraphBtn = null!;
    internal Control _toolbarIsolateSpaceBtn = null!;
    internal Control _commitWorkingSetBtn = null!;
    internal CheckBox _localSpaceCheck = null!;
    internal Control _bridgeBtn = null!;
    internal Button _modePlan = null!;
    internal Button _modeDraft3D = null!;
    internal Button _selectObject = null!;
    internal Button _selectPoint = null!;
    internal Button _selectEdge = null!;
    internal Button _selectFace = null!;
    internal Control _selectModeSep = null!;
    internal Button _modeWalkabout = null!;
    internal Button _modeModel = null!;
    internal Button _modeStage = null!;
    internal Button _modeRendering = null!;
    internal Button _modeSimulation = null!;
    internal Border _workingSetBanner = null!;
    internal TextBlock _workingSetLabel = null!;
    internal readonly List<Control> _planTools = [];
    internal readonly List<Control> _draft3dTools = [];
    internal readonly List<Control> _modelTools = [];
    internal readonly List<Control> _stageTools = [];
    internal readonly List<Control> _renderingTools = [];
    internal readonly List<Control> _planOptions = [];
    internal string? _isolatePick;
    internal readonly Dictionary<string, Button> _toolButtons = new(StringComparer.OrdinalIgnoreCase);
    internal Control _toolPaletteHost = null!;
    internal Control _objectsHost = null!;
    internal Control _attributesHost = null!;
    internal Grid _attributesBody = null!;
    internal Control _simulationHost = null!;
    internal Grid _managersHost = null!;
    internal Grid _cadLayout = null!;
    internal double _toolsWidth = 68;
    internal double _managersWidth = 340;
    internal CadStudioDocumentWatch? _documentWatch;
    internal Panel _viewportHost = null!;
    internal Control _modelManagers = null!;
    internal bool _viewReady;
    internal float _viewYaw;
    internal float _viewPitch;
    internal float _viewDistance;
    internal System.Numerics.Vector3 _viewTarget;
    internal bool _objectsVisible = true;
    internal bool _attributesVisible = true;
    internal bool _featuresVisible;
    internal bool _forceClose;
    internal StudioWorkspace _workspace = StudioWorkspace.Draft2D;
    internal bool _walkabout;
    internal CadStudioWalkaboutWindow? _walkaboutWindow;
    internal bool _scenePresenting;
    internal SceneViewportBackendKind _sceneBackend = SceneViewportBackendKind.OpenGl;
    internal IDisposable? _shipAttachment;
    internal bool _bridgeDirty = true;
    internal bool _bridgePending;
    internal bool _syncingDraftUi;
    internal bool _dumpBusy;
    internal int _sceneFitRetries;
    internal bool _simulationRefreshing;
    internal int _simulationGeneration;
    internal int _simulationStamp = int.MinValue;
    internal string? _simulationPath;
    internal int _bridgeGeneration;
    internal int _sceneBridgeStamp = int.MinValue;

    public MainWindow(
        CadSessionService cad,
        ShipCadSession shipCad,
        SceneSessionService scene,
        ShipDesignSession shipDesign,
        CadStudioDataMigration.Report migration)
    {
        _cad = cad;
        _shipCad = shipCad.Service;
        _scene = scene;
        _shipDesign = shipDesign;
        _migration = migration;
        _doc = cad.Document;
        _settings = cad.Settings;
        _bus = cad.Bus;
        _dispatcher = cad.Dispatcher;
        _tools = new CadToolController(_dispatcher, _settings);
        _shipTools = new CadToolController(shipCad.Dispatcher, shipCad.Settings);
        _modelRenderer = new CadModelRenderer(_doc, _settings);
        _artifacts = new CadArtifactDumper(_doc, _settings);
        _cad.ExportRoot = Path.Combine(_settings.DataRoot, "exports");
        _cad.FitHandler = FitActiveView;
        _shipCad.FitHandler = () => _shipEditor?.Fit();

        Title = "Novolis CAD Studio";
        Width = 1480;
        Height = 920;
        MinWidth = 1100;
        MinHeight = 640;
        Background = GraphicalProfile.BackgroundBrush;

        _render = new CadStudioRender(this);
        _files = new CadStudioFiles(this);
        _views = new CadStudioViews(this);
        _keys = new CadStudioKeys(this);
        _chrome = new CadStudioChrome(this);
        _isolate = new CadStudioIsolate(this);
        _dialogs = new CadStudioDialogs(this);
        _ship = new CadStudioShip(this);
        _commands = new CadStudioCommands(this);
        _settings.Load();
        Content = BuildLayout();
        _cad.Editor = _cadEditor;

        _cad.SceneBridged += OnSceneBridged;
        _cad.StudioWorkspaceRequested += id => SetStudioWorkspace(StudioWorkspaceIds.Parse(id));
        _cad.RenderStillHook = RenderStillFromHost;
        _doc.Changed += () =>
        {
            _bridgeDirty = true;
            RefreshTitle();
            TryCompleteIsolatePick();
            if (_workspace == StudioWorkspace.Simulation)
                RefreshSimulation();

            if (IsDraftWorkspace(_workspace))
            {
                SyncDraftOptionsUi();
                _feedback.SetStatus(DraftStatusLine());
            }

            if (IsSceneWorkspace(_workspace))
            {
                _views.RefreshLiveSceneFromCad();
                ApplyCadSelectionToScene();
            }

            if (!_doc.LastChangeWasSelection)
                CadStudioCapture.PrefetchRaylib(_doc.Document, _doc.SliceTopY);
        };
        _bus.Changed += RefreshTitle;
        _scene.DocumentChanged += () =>
        {
            RefreshTitle();
            if (IsSceneWorkspace(_workspace))
                _views.ApplySceneSelectionToCad();
        };
        _dispatcher.ToolChanged += () =>
        {
            SyncCommandHint();
            StyleActiveTool();
        };

        Opened += OnOpened;
        Closing += OnClosing;
        Closed += (_, _) => _documentWatch?.Dispose();
        KeyDown += OnKeyDown;
        _documentWatch = new CadStudioDocumentWatch(this);
        _documentWatch.Start();
        ApplyPreviewCameraSettings();
    }

    internal async Task OnSaveAsAsync()
    {
        await _files.OnSaveAsAsync();
    }

    internal void OnSave()
    {
        _files.OnSave();
    }

    internal async Task OnNewAsync()
    {
        await _files.OnNewAsync();
    }

    internal async Task OnOpenAsync()
    {
        await _files.OnOpenAsync();
    }

    internal async Task OnOpenRecentAsync(string path)
    {
        await _files.OnOpenRecentAsync(path);
    }

    internal void OnClearRecent()
    {
        _files.OnClearRecent();
    }

    internal async Task OnImportDxfAsync() => await _files.OnImportDxfAsync();

    internal async Task OnImportMeshAsync(string actionId, string extension, string label) =>
        await _files.OnImportMeshAsync(actionId, extension, label);

    internal async Task OnExportCadAsync(string actionId, string extension, string label, string? view = null) =>
        await _files.OnExportCadAsync(actionId, extension, label, view);

    internal void SetSceneBackend(SceneViewportBackendKind backend)
    {
        _views.SetSceneBackend(backend);
    }

    internal void SetSelectionMode(CadSelectionMode mode) => _commands.SetSelectionMode(mode);

    internal void SetStudioWorkspace(StudioWorkspace workspace)
    {
        if (IsSceneWorkspace(workspace))
        {
            _feedback.SetStatus("Mesh DCC, staging, and scene render live in 4D Studio.");
            workspace = StudioWorkspace.Draft3D;
        }

        if (workspace == StudioWorkspace.Ship)
        {
            _feedback.SetStatus("CAD Studio views are Plan, Draft 3D, and Simulation.");
            workspace = StudioWorkspace.Draft3D;
        }

        if (workspace == StudioWorkspace.Walkabout)
        {
            SetWalkabout(true);
            return;
        }

        if (workspace is not (StudioWorkspace.Draft3D or StudioWorkspace.Simulation))
            SetWalkabout(false);

        _views.SetStudioWorkspace(workspace);
        if (workspace is StudioWorkspace.Draft3D or StudioWorkspace.Simulation)
            CadStudioCapture.PrefetchRaylib(_doc.Document, _doc.SliceTopY);
    }

    internal void ToggleWalkabout() => SetWalkabout(!_walkabout);

    internal void SetWalkabout(bool on)
    {
        if (on)
            EnterWalkabout();
        else
            LeaveWalkabout();
    }

    void EnterWalkabout()
    {
        if (_workspace is not (StudioWorkspace.Draft3D or StudioWorkspace.Simulation))
            _views.SetStudioWorkspace(StudioWorkspace.Draft3D);
        _walkabout = true;
        if (_walkaboutWindow is { IsVisible: true })
        {
            _walkaboutWindow.Activate();
            RefreshModeChrome();
            return;
        }

        _walkaboutWindow = new CadStudioWalkaboutWindow(_doc, _settings, _cad, _cadEditor.Draft3DViewport, _render.Settings);
        _walkaboutWindow.Closed += OnWalkaboutClosed;
        _walkaboutWindow.Show(this);
        _feedback.SetStatus("Walkabout · WASD move · mouse look · Space/C up/down");
        RefreshModeChrome();
    }

    void LeaveWalkabout()
    {
        if (!_walkabout && _walkaboutWindow is null)
            return;
        _walkabout = false;
        var window = _walkaboutWindow;
        _walkaboutWindow = null;
        if (window is not null)
            _cadEditor.Draft3DViewport.ApplyWalkCamera(window.Walk);
        window?.Close();
        RefreshModeChrome();
        _feedback.SetStatus(DraftStatusLine());
    }

    void OnWalkaboutClosed(object? sender, EventArgs e)
    {
        if (_walkaboutWindow != sender)
            return;
        if (sender is CadStudioWalkaboutWindow walkabout)
            _cadEditor.Draft3DViewport.ApplyWalkCamera(walkabout.Walk);
        _walkaboutWindow = null;
        _walkabout = false;
        RefreshModeChrome();
        _feedback.SetStatus(DraftStatusLine());
    }

    internal void EnterShipWorkspace()
    {
        _views.EnterShipWorkspace();
    }

    internal void LeaveShipWorkspace()
    {
        _views.LeaveShipWorkspace();
    }

    internal void ShowGenericHosts(StudioWorkspace workspace, bool sceneMode)
    {
        _views.ShowGenericHosts(workspace, sceneMode);
    }

    internal static string WorkspaceBanner(StudioWorkspace workspace) =>
        CadStudioViews.WorkspaceBanner(workspace);

    internal void EnterDraftWorkspace(StudioWorkspace workspace)
    {
        _views.EnterDraftWorkspace(workspace);
    }

    internal void EnterSceneWorkspace(StudioWorkspace workspace)
    {
        _views.EnterSceneWorkspace(workspace);
    }

    internal void FitSceneViewport()
    {
        _views.FitSceneViewport();
    }

    internal void ApplyCadSelectionToScene()
    {
        _views.ApplyCadSelectionToScene();
    }

    internal void StopScenePresenting()
    {
        _views.StopScenePresenting();
    }

    internal void FinishWorkspaceSwitch(bool sceneMode)
    {
        _views.FinishWorkspaceSwitch(sceneMode);
    }

    internal void RefreshModeChrome()
    {
        _views.RefreshModeChrome();
    }

    internal Control BuildSceneHost(SceneEditorSurface surface)
    {
        return _views.BuildSceneHost(surface);
    }

    internal bool SceneHostMatches(StudioWorkspace workspace) =>
        _views.SceneHostMatches(workspace);

    internal void ShowSimulationManagers(bool simulation)
    {
        _views.ShowSimulationManagers(simulation);
    }

    internal void RefreshSimulation()
    {
        _views.RefreshSimulation();
    }

    internal void ApplyFindingMarks(IReadOnlyList<string> names)
    {
        _views.ApplyFindingMarks(names);
    }

    internal void ActivateFinding(string? entityName)
    {
        _views.ActivateFinding(entityName);
    }

    internal bool TryHandleTypedToolKey(KeyEventArgs e)
    {
        return _keys.TryHandleTypedToolKey(e);
    }

    internal static char? TypedChar(KeyEventArgs e) => CadStudioKeys.TypedChar(e);

    internal void OnKeyDown(object? sender, KeyEventArgs e)
    {
        _keys.OnKeyDown(sender, e);
    }

    internal bool TryHandleDraftEscape(KeyEventArgs e)
    {
        return _keys.TryHandleDraftEscape(e);
    }

    internal bool TryHandleDraftEditKeys(KeyEventArgs e)
    {
        return _keys.TryHandleDraftEditKeys(e);
    }

    internal bool TryHandleDraft3dViewKeys(KeyEventArgs e)
    {
        return _keys.TryHandleDraft3dViewKeys(e);
    }

    internal static CadStandardView? StandardViewFromKey(Key key) => CadStudioKeys.StandardViewFromKey(key);

    internal bool TryHandleDraftToolKeys(KeyEventArgs e)
    {
        return _keys.TryHandleDraftToolKeys(e);
    }

    internal string? DraftToolFromKey(Key key) => _keys.DraftToolFromKey(key);

    internal bool TryHandleFileKeys(KeyEventArgs e)
    {
        return _keys.TryHandleFileKeys(e);
    }

    internal void TryHandleAxisLockKeys(KeyEventArgs e)
    {
        _keys.TryHandleAxisLockKeys(e);
    }

    internal static string? AxisFromKey(KeyEventArgs e) => CadStudioKeys.AxisFromKey(e);

    internal void SyncWorkingSetUi()
    {
        _isolate.SyncWorkingSetUi();
    }

    internal void OnIsolateSubgraph()
    {
        _isolate.OnIsolateSubgraph();
    }

    internal void OnIsolateSpace()
    {
        _isolate.OnIsolateSpace();
    }

    internal void BeginIsolatePick(string kind, string hint)
    {
        _isolate.BeginIsolatePick(kind, hint);
    }

    internal void TryCompleteIsolatePick()
    {
        _isolate.TryCompleteIsolatePick();
    }

    internal void ExecuteIsolate(string actionId)
    {
        _isolate.ExecuteIsolate(actionId);
    }

    internal void OnIncludeSupport()
    {
        _isolate.OnIncludeSupport();
    }

    internal void OnCommitWorkingSet()
    {
        _isolate.OnCommitWorkingSet();
    }

    internal async void OnLeaveWorkingSet() => await _isolate.OnLeaveWorkingSetAsync();

    internal void OnLeaveWorkingSet(bool confirm) => _isolate.OnLeaveWorkingSet(confirm);

    internal async Task OnLeaveWorkingSetAsync(bool confirm = true) =>
        await _isolate.OnLeaveWorkingSetAsync(confirm);

    internal async Task<float?> AskNumberAsync(string title, float fallback)
    {
        return await _dialogs.AskNumberAsync(title, fallback);
    }

    internal async Task<string?> AskTextAsync(string title, string fallback) =>
        await _dialogs.AskTextAsync(title, fallback);

    internal async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        _dialogs.OnClosing(sender, e);
    }

    internal async Task<bool> ConfirmLeaveAsync(bool closing = false)
    {
        return await _dialogs.ConfirmLeaveAsync(closing);
    }

    internal async Task<int> AskChoiceAsync(string title, string message, string primary, string secondary, string cancel)
    {
        return await _dialogs.AskChoiceAsync(title, message, primary, secondary, cancel);
    }

    internal void OnOpenInFourD()
    {
        _files.OnOpenInFourD();
    }

    internal void OnOpenAssetStudio()
    {
        _files.OnOpenAssetStudio();
    }

    internal void OpenShipPath(string path)
    {
        _ship.OpenShipPath(path);
    }

    internal async Task OnSaveShipAsAsync()
    {
        await _ship.OnSaveShipAsAsync();
    }

    internal Control BuildLayout()
    {
        return _chrome.BuildLayout();
    }

    internal Control BuildModeBar()
    {
        return _chrome.BuildModeBar();
    }

    internal Border BuildWorkingSetBanner()
    {
        return _chrome.BuildWorkingSetBanner();
    }

    internal Control BuildCadHost(CadEditorSurface editor)
    {
        return _chrome.BuildCadHost(editor);
    }

    internal DockPanel BuildToolsColumn()
    {
        return _chrome.BuildToolsColumn();
    }

    internal Grid BuildManagersColumn(CadEditorSurface editor)
    {
        return _chrome.BuildManagersColumn(editor);
    }

    internal static DockPanel BuildManagerPane(string title, Control body) =>
        CadStudioChrome.BuildManagerPane(title, body);

    internal static void HideMeshModeStrips(CadEditorSurface editor) =>
        CadStudioChrome.HideMeshModeStrips(editor);

    internal Grid ComposeCadLayout(Control tools, Control center, Control managers)
    {
        return _chrome.ComposeCadLayout(tools, center, managers);
    }

    internal Control BuildDraftOptionsBar()
    {
        return _chrome.BuildDraftOptionsBar();
    }

    internal StackPanel CreateToolPalette()
    {
        return _chrome.CreateToolPalette();
    }

    internal void FillToolPalette(Panel row)
    {
        _chrome.FillToolPalette(row);
    }

    internal WrapPanel BuildDrawTools()
    {
        return _chrome.BuildDrawTools();
    }

    internal WrapPanel BuildInspectTools()
    {
        return _chrome.BuildInspectTools();
    }

    internal WrapPanel BuildDisplayTools()
    {
        return _chrome.BuildDisplayTools();
    }

    internal WrapPanel BuildViewTools()
    {
        return _chrome.BuildViewTools();
    }

    internal StackPanel CreateDraftOptionsRow()
    {
        return _chrome.CreateDraftOptionsRow();
    }

    internal void FillDraftOptionsRow(Panel row)
    {
        _chrome.FillDraftOptionsRow(row);
    }

    internal void AddUnitControls(Panel row)
    {
        _chrome.AddUnitControls(row);
    }

    internal void OnUnitChanged(object? sender, SelectionChangedEventArgs e)
    {
        _chrome.OnUnitChanged(sender, e);
    }

    internal void AddSnapControls(Panel row)
    {
        _chrome.AddSnapControls(row);
    }

    internal void OnSnapChanged(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _chrome.OnSnapChanged(sender, e);
    }

    internal void AddGridControls(Panel row)
    {
        _chrome.AddGridControls(row);
    }

    internal void OnGridChanged(object? sender, SelectionChangedEventArgs e)
    {
        _chrome.OnGridChanged(sender, e);
    }

    internal void AddContinuousControl(Panel row)
    {
        _chrome.AddContinuousControl(row);
    }

    internal void OnContinuousChanged(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _chrome.OnContinuousChanged(sender, e);
    }

    internal void AddLevelControls(Panel row)
    {
        _chrome.AddLevelControls(row);
    }

    internal void OnElevationChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        _chrome.OnElevationChanged(sender, e);
    }

    internal void AddIsolateLevelControl(Panel row)
    {
        _chrome.AddIsolateLevelControl(row);
    }

    internal void OnIsolateLevelChanged(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _chrome.OnIsolateLevelChanged(sender, e);
    }

    internal void AddAxisLockControls(Panel row)
    {
        _chrome.AddAxisLockControls(row);
    }

    internal static TextBlock ManagerTitle(string text) => CadStudioChrome.ManagerTitle(text);

    internal Button AxisLockBtn(string label, string axis, string agentId)
    {
        return _chrome.AxisLockBtn(label, axis, agentId);
    }

    internal void SyncDraftOptionsUi()
    {
        _chrome.SyncDraftOptionsUi();
    }

    internal static void StyleAxis(Button b, bool on) => CadStudioChrome.StyleAxis(b, on);

    internal static TextBlock SectionLabel(string text) => CadStudioChrome.SectionLabel(text);

    internal static Button Btn(string text, Action action, string agentId, string? tip = null) =>
        CadStudioChrome.Btn(text, action, agentId, tip);

    internal static Button CompactBtn(string text, Action action, string agentId, string? tip = null) =>
        CadStudioChrome.CompactBtn(text, action, agentId, tip);

    internal static Button IconBtn(string icon, Action action, string agentId, string tip) =>
        CadStudioChrome.IconBtn(icon, action, agentId, tip);

    internal static Button BannerIcon(string icon, Action action, string agentId, string tip) =>
        CadStudioChrome.BannerIcon(icon, action, agentId, tip);

    internal Button ToolIcon(string icon, string tool, Action action, string agentId, string tip)
    {
        return _chrome.ToolIcon(icon, tool, action, agentId, tip);
    }

    internal static WrapPanel ToolGroup() => CadStudioChrome.ToolGroup();

    internal static Control GroupRule() => CadStudioChrome.GroupRule();

    internal Control MoreDraft3dTools()
    {
        return _chrome.MoreDraft3dTools();
    }

    internal static MenuItem FlyoutCmd(string header, Action action) =>
        CadStudioChrome.FlyoutCmd(header, action);

    internal void StyleActiveTool()
    {
        _chrome.StyleActiveTool();
    }

    internal Button ModeBtn(string label, StudioWorkspace workspace, string agentId, string tip) => _chrome.ModeBtn(label, workspace, agentId, tip);

    internal static MenuItem MenuCmd(string header, Action action, string agentId, KeyGesture? gesture = null) =>
        CadStudioChrome.MenuCmd(header, action, agentId, gesture);

    internal void AddPlanTool(Panel row, Control tool)
    {
        _chrome.AddPlanTool(row, tool);
    }

    internal void AddDraft3dTool(Panel row, Control tool)
    {
        _chrome.AddDraft3dTool(row, tool);
    }

    internal static void StyleMode(Button button, bool on) => CadStudioChrome.StyleMode(button, on);

    internal static Control Sep() => CadStudioChrome.Sep();

    internal void InvalidateDraftViews()
    {
        _commands.InvalidateDraftViews();
    }

    internal void SyncCommandHint()
    {
        if (_isolatePick is not null)
            return;
        _commandBar.PromptLabel = _tools.PromptHint;
        _commandBar.Placeholder = "Type a command…";
    }

    internal void ExecTool(string tool) => _commands.ExecTool(tool);

    internal void ExecCadPose(string pose)
    {
        _commands.ExecCadPose(pose);
    }

    internal async Task ExecFeatureAsync(string actionId, string title, float fallback, string property)
    {
        await _commands.ExecFeatureAsync(actionId, title, fallback, property);
    }

    internal void ExecProps(string actionId, Dictionary<string, string> properties) =>
        _commands.ExecProps(actionId, properties);

    internal void ExecBoolean(string operation)
    {
        _commands.ExecBoolean(operation);
    }

    internal void OnMeasure()
    {
        _commands.OnMeasure();
    }

    internal async Task OnMoveByDistanceAsync() => await _commands.OnMoveByDistanceAsync();

    internal async Task OnPaintFaceAsync() => await _commands.OnPaintFaceAsync();

    internal async Task OnDecalAsync() => await _commands.OnDecalAsync();

    internal async Task OnAlignAsync() => await _commands.OnAlignAsync();

    internal void OnIsolateObjects() => _commands.OnIsolateObjects();

    internal void OnEndIsolateObjects() => _commands.OnEndIsolateObjects();

    internal void OnIsolateAsFile() => _commands.OnIsolateAsFile();

    internal void OnReloadReferences() => _commands.OnReloadReferences();

    internal async void OnOpenReference() => await _commands.OnOpenReferenceAsync();

    internal void SetDisplayMode(CadDraftDisplayMode mode)
    {
        _commands.SetDisplayMode(mode);
    }

    internal void ToggleDraft3DLayout()
    {
        _commands.ToggleDraft3DLayout();
    }

    internal void ExecCad(string actionId, float? height = null, float? diameter = null, float? radius = null, float? distance = null)
    {
        _commands.ExecCad(actionId, height, diameter, radius, distance);
    }

    internal void ExecPrompt(string prompt)
    {
        _commands.ExecPrompt(prompt);
    }

    internal void SetElevation(float elevation)
    {
        _commands.SetElevation(elevation);
    }

    internal void NudgeElevation(float delta) => _commands.NudgeElevation(delta);

    internal void OnUndo()
    {
        _commands.OnUndo();
    }

    internal void OnReload()
    {
        var result = _cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.Reload });
        if (!result.Ok)
            _feedback.FlashError(result.Message);
        else
        {
            _bridgeDirty = true;
            _feedback.Flash(result.Message);
            InvalidateDraftViews();
        }
    }

    internal void ApplyPreviewCameraSettings()
    {
        if (_cadEditor is null)
            return;
        _cadEditor.Draft3DViewport.SetFieldOfView(_render.Settings.CameraFov);
        if (_walkaboutWindow is { } walk)
        {
            walk.Walk.FieldOfViewDegrees = _render.Settings.CameraFov;
            walk.Walk.EyeHeight = _render.Settings.EyeHeight;
        }
    }

    internal void OnRedo()
    {
        _commands.OnRedo();
    }

    internal void OnDelete()
    {
        _commands.OnDelete();
    }

    internal void FitActiveView()
    {
        _commands.FitActiveView();
    }

    internal void OnOpened(object? sender, EventArgs e)
    {
        _commands.OnOpened(sender, e);
    }

    internal void OnBridge()
    {
        _commands.OnBridge();
    }

    internal void OnSceneBridged(SceneDocument scene)
    {
        _commands.OnSceneBridged(scene);
    }

    internal void EnsureSceneFromCad(bool force)
    {
        _commands.EnsureSceneFromCad(force);
    }

    internal void RefreshTitle()
    {
        _commands.RefreshTitle();
    }

    internal void SetStandardView(CadStandardView view)
    {
        _commands.SetStandardView(view);
    }

    internal static string PortStatusLine() => CadStudioCommands.PortStatusLine();

    internal void FrameSelection()
    {
        _commands.FrameSelection();
    }

    internal void OnHide() => _commands.OnHide();

    internal void OnShow() => _commands.OnShow();

    internal void OnRename() => _commands.OnRename();

    internal void ToggleObjects()
    {
        _commands.ToggleObjects();
    }

    internal void ToggleFeatures()
    {
        _commands.ToggleFeatures();
    }

    internal void ToggleAttributes()
    {
        _commands.ToggleAttributes();
    }

    internal void SyncManagerColumn()
    {
        _commands.SyncManagerColumn();
    }

    internal string DraftStatusLine()
    {
        return _commands.DraftStatusLine();
    }

    internal string SceneSelectionLabel()
    {
        return _commands.SceneSelectionLabel();
    }

    internal async Task OnInsertUnitAsync() => await _files.OnInsertUnitAsync();

    internal async Task OnInsertReferenceAsync() => await _files.OnInsertReferenceAsync();

    internal async Task OnExportPhysAsync() => await _files.OnExportPhysAsync();

    internal async Task OnDumpArtifactsAsync() => await _files.OnDumpArtifactsAsync();

    internal async Task OnExportSceneAsync() => await _files.OnExportSceneAsync();

    internal async Task OnExportCyclesAsync() => await _render.OnExportCyclesAsync();

    internal async Task OnRenderEngineStillsAsync() => await _render.OnRenderEngineStillsAsync();

    internal async Task OnRenderStillAsync(string? engine = null, string? target = null) =>
        await _render.OnRenderStillAsync(engine, target);

    internal async Task OnRenderMovieAsync(string move) =>
        await _render.OnRenderMovieAsync(move);

    internal CadCommandResultDto RenderStillFromHost(CadCommandDto command) =>
        _render.RenderStillFromHost(command);

    internal void ReplaceSceneHost() => _render.ReplaceSceneHost();

    internal static void Detach(Control control) => CadStudioRender.Detach(control);

    internal void OnSliceTop() => _render.OnSliceTop();

    internal void OnClearSlice() => _render.OnClearSlice();

    internal void OnRenderCurrentView() => _render.OnRenderCurrentView();

    internal async Task OnRenderSettingsAsync() => await _render.OnRenderSettingsAsync();

    internal void ShowRenderPreview(string path) => _render.ShowRenderPreview(path);

    internal void OnOpenPictureViewer()
    {
        var latest = _render.LatestRender();
        if (latest is null)
        {
            _feedback.FlashError("No render yet.");
            return;
        }

        ShowRenderPreview(latest);
    }

    internal async Task OnSaveCurrentViewAsync() => await _render.OnSaveCurrentViewAsync();

    internal async Task OnSaveCurrentPreviewAsync() => await _render.OnSaveCurrentPreviewAsync();

    internal async Task<(string Engine, string Target)?> AskRenderAsync(string engine, string target) =>
        await _dialogs.AskRenderAsync(engine, target);

    internal static T WaitForUiTask<T>(Task<T> task)
    {
        if (task.IsCompleted || !Dispatcher.UIThread.CheckAccess())
            return task.GetAwaiter().GetResult();
        var frame = new DispatcherFrame();
        task.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
        Dispatcher.UIThread.PushFrame(frame);
        return task.GetAwaiter().GetResult();
    }

    private sealed class RestoreVisibility : IDisposable
    {
        private readonly List<(CadEntity Entity, bool Visible)> _changed;
        private readonly CadDocumentSession? _document;

        public RestoreVisibility(List<(CadEntity Entity, bool Visible)> changed, CadDocumentSession? document = null)
        {
            _changed = changed;
            _document = document;
        }

        public void Dispose()
        {
            foreach (var (entity, visible) in _changed)
                entity.Visible = visible;
            _document?.Notify();
        }
    }

    internal static bool IsSceneWorkspace(StudioWorkspace w) =>
        w is StudioWorkspace.Model or StudioWorkspace.Stage or StudioWorkspace.Rendering;

    internal static bool IsDraftWorkspace(StudioWorkspace w) =>
        w is StudioWorkspace.Draft2D or StudioWorkspace.Draft3D;

}
