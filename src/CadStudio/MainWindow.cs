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
    private readonly CadSessionService _cad;
    private readonly CadSessionService _shipCad;
    private readonly SceneSessionService _scene;
    private readonly CadDocumentSession _doc;
    private readonly CadEditorSettings _settings;
    private readonly CadCommandBus _bus;
    private readonly CadCommandDispatcher _dispatcher;
    private readonly CadToolController _tools;
    private readonly CadToolController _shipTools;
    private readonly CadModelRenderer _modelRenderer;
    private readonly CadArtifactDumper _artifacts;
    private readonly ShipDesignSession _shipDesign;
    private readonly CadStudioDataMigration.Report _migration;

    private CadEditorSurface _cadEditor = null!;
    private CadEditorSurface _shipEditor = null!;
    private SceneEditorSurface _sceneEditor = null!;
    private Panel _host = null!;
    private Control _cadHost = null!;
    private Control _sceneHost = null!;
    private Control _shipHost = null!;
    private StagePage? _stagePage;
    private Control _draftBarHost = null!;
    private Control _toolPalette = null!;
    private StudioFeedback _feedback = null!;
    private StudioCommandBar _commandBar = null!;
    private CheckBox _snapCheck = null!;
    private ComboBox _gridCombo = null!;
    private Button _lockNone = null!;
    private Button _lockX = null!;
    private Button _lockY = null!;
    private Button _lockZ = null!;
    private ComboBox _unitCombo = null!;
    private CheckBox _continuousCheck = null!;
    private CheckBox _isolateCheck = null!;
    private NumericUpDown _elevationBox = null!;
    private TextBlock _modeBanner = null!;
    private TextBlock _portsLine = null!;
    private Control _exportPhysBtn = null!;
    private Control _dumpBtn = null!;
    private Control _undoBtn = null!;
    private Control _redoBtn = null!;
    private Control _deleteBtn = null!;
    private Control _isolateSubgraphBtn = null!;
    private Control _isolateSpaceBtn = null!;
    private Control _toolbarIsolateSubgraphBtn = null!;
    private Control _toolbarIsolateSpaceBtn = null!;
    private Control _commitWorkingSetBtn = null!;
    private CheckBox _localSpaceCheck = null!;
    private Control _bridgeBtn = null!;
    private Button _modePlan = null!;
    private Button _modeDraft3D = null!;
    private Button _modeModel = null!;
    private Button _modeStage = null!;
    private Border _workingSetBanner = null!;
    private TextBlock _workingSetLabel = null!;
    private readonly List<Control> _planTools = [];
    private readonly List<Control> _draft3dTools = [];
    private readonly List<Control> _planOptions = [];
    private string? _isolatePick;
    private readonly Dictionary<string, Button> _toolButtons = new(StringComparer.OrdinalIgnoreCase);
    private Control _toolPaletteHost = null!;
    private Control _objectsHost = null!;
    private Control _attributesHost = null!;
    private Grid _managersHost = null!;
    private Grid _cadLayout = null!;
    private bool _objectsVisible = true;
    private bool _attributesVisible = true;
    private bool _forceClose;
    private StudioWorkspace _workspace = StudioWorkspace.Draft2D;
    private bool _scenePresenting;
    private SceneViewportBackendKind _sceneBackend = SceneViewportBackendKind.OpenGl;
    private IDisposable? _shipAttachment;
    private bool _bridgeDirty = true;
    private bool _syncingDraftUi;
    private bool _dumpBusy;
    private int _sceneFitRetries;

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
            if (IsDraftWorkspace(_workspace))
            {
                SyncDraftOptionsUi();
                _feedback.SetStatus(DraftStatusLine());
            }
        };
        _bus.Changed += RefreshTitle;
        _scene.DocumentChanged += RefreshTitle;
        _dispatcher.ToolChanged += () =>
        {
            _commandBar.PromptLabel = _tools.PromptHint;
            _commandBar.Placeholder = _tools.PromptHint;
            StyleActiveTool();
        };

        Opened += OnOpened;
        Closing += OnClosing;
        KeyDown += OnKeyDown;
    }

    private Control BuildLayout()
    {
        var chrome = StudioChrome.Create();
        _feedback = chrome.CreateFeedback();
        AgentProperties.SetId(chrome.StatusLine, "cad.studio.status");
        AgentProperties.SetId(chrome.FlashLine, "cad.studio.flash");

        var menu = BuildMenu();
        var toolbar = BuildModeBar();
        _draftBarHost = BuildDraftOptionsBar();
        _workingSetBanner = BuildWorkingSetBanner();

        _modeBanner = new TextBlock
        {
            Margin = new Thickness(12, 2, 12, 4),
            FontSize = 12,
            Foreground = GraphicalProfile.MutedBrush,
            Text = "Plan",
            IsVisible = false,
        };
        AgentProperties.SetId(_modeBanner, "cad.studio.modeBanner");

        _cadEditor = new CadEditorSurface(_doc, _settings, _bus, _dispatcher, _tools, _modelRenderer);
        AgentProperties.SetId(_cadEditor.DraftViewport, "cad.studio.viewport.plan");
        AgentProperties.SetId(_cadEditor.Draft3DViewport, "cad.studio.viewport.draft3d");
        AgentProperties.SetId(_cadEditor.ModelHost, "cad.studio.viewport.preview");
        AgentProperties.SetId(_cadEditor.SceneTree, "cad.studio.sceneTree");
        AgentProperties.SetId(_cadEditor.PropertyPanel, "cad.studio.properties");

        _cadHost = BuildCadHost(_cadEditor);

        _shipEditor = new CadEditorSurface(
            _shipCad.Document,
            _shipCad.Settings,
            _shipCad.Bus,
            _shipCad.Dispatcher,
            _shipTools,
            new CadModelRenderer(_shipCad.Document, _shipCad.Settings));
        AgentProperties.SetId(_shipEditor.ModelHost, "cad.studio.ship.viewport.model");
        _shipCad.Editor = _shipEditor;
        var shipStatus = new TextBlock
        {
            Text = "PLAN",
            Margin = new Thickness(8, 4),
            Foreground = GraphicalProfile.TextBrush,
        };
        AgentProperties.SetId(shipStatus, "cad.studio.ship.status");
        _shipHost = ShipDesignChrome.CreateShell(_shipCad, _shipDesign, _shipEditor, shipStatus);
        _shipHost.IsVisible = false;

        _sceneEditor = new SceneEditorSurface(_scene, composeDefaultLayout: false, _sceneBackend);
        _sceneHost = BuildSceneHost(_sceneEditor);

        _host = new Panel();
        _host.Children.Add(_cadHost);
        _host.Children.Add(_sceneHost);
        _host.Children.Add(_shipHost);

        _commandBar = new StudioCommandBar();
        AgentProperties.SetId(_commandBar, "cad.studio.commandBar.host");
        if (_commandBar.Content is Border { Child: Panel commandRow })
        {
            foreach (var child in commandRow.Children)
            {
                if (child is TextBox input)
                    AgentProperties.SetId(input, "cad.studio.commandBar", AgentRoleNames.TextBox);
            }
        }

        _commandBar.PromptLabel = _tools.PromptHint;
        _commandBar.Placeholder = _tools.PromptHint;
        _commandBar.Submitted += (_, e) =>
        {
            if (_tools.IsDrawingTool && CadToolController.LooksLikeTypedInput(e.Text))
            {
                if (!_tools.TryApplyTyped(e.Text))
                    _feedback.FlashError("Type a length, x,z, or width x depth.");
                else
                    _feedback.SetStatus(DraftStatusLine());
                _commandBar.PromptLabel = _tools.PromptHint;
                _commandBar.Placeholder = _tools.PromptHint;
                InvalidateDraftViews();
                return;
            }

            var result = _cad.Execute(new CadCommandDto
            {
                ActionId = CadSessionActionIds.RunCommand,
                Prompt = e.Text,
            });
            if (!result.Ok)
                _feedback.FlashError(result.Message);
            else
            {
                _feedback.SetStatus($"OK — {e.Text}");
                SyncDraftOptionsUi();
                _cadEditor.Draft3DViewport.InvalidateVisual();
                _cadEditor.DraftViewport.InvalidateVisual();
            }

            _commandBar.PromptLabel = _tools.PromptHint;
            _commandBar.Placeholder = _tools.PromptHint;
        };
        _commandBar.Cancelled += (_, _) =>
        {
            _tools.Cancel();
            _commandBar.PromptLabel = _tools.PromptHint;
            _commandBar.Placeholder = _tools.PromptHint;
        };

        var topStack = new StackPanel { Spacing = 0 };
        topStack.Children.Add(menu);
        topStack.Children.Add(toolbar);
        topStack.Children.Add(_workingSetBanner);
        topStack.Children.Add(_draftBarHost);
        topStack.Children.Add(_modeBanner);

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        root.Children.Add(topStack);
        Grid.SetRow(_host, 1);
        root.Children.Add(_host);
        Grid.SetRow(_commandBar, 2);
        root.Children.Add(_commandBar);

        _portsLine = new TextBlock
        {
            Margin = new Thickness(10, 2),
            FontSize = 11,
            Opacity = 0.75,
            Foreground = GraphicalProfile.TextBrush,
            Text = PortStatusLine(),
            IsVisible = false,
        };
        AgentProperties.SetId(_portsLine, "cad.studio.ports");

        var bottom = new StackPanel
        {
            Spacing = 0,
            Children = { chrome.FlashLine, chrome.StatusLine, _portsLine },
        };

        return new DockPanel
        {
            Children =
            {
                new Border
                {
                    [DockPanel.DockProperty] = Dock.Bottom,
                    Child = bottom,
                },
                root,
            },
        };
    }

    private Menu BuildMenu()
    {
        var menu = new Menu { Margin = new Thickness(4, 2, 4, 0) };
        AgentProperties.SetId(menu, "cad.studio.menu");
        menu.Items.Add(BuildFileMenu());
        menu.Items.Add(BuildEditMenu());
        menu.Items.Add(BuildModifyMenu());
        menu.Items.Add(BuildMaterialsMenu());
        menu.Items.Add(BuildIsolateMenu());
        menu.Items.Add(BuildViewMenu());
        menu.Items.Add(BuildRenderMenu());
        menu.Items.Add(BuildModeMenu());
        return menu;
    }

    private MenuItem BuildFileMenu()
    {
        var file = new MenuItem { Header = "File" };
        file.Items.Add(MenuCmd("New", () => _ = OnNewAsync(), "cad.studio.tool.new", new KeyGesture(Key.N, KeyModifiers.Control)));
        file.Items.Add(MenuCmd("Open…", () => _ = OnOpenAsync(), "cad.studio.tool.open", new KeyGesture(Key.O, KeyModifiers.Control)));
        file.Items.Add(MenuCmd("Save", OnSave, "cad.studio.tool.save", new KeyGesture(Key.S, KeyModifiers.Control)));
        file.Items.Add(MenuCmd("Save As…", () => _ = OnSaveAsAsync(), "cad.studio.tool.saveAs", new KeyGesture(Key.S, KeyModifiers.Control | KeyModifiers.Shift)));
        file.Items.Add(new Separator());
        file.Items.Add(MenuCmd("Insert unit…", () => _ = OnInsertUnitAsync(), "cad.studio.tool.insert"));
        file.Items.Add(MenuCmd("References…", () => _ = CadReferenceBrowser.BrowseAsync(this, _doc, SetStudioWorkspace, _feedback), "cad.studio.tool.references"));
        file.Items.Add(new Separator());
        file.Items.Add(MenuCmd("Import DXF…", () => _ = OnImportDxfAsync(), "cad.studio.import.dxf"));
        file.Items.Add(MenuCmd("Import STL…", () => _ = OnImportMeshAsync(CadSessionActionIds.ImportStl, "stl", "STL mesh"), "cad.studio.import.stl"));
        file.Items.Add(MenuCmd("Import OBJ…", () => _ = OnImportMeshAsync(CadSessionActionIds.ImportObj, "obj", "Wavefront OBJ"), "cad.studio.import.obj"));
        file.Items.Add(MenuCmd("Import STEP…", () => _ = OnImportMeshAsync(CadSessionActionIds.ImportStep, "step", "STEP"), "cad.studio.import.step"));
        file.Items.Add(MenuCmd("Export DXF…", () => _ = OnExportCadAsync(CadSessionActionIds.ExportDxf, "dxf", "DXF"), "cad.studio.export.dxf"));
        file.Items.Add(MenuCmd("Export STL…", () => _ = OnExportCadAsync(CadSessionActionIds.ExportStl, "stl", "STL mesh"), "cad.studio.export.stl"));
        file.Items.Add(MenuCmd("Export OBJ…", () => _ = OnExportCadAsync(CadSessionActionIds.ExportObj, "obj", "Wavefront OBJ"), "cad.studio.export.obj"));
        file.Items.Add(MenuCmd("Export STEP…", () => _ = OnExportCadAsync(CadSessionActionIds.ExportStep, "step", "STEP"), "cad.studio.export.step"));
        _exportPhysBtn = MenuCmd("Export Phys…", () => _ = OnExportPhysAsync(), "cad.studio.tool.exportPhys");
        _dumpBtn = MenuCmd("Dump…", () => _ = OnDumpArtifactsAsync(), "cad.studio.tool.dump");
        file.Items.Add(_exportPhysBtn);
        file.Items.Add(_dumpBtn);
        file.Items.Add(MenuCmd("Export Scene…", () => _ = OnExportSceneAsync(), "cad.studio.exportScene"));
        return file;
    }

    private MenuItem BuildEditMenu()
    {
        var edit = new MenuItem { Header = "Edit" };
        _undoBtn = MenuCmd("Undo", OnUndo, "cad.studio.undo", new KeyGesture(Key.Z, KeyModifiers.Control));
        _redoBtn = MenuCmd("Redo", OnRedo, "cad.studio.redo", new KeyGesture(Key.Y, KeyModifiers.Control));
        _deleteBtn = MenuCmd("Delete", OnDelete, "cad.studio.delete", new KeyGesture(Key.Delete));
        edit.Items.Add(_undoBtn);
        edit.Items.Add(_redoBtn);
        edit.Items.Add(_deleteBtn);
        edit.Items.Add(new Separator());
        edit.Items.Add(MenuCmd("Hide", OnHide, "cad.studio.hide", new KeyGesture(Key.H)));
        edit.Items.Add(MenuCmd("Show", OnShow, "cad.studio.show", new KeyGesture(Key.H, KeyModifiers.Shift)));
        edit.Items.Add(MenuCmd("Rename", OnRename, "cad.studio.rename", new KeyGesture(Key.F2)));
        return edit;
    }

    private MenuItem BuildIsolateMenu()
    {
        var isolate = new MenuItem { Header = "Isolate" };
        _isolateSubgraphBtn = MenuCmd("Isolate subgraph", OnIsolateSubgraph, "cad.studio.isolate.subgraph");
        _isolateSpaceBtn = MenuCmd("Isolate space", OnIsolateSpace, "cad.studio.isolate.space");
        _commitWorkingSetBtn = MenuCmd("Commit working set", OnCommitWorkingSet, "cad.studio.isolate.commit");
        isolate.Items.Add(_isolateSubgraphBtn);
        isolate.Items.Add(_isolateSpaceBtn);
        isolate.Items.Add(MenuCmd("Include support", OnIncludeSupport, "cad.studio.isolate.support"));
        isolate.Items.Add(_commitWorkingSetBtn);
        isolate.Items.Add(MenuCmd("Leave working set", OnLeaveWorkingSet, "cad.studio.isolate.leave"));
        return isolate;
    }

    private MenuItem BuildModifyMenu()
    {
        var modify = new MenuItem { Header = "Modify" };
        modify.Items.Add(MenuCmd("Extrude", () => _ = ExecFeatureAsync(CadSessionActionIds.ExtrudeProfile, "Extrude height (m)", 2.4f, "height"), "cad.studio.modify.extrude"));
        modify.Items.Add(MenuCmd("Cut", () => _ = ExecFeatureAsync(CadSessionActionIds.ExtrudeCut, "Cut depth (m)", 0.1f, "height"), "cad.studio.modify.cut"));
        modify.Items.Add(MenuCmd("Revolve", () => ExecCad(CadSessionActionIds.Revolve), "cad.studio.modify.revolve"));
        modify.Items.Add(MenuCmd("Hole", () => _ = ExecFeatureAsync(CadSessionActionIds.Hole, "Hole diameter (m)", 0.02f, "diameter"), "cad.studio.modify.hole"));
        modify.Items.Add(MenuCmd("Fillet", () => _ = ExecFeatureAsync(CadSessionActionIds.Fillet, "Fillet radius (m)", 0.01f, "radius"), "cad.studio.modify.fillet"));
        modify.Items.Add(MenuCmd("Chamfer", () => _ = ExecFeatureAsync(CadSessionActionIds.Chamfer, "Chamfer distance (m)", 0.01f, "distance"), "cad.studio.modify.chamfer"));
        modify.Items.Add(MenuCmd("Sweep", () => ExecCad(CadSessionActionIds.Sweep), "cad.studio.modify.sweep"));
        modify.Items.Add(MenuCmd("Loft", () => ExecCad(CadSessionActionIds.Loft), "cad.studio.modify.loft"));
        modify.Items.Add(MenuCmd("Shell", () => _ = ExecFeatureAsync(CadSessionActionIds.Shell, "Shell thickness (m)", 0.01f, "distance"), "cad.studio.modify.shell"));
        modify.Items.Add(new Separator());
        modify.Items.Add(MenuCmd("Boolean subtract", () => ExecBoolean("subtract"), "cad.studio.modify.subtract"));
        modify.Items.Add(MenuCmd("Boolean union", () => ExecBoolean("union"), "cad.studio.modify.union"));
        modify.Items.Add(MenuCmd("Boolean intersect", () => ExecBoolean("intersect"), "cad.studio.modify.intersect"));
        modify.Items.Add(MenuCmd("Mirror", () => ExecCad(CadSessionActionIds.Symmetry), "cad.studio.modify.mirror"));
        modify.Items.Add(MenuCmd("Linear array", () => ExecCad(CadSessionActionIds.Clone), "cad.studio.modify.clone"));
        modify.Items.Add(MenuCmd("Measure", OnMeasure, "cad.studio.modify.measure", new KeyGesture(Key.M)));
        modify.Items.Add(new Separator());
        modify.Items.Add(MenuCmd("Weld", () => ExecCad(CadSessionActionIds.Weld), "cad.studio.modify.weld"));
        modify.Items.Add(MenuCmd("Optimize", () => ExecCad(CadSessionActionIds.Optimize), "cad.studio.modify.optimize"));
        modify.Items.Add(MenuCmd("Mesh from solid", () => ExecCad(CadSessionActionIds.MeshFromSolid), "cad.studio.modify.mesh"));
        modify.Items.Add(MenuCmd("Group", () => ExecCad(CadSessionActionIds.Group), "cad.studio.modify.group"));
        modify.Items.Add(new Separator());
        modify.Items.Add(MenuCmd("Slope", () => ExecCad(CadSessionActionIds.Slope), "cad.studio.modify.slope"));
        modify.Items.Add(MenuCmd("Column", () => ExecCad(CadSessionActionIds.Column), "cad.studio.modify.column"));
        return modify;
    }

    private MenuItem BuildMaterialsMenu()
    {
        var materials = new MenuItem { Header = "Materials" };
        materials.Items.Add(MenuCmd("Material library…", () => _ = OnMaterialLibraryAsync(), "cad.studio.materials.library"));
        materials.Items.Add(MenuCmd("Assign Steel", () => AssignMaterial("Steel"), "cad.studio.materials.steel"));
        materials.Items.Add(MenuCmd("Assign Aluminum", () => AssignMaterial("Aluminum"), "cad.studio.materials.aluminum"));
        materials.Items.Add(MenuCmd("Assign Plastic", () => AssignMaterial("Plastic"), "cad.studio.materials.plastic"));
        materials.Items.Add(MenuCmd("Assign Concrete", () => AssignMaterial("Concrete"), "cad.studio.materials.concrete"));
        materials.Items.Add(MenuCmd("Assign Glass", () => AssignMaterial("Glass"), "cad.studio.materials.glass"));
        return materials;
    }

    private MenuItem BuildViewMenu()
    {
        var view = new MenuItem { Header = "View" };
        view.Items.Add(MenuCmd("Fit", FitActiveView, "cad.studio.fit", new KeyGesture(Key.F)));
        view.Items.Add(MenuCmd("Frame selection", FrameSelection, "cad.studio.frame", new KeyGesture(Key.F, KeyModifiers.Shift)));
        view.Items.Add(MenuCmd("Top", () => SetStandardView(CadStandardView.Top), "cad.studio.view.top"));
        view.Items.Add(MenuCmd("Bottom", () => SetStandardView(CadStandardView.Bottom), "cad.studio.view.bottom"));
        view.Items.Add(MenuCmd("Front", () => SetStandardView(CadStandardView.Front), "cad.studio.view.front"));
        view.Items.Add(MenuCmd("Back", () => SetStandardView(CadStandardView.Back), "cad.studio.view.back"));
        view.Items.Add(MenuCmd("Left", () => SetStandardView(CadStandardView.Left), "cad.studio.view.left"));
        view.Items.Add(MenuCmd("Right", () => SetStandardView(CadStandardView.Right), "cad.studio.view.right"));
        view.Items.Add(MenuCmd("Iso", () => SetStandardView(CadStandardView.Iso), "cad.studio.view.iso"));
        view.Items.Add(new Separator());
        view.Items.Add(MenuCmd("Wireframe", () => SetDisplayMode(CadDraftDisplayMode.Wire), "cad.studio.view.wire"));
        view.Items.Add(MenuCmd("Hidden line", () => SetDisplayMode(CadDraftDisplayMode.Hidden), "cad.studio.view.hidden"));
        view.Items.Add(MenuCmd("Shaded", () => SetDisplayMode(CadDraftDisplayMode.Shaded), "cad.studio.view.shaded"));
        view.Items.Add(MenuCmd("Shaded with edges", () => SetDisplayMode(CadDraftDisplayMode.ShadedEdges), "cad.studio.view.shadededges"));
        view.Items.Add(new Separator());
        view.Items.Add(MenuCmd("Slice top", OnSliceTop, "cad.studio.view.slice"));
        view.Items.Add(MenuCmd("Clear slice", OnClearSlice, "cad.studio.view.slice.clear"));
        view.Items.Add(MenuCmd("Features", ToggleFeatures, "cad.studio.view.features"));
        view.Items.Add(new Separator());
        view.Items.Add(MenuCmd("Objects", ToggleObjects, "cad.studio.view.objects"));
        view.Items.Add(MenuCmd("Attributes", ToggleAttributes, "cad.studio.view.attributes"));
        _bridgeBtn = MenuCmd("Bridge to Model", OnBridge, "cad.studio.bridge");
        view.Items.Add(_bridgeBtn);
        return view;
    }

    private MenuItem BuildModeMenu()
    {
        var mode = new MenuItem { Header = "Mode" };
        mode.Items.Add(MenuCmd("Plan", () => SetStudioWorkspace(StudioWorkspace.Draft2D), "cad.studio.menu.plan"));
        mode.Items.Add(MenuCmd("Draft 3D", () => SetStudioWorkspace(StudioWorkspace.Draft3D), "cad.studio.menu.draft3d"));
        mode.Items.Add(MenuCmd("Model", () => SetStudioWorkspace(StudioWorkspace.Model), "cad.studio.menu.model"));
        mode.Items.Add(MenuCmd("Stage", () => SetStudioWorkspace(StudioWorkspace.Stage), "cad.studio.menu.stage"));
        return mode;
    }

    private MenuItem BuildRenderMenu()
    {
        var render = new MenuItem { Header = "Render" };
        render.Items.Add(MenuCmd("Current view", OnRenderCurrentView, "cad.studio.render.current"));
        render.Items.Add(MenuCmd("Save current view…", () => _ = OnSaveCurrentViewAsync(), "cad.studio.render.save"));
        render.Items.Add(MenuCmd("Render…", () => _ = OnRenderStillAsync("ask", "ask"), "cad.studio.render.still"));
        var stills = new MenuItem { Header = "Stills" };
        stills.Items.Add(MenuCmd("Plan PNG…", () => _ = OnExportCadAsync(CadSessionActionIds.ExportPlanPng, "png", "PNG image"), "cad.studio.render.plan"));
        stills.Items.Add(MenuCmd("Model PNG…", () => _ = OnExportCadAsync(CadSessionActionIds.ExportModelPng, "png", "PNG image"), "cad.studio.render.model"));
        stills.Items.Add(MenuCmd("Shaded iso…", () => _ = OnExportCadAsync(CadSessionActionIds.ExportShadedPng, "png", "PNG image", "iso"), "cad.studio.render.shaded"));
        stills.Items.Add(MenuCmd("Shaded front…", () => _ = OnExportCadAsync(CadSessionActionIds.ExportShadedPng, "png", "PNG image", "front"), "cad.studio.render.front"));
        stills.Items.Add(MenuCmd("Shaded top…", () => _ = OnExportCadAsync(CadSessionActionIds.ExportShadedPng, "png", "PNG image", "top"), "cad.studio.render.top"));
        stills.Items.Add(MenuCmd("Shaded left…", () => _ = OnExportCadAsync(CadSessionActionIds.ExportShadedPng, "png", "PNG image", "left"), "cad.studio.render.left"));
        stills.Items.Add(MenuCmd("Shaded right…", () => _ = OnExportCadAsync(CadSessionActionIds.ExportShadedPng, "png", "PNG image", "right"), "cad.studio.render.right"));
        stills.Items.Add(MenuCmd("Shaded back…", () => _ = OnExportCadAsync(CadSessionActionIds.ExportShadedPng, "png", "PNG image", "back"), "cad.studio.render.back"));
        stills.Items.Add(MenuCmd("Shaded SVG…", () => _ = OnExportCadAsync(CadSessionActionIds.ExportSvg, "svg", "SVG drawing", "iso"), "cad.studio.render.svg"));
        stills.Items.Add(MenuCmd("Cycles stills…", () => _ = OnExportCyclesAsync(), "cad.studio.render.cycles"));
        render.Items.Add(stills);
        var sheets = new MenuItem { Header = "Sheets and tours" };
        sheets.Items.Add(MenuCmd("Contact sheet…", () => _ = OnExportCadAsync(CadSessionActionIds.ExportContactSheet, "png", "PNG image"), "cad.studio.render.sheet"));
        sheets.Items.Add(MenuCmd("View tour…", () => _ = OnExportCadAsync(CadSessionActionIds.ExportViewTour, "png", "PNG image"), "cad.studio.render.tour"));
        render.Items.Add(sheets);
        var selection = new MenuItem { Header = "Render selection" };
        selection.Items.Add(MenuCmd("Software…", () => _ = OnRenderStillAsync("software", "selection"), "cad.studio.render.sel.software"));
        selection.Items.Add(MenuCmd("Silk…", () => _ = OnRenderStillAsync("silk", "selection"), "cad.studio.render.sel.silk"));
        selection.Items.Add(MenuCmd("Cycles…", () => _ = OnRenderStillAsync("cycles", "selection"), "cad.studio.render.sel.cycles"));
        selection.Items.Add(MenuCmd("Raylib…", () => _ = OnRenderStillAsync("raylib", "selection"), "cad.studio.render.sel.raylib"));
        selection.Items.Add(MenuCmd("Scene…", () => _ = OnRenderStillAsync("scene", "selection"), "cad.studio.render.sel.scene"));
        selection.Items.Add(MenuCmd("CPU…", () => _ = OnRenderStillAsync("cpu", "selection"), "cad.studio.render.sel.cpu"));
        selection.Items.Add(MenuCmd("Vulkan…", () => _ = OnRenderStillAsync("vulkan", "selection"), "cad.studio.render.sel.vulkan"));
        render.Items.Add(selection);
        render.Items.Add(BuildStageBackendMenu());
        return render;
    }

    private MenuItem BuildStageBackendMenu()
    {
        var stageBackend = new MenuItem { Header = "Stage presenter" };
        stageBackend.Items.Add(MenuCmd("OpenGL", () => SetSceneBackend(SceneViewportBackendKind.OpenGl), "cad.studio.render.backend.opengl"));
        stageBackend.Items.Add(MenuCmd("CPU", () => SetSceneBackend(SceneViewportBackendKind.Cpu), "cad.studio.render.backend.cpu"));
        stageBackend.Items.Add(MenuCmd("Vulkan", () => SetSceneBackend(SceneViewportBackendKind.Vulkan), "cad.studio.render.backend.vulkan"));
        stageBackend.Items.Add(MenuCmd("Raylib", () => SetSceneBackend(SceneViewportBackendKind.Raylib), "cad.studio.render.backend.raylib"));
        return stageBackend;
    }

    private Control BuildModeBar()
    {
        var toolbar = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(10, 4, 10, 4),
        };
        AgentProperties.SetId(toolbar, "cad.studio.toolbar");

        _modePlan = ModeBtn("Plan", StudioWorkspace.Draft2D, "cad.studio.ws.draft2d", "Plan");
        _modeDraft3D = ModeBtn("Draft 3D", StudioWorkspace.Draft3D, "cad.studio.ws.draft3d", "Draft 3D");
        _modeModel = ModeBtn("Model", StudioWorkspace.Model, "cad.studio.ws.model", "Model");
        _modeStage = ModeBtn("Stage", StudioWorkspace.Stage, "cad.studio.ws.stage", "Stage");
        toolbar.Children.Add(_modePlan);
        toolbar.Children.Add(_modeDraft3D);
        toolbar.Children.Add(_modeModel);
        toolbar.Children.Add(_modeStage);
        toolbar.Children.Add(Sep());
        toolbar.Children.Add(IconBtn("undo", OnUndo, "cad.studio.toolbar.undo", "Undo"));
        toolbar.Children.Add(IconBtn("redo", OnRedo, "cad.studio.toolbar.redo", "Redo"));
        toolbar.Children.Add(IconBtn("fit", FitActiveView, "cad.studio.toolbar.fit", "Fit"));
        toolbar.Children.Add(IconBtn("frame", FrameSelection, "cad.studio.toolbar.frame", "Frame selection"));
        toolbar.Children.Add(Sep());
        _toolbarIsolateSubgraphBtn = IconBtn("isolate", OnIsolateSubgraph, "cad.studio.toolbar.isolate.subgraph", "Isolate subgraph");
        _toolbarIsolateSpaceBtn = IconBtn("space", OnIsolateSpace, "cad.studio.toolbar.isolate.space", "Isolate space");
        toolbar.Children.Add(_toolbarIsolateSubgraphBtn);
        toolbar.Children.Add(_toolbarIsolateSpaceBtn);
        return toolbar;
    }

    private Border BuildWorkingSetBanner()
    {
        _workingSetLabel = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 11,
            Margin = new Thickness(8, 0, 10, 0),
            Foreground = GraphicalProfile.TextBrush,
        };
        _localSpaceCheck = new CheckBox
        {
            Content = "Local",
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 8, 0),
            IsChecked = true,
        };
        ToolTip.SetTip(_localSpaceCheck, "Local space rebases the working set. Uncheck for document coordinates.");
        AgentProperties.SetId(_localSpaceCheck, "cad.studio.isolate.local", AgentRoleNames.CheckBox);
        _localSpaceCheck.IsCheckedChanged += (_, _) =>
        {
            if (_syncingDraftUi || !_doc.InWorkingSet)
                return;
            var result = _cad.Execute(new CadCommandDto
            {
                ActionId = CadSessionActionIds.SetWorkingSpace,
                Mode = _localSpaceCheck.IsChecked == true ? "local" : "document",
            });
            if (!result.Ok)
                _feedback.FlashError(result.Message);
            else
                _feedback.Flash(result.Message);
            _bridgeDirty = true;
            RefreshTitle();
        };

        var row = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 2) };
        row.Children.Add(_workingSetLabel);
        row.Children.Add(_localSpaceCheck);
        row.Children.Add(BannerIcon("support", OnIncludeSupport, "cad.studio.banner.support", "Include support"));
        row.Children.Add(BannerIcon("commit", OnCommitWorkingSet, "cad.studio.banner.commit", "Commit working set"));
        row.Children.Add(BannerIcon("leave", OnLeaveWorkingSet, "cad.studio.banner.leave", "Leave working set"));

        var banner = new Border
        {
            Background = GraphicalProfile.AccentFillBrush,
            BorderBrush = GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = row,
            IsVisible = false,
        };
        AgentProperties.SetId(banner, "cad.studio.workingSet");
        return banner;
    }

    private Control BuildCadHost(CadEditorSurface editor)
    {
        var tools = BuildToolsColumn();
        var managers = BuildManagersColumn(editor);
        HideMeshModeStrips(editor);
        var center = new Grid();
        center.Children.Add(editor);
        return ComposeCadLayout(tools, center, managers);
    }

    private DockPanel BuildToolsColumn()
    {
        var tools = new DockPanel { Margin = new Thickness(2, 2, 2, 2), Width = 68 };
        _toolPaletteHost = tools;
        var toolsTitle = ManagerTitle("Tools");
        DockPanel.SetDock(toolsTitle, Dock.Top);
        tools.Children.Add(toolsTitle);
        tools.Children.Add(_toolPalette);
        return tools;
    }

    private Grid BuildManagersColumn(CadEditorSurface editor)
    {
        var objectsBody = new DockPanel();
        DockPanel.SetDock(editor.FeatureTimeline, Dock.Bottom);
        objectsBody.Children.Add(editor.FeatureTimeline);
        objectsBody.Children.Add(editor.SceneTree);
        var objects = BuildManagerPane("Objects", objectsBody);
        _objectsHost = objects;
        AgentProperties.SetId(editor.FeatureTimeline, "cad.studio.features");
        var attributes = BuildManagerPane("Attributes", editor.PropertyPanel);
        _attributesHost = attributes;
        var managers = new Grid { RowDefinitions = new RowDefinitions("*,*"), Width = 312 };
        _managersHost = managers;
        Grid.SetRow(objects, 0);
        Grid.SetRow(attributes, 1);
        managers.Children.Add(objects);
        managers.Children.Add(attributes);
        return managers;
    }

    private static DockPanel BuildManagerPane(string title, Control body)
    {
        var pane = new DockPanel { Margin = new Thickness(4) };
        var heading = ManagerTitle(title);
        DockPanel.SetDock(heading, Dock.Top);
        pane.Children.Add(heading);
        pane.Children.Add(body);
        return pane;
    }

    private static void HideMeshModeStrips(CadEditorSurface editor)
    {
        editor.SelectionModeBar.IsVisible = false;
        editor.ToolStrip.IsVisible = false;
    }

    private Grid ComposeCadLayout(Control tools, Control center, Control managers)
    {
        _cadLayout = new Grid { ColumnDefinitions = new ColumnDefinitions("68,*,300") };
        Grid.SetColumn(tools, 0);
        Grid.SetColumn(center, 1);
        Grid.SetColumn(managers, 2);
        _cadLayout.Children.Add(tools);
        _cadLayout.Children.Add(center);
        _cadLayout.Children.Add(managers);
        return _cadLayout;
    }

    private Control BuildDraftOptionsBar()
    {
        var tools = CreateToolPalette();
        FillToolPalette(tools);
        var options = CreateDraftOptionsRow();
        FillDraftOptionsRow(options);
        SyncDraftOptionsUi();
        StyleActiveTool();
        return new Border
        {
            Background = GraphicalProfile.SurfaceBrush,
            BorderBrush = GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = options,
        };
    }

    private StackPanel CreateToolPalette()
    {
        var tools = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Margin = new Thickness(2, 2, 2, 2),
            Spacing = 2,
        };
        AgentProperties.SetId(tools, "cad.studio.toolPalette");
        _toolPalette = new ScrollViewer
        {
            Content = tools,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        };
        return tools;
    }

    private void FillToolPalette(Panel row)
    {
        row.Children.Add(ToolIcon("select", "select", () => ExecTool("select"), "cad.studio.tool.select", "Select"));
        row.Children.Add(BuildDrawTools());
        row.Children.Add(GroupRule());
        row.Children.Add(BuildInspectTools());
        row.Children.Add(GroupRule());
        row.Children.Add(BuildDisplayTools());
        row.Children.Add(GroupRule());
        row.Children.Add(BuildViewTools());
    }

    private WrapPanel BuildDrawTools()
    {
        var draw = ToolGroup();
        AddPlanTool(draw, ToolIcon("line", "line", () => ExecTool("line"), "cad.studio.tool.line", "Line"));
        AddPlanTool(draw, ToolIcon("circle", "circle", () => ExecTool("circle"), "cad.studio.tool.circle", "Circle"));
        AddPlanTool(draw, ToolIcon("rect", "rect", () => ExecTool("rect"), "cad.studio.tool.rect", "Rectangle"));
        AddPlanTool(draw, ToolIcon("wall", "wall", () => ExecTool("wall"), "cad.studio.tool.wall", "Wall"));
        AddPlanTool(draw, ToolIcon("dimension", "dimension", () => ExecTool("dimension"), "cad.studio.tool.dimension", "Dimension"));
        AddDraft3dTool(draw, IconBtn("box", () => ExecPrompt("Box(1,1,1)"), "cad.studio.tool.box", "Box"));
        AddDraft3dTool(draw, IconBtn("extrude", () => ExecPrompt("Extrude(2.4)"), "cad.studio.tool.extrude", "Extrude"));
        AddDraft3dTool(draw, IconBtn("sketch", () => ExecCad(CadSessionActionIds.AddSketch), "cad.studio.tool.sketch", "Sketch"));
        AddDraft3dTool(draw, IconBtn("cut", () => _ = ExecFeatureAsync(CadSessionActionIds.ExtrudeCut, "Cut depth (m)", 0.1f, "height"), "cad.studio.tool.cut", "Cut"));
        AddDraft3dTool(draw, IconBtn("hole", () => _ = ExecFeatureAsync(CadSessionActionIds.Hole, "Hole diameter (m)", 0.02f, "diameter"), "cad.studio.tool.hole", "Hole"));
        AddDraft3dTool(draw, IconBtn("fillet", () => _ = ExecFeatureAsync(CadSessionActionIds.Fillet, "Fillet radius (m)", 0.01f, "radius"), "cad.studio.tool.fillet", "Fillet"));
        AddDraft3dTool(draw, IconBtn("sweep", () => ExecCad(CadSessionActionIds.Sweep), "cad.studio.tool.sweep", "Sweep"));
        AddDraft3dTool(draw, IconBtn("loft", () => ExecCad(CadSessionActionIds.Loft), "cad.studio.tool.loft", "Loft"));
        AddDraft3dTool(draw, IconBtn("shell", () => _ = ExecFeatureAsync(CadSessionActionIds.Shell, "Shell thickness (m)", 0.01f, "distance"), "cad.studio.tool.shell", "Shell"));
        return draw;
    }

    private WrapPanel BuildInspectTools()
    {
        var inspect = ToolGroup();
        AddDraft3dTool(inspect, IconBtn("measure", OnMeasure, "cad.studio.tool.measure", "Measure"));
        AddDraft3dTool(inspect, MoreDraft3dTools());
        return inspect;
    }

    private WrapPanel BuildDisplayTools()
    {
        var display = ToolGroup();
        AddDraft3dTool(display, IconBtn("wire", () => SetDisplayMode(CadDraftDisplayMode.Wire), "cad.studio.toolbar.wire", "Wireframe"));
        AddDraft3dTool(display, IconBtn("hidden", () => SetDisplayMode(CadDraftDisplayMode.Hidden), "cad.studio.toolbar.hidden", "Hidden line"));
        AddDraft3dTool(display, IconBtn("shade", () => SetDisplayMode(CadDraftDisplayMode.Shaded), "cad.studio.toolbar.shade", "Shaded"));
        return display;
    }

    private WrapPanel BuildViewTools()
    {
        var views = ToolGroup();
        AddDraft3dTool(views, IconBtn("top", () => SetStandardView(CadStandardView.Top), "cad.studio.toolbar.top", "Top"));
        AddDraft3dTool(views, IconBtn("front", () => SetStandardView(CadStandardView.Front), "cad.studio.toolbar.front", "Front"));
        AddDraft3dTool(views, IconBtn("right", () => SetStandardView(CadStandardView.Right), "cad.studio.toolbar.right", "Right"));
        AddDraft3dTool(views, IconBtn("iso", () => SetStandardView(CadStandardView.Iso), "cad.studio.toolbar.iso", "Iso"));
        return views;
    }

    private StackPanel CreateDraftOptionsRow()
    {
        var options = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(8, 0, 8, 4),
            Spacing = 4,
        };
        AgentProperties.SetId(options, "cad.studio.draftBar");
        return options;
    }

    private void FillDraftOptionsRow(Panel row)
    {
        AddUnitControls(row);
        AddSnapControls(row);
        AddGridControls(row);
        AddContinuousControl(row);
        AddLevelControls(row);
        AddIsolateLevelControl(row);
        AddAxisLockControls(row);
    }

    private void AddUnitControls(Panel row)
    {
        row.Children.Add(SectionLabel("Units"));
        _unitCombo = new ComboBox
        {
            Width = 96,
            VerticalAlignment = VerticalAlignment.Center,
            ItemsSource = new[]
            {
                new UnitChoice(CadUnits.Meter, "Meters (m)"),
                new UnitChoice(CadUnits.Centimeter, "Centimeters (cm)"),
                new UnitChoice(CadUnits.Millimeter, "Millimeters (mm)"),
                new UnitChoice(CadUnits.Inch, "Inches (in)"),
            },
        };
        AgentProperties.SetId(_unitCombo, "cad.studio.units", AgentRoleNames.ComboBox);
        _unitCombo.SelectionChanged += OnUnitChanged;
        row.Children.Add(_unitCombo);
        row.Children.Add(Sep());
    }

    private void OnUnitChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingDraftUi || _unitCombo.SelectedItem is not UnitChoice choice)
            return;
        _settings.Settings.DisplayUnit = choice.Id;
        InvalidateDraftViews();
        RefreshTitle();
    }

    private void AddSnapControls(Panel row)
    {
        row.Children.Add(SectionLabel("Snap"));
        _snapCheck = new CheckBox
        {
            Content = "Snap to grid",
            IsChecked = _settings.Settings.SnapToGrid,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 8, 0),
        };
        AgentProperties.SetId(_snapCheck, "cad.studio.snap", AgentRoleNames.CheckBox);
        _snapCheck.IsCheckedChanged += OnSnapChanged;
        row.Children.Add(_snapCheck);
    }

    private void OnSnapChanged(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_syncingDraftUi)
            return;
        _cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetSnap,
            Snap = _snapCheck.IsChecked == true,
        });
        InvalidateDraftViews();
    }

    private void AddGridControls(Panel row)
    {
        row.Children.Add(SectionLabel("Grid"));
        _gridCombo = new ComboBox
        {
            Width = 96,
            VerticalAlignment = VerticalAlignment.Center,
            ItemsSource = new[]
            {
                new GridChoice(0.1f, "0.1 m"),
                new GridChoice(0.25f, "0.25 m"),
                new GridChoice(0.5f, "0.5 m"),
                new GridChoice(1f, "1 m"),
                new GridChoice(2f, "2 m"),
            },
        };
        AgentProperties.SetId(_gridCombo, "cad.studio.grid", AgentRoleNames.ComboBox);
        _gridCombo.SelectionChanged += OnGridChanged;
        row.Children.Add(_gridCombo);
        row.Children.Add(Sep());
    }

    private void OnGridChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingDraftUi || _gridCombo.SelectedItem is not GridChoice g)
            return;
        _cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetGrid,
            GridStep = g.Step,
        });
        InvalidateDraftViews();
    }

    private void AddContinuousControl(Panel row)
    {
        _continuousCheck = new CheckBox
        {
            Content = "Continuous",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 8, 0),
        };
        _planTools.Add(_continuousCheck);
        _planOptions.Add(_continuousCheck);
        ToolTip.SetTip(_continuousCheck, "Line: chain from the last endpoint (Esc ends)");
        AgentProperties.SetId(_continuousCheck, "cad.studio.continuous", AgentRoleNames.CheckBox);
        _continuousCheck.IsCheckedChanged += OnContinuousChanged;
        row.Children.Add(_continuousCheck);
    }

    private void OnContinuousChanged(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_syncingDraftUi)
            return;
        _tools.ContinuousLine = _continuousCheck.IsChecked == true;
        _settings.Settings.ContinuousLine = _tools.ContinuousLine;
        _settings.Save();
        _commandBar.PromptLabel = _tools.PromptHint;
        _commandBar.Placeholder = _tools.PromptHint;
    }

    private void AddLevelControls(Panel row)
    {
        var levelLabel = SectionLabel("Level");
        _planOptions.Add(levelLabel);
        row.Children.Add(levelLabel);
        _elevationBox = new NumericUpDown
        {
            Width = 112,
            Minimum = -1000,
            Maximum = 1000,
            Increment = 0.5m,
            FormatString = "0.##",
            VerticalAlignment = VerticalAlignment.Center,
        };
        AgentProperties.SetId(_elevationBox, "cad.studio.elevation", AgentRoleNames.TextBox);
        ToolTip.SetTip(_elevationBox, "Drawing plane elevation (world Y)");
        _elevationBox.ValueChanged += OnElevationChanged;
        row.Children.Add(_elevationBox);
        _planOptions.Add(_elevationBox);
        var up = Btn("+1", () => NudgeElevation(1f), "cad.studio.elevation.up", "Next level / +1 m");
        var down = Btn("−1", () => NudgeElevation(-1f), "cad.studio.elevation.down", "Previous level / −1 m");
        var zero = Btn("0", () => SetElevation(0f), "cad.studio.elevation.zero");
        _planOptions.Add(up);
        _planOptions.Add(down);
        _planOptions.Add(zero);
        row.Children.Add(up);
        row.Children.Add(down);
        row.Children.Add(zero);
    }

    private void OnElevationChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        if (_syncingDraftUi || e.NewValue is null)
            return;
        _settings.Settings.DrawElevation = (float)e.NewValue.Value;
        InvalidateDraftViews();
        RefreshTitle();
    }

    private void AddIsolateLevelControl(Panel row)
    {
        _isolateCheck = new CheckBox
        {
            Content = "Isolate level",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 8, 0),
        };
        ToolTip.SetTip(_isolateCheck, "Plan view: hide entities away from the current level. Draft 3D always shows the model.");
        AgentProperties.SetId(_isolateCheck, "cad.studio.isolate", AgentRoleNames.CheckBox);
        _isolateCheck.IsCheckedChanged += OnIsolateLevelChanged;
        row.Children.Add(_isolateCheck);
        _planOptions.Add(_isolateCheck);
        row.Children.Add(Sep());
    }

    private void OnIsolateLevelChanged(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_syncingDraftUi)
            return;
        _settings.Settings.IsolateLevel = _isolateCheck.IsChecked == true;
        InvalidateDraftViews();
        RefreshTitle();
    }

    private void AddAxisLockControls(Panel row)
    {
        row.Children.Add(SectionLabel("Axis lock"));
        _lockNone = AxisLockBtn("Free", "none", "cad.studio.axis.none");
        _lockX = AxisLockBtn("X", "x", "cad.studio.axis.x");
        _lockY = AxisLockBtn("Y", "y", "cad.studio.axis.y");
        _lockZ = AxisLockBtn("Z", "z", "cad.studio.axis.z");
        row.Children.Add(_lockNone);
        row.Children.Add(_lockX);
        row.Children.Add(_lockY);
        row.Children.Add(_lockZ);
    }

    private static TextBlock ManagerTitle(string text) => new()
    {
        Text = text,
        FontWeight = FontWeight.Medium,
        FontSize = 11,
        Margin = new Thickness(4, 4, 4, 2),
        Foreground = GraphicalProfile.MutedBrush,
    };

    private Button AxisLockBtn(string label, string axis, string agentId)
    {
        var b = CompactBtn(label, () =>
        {
            _cad.Execute(new CadCommandDto
            {
                ActionId = CadSessionActionIds.SetAxisLock,
                Kind = axis,
            });
            SyncDraftOptionsUi();
            InvalidateDraftViews();
        }, agentId, $"Lock move to {axis} axis");
        return b;
    }

    private void SyncDraftOptionsUi()
    {
        if (_snapCheck is null
            || _gridCombo is null
            || _unitCombo is null
            || _continuousCheck is null
            || _elevationBox is null
            || _isolateCheck is null)
            return;

        _syncingDraftUi = true;
        try
        {
            if (_unitCombo.ItemsSource is IEnumerable<UnitChoice> units)
            {
                _unitCombo.SelectedItem = units.FirstOrDefault(
                    unit => string.Equals(
                        unit.Id,
                        _settings.Settings.DisplayUnit,
                        StringComparison.OrdinalIgnoreCase))
                    ?? units.FirstOrDefault();
            }

            _snapCheck.IsChecked = _settings.Settings.SnapToGrid;
            _continuousCheck.IsChecked = _settings.Settings.ContinuousLine;
            _tools.ContinuousLine = _settings.Settings.ContinuousLine;
            _elevationBox.Value = (decimal)_settings.Settings.DrawElevation;
            _isolateCheck.IsChecked = _settings.Settings.IsolateLevel;
            var step = _settings.Settings.GridStep;
            if (_gridCombo.ItemsSource is IEnumerable<GridChoice> choices)
            {
                GridChoice? match = null;
                foreach (var c in choices)
                {
                    if (System.Math.Abs(c.Step - step) < 1e-4f)
                    {
                        match = c;
                        break;
                    }
                }

                if (match is not null)
                    _gridCombo.SelectedItem = match;
                else if (_gridCombo.SelectedItem is null)
                    _gridCombo.SelectedIndex = 2;
            }

            var axis = _settings.Settings.AxisLock.Trim().ToLowerInvariant();
            StyleAxis(_lockNone, axis is "none" or "");
            StyleAxis(_lockX, axis == "x");
            StyleAxis(_lockY, axis == "y");
            StyleAxis(_lockZ, axis == "z");
        }
        finally
        {
            _syncingDraftUi = false;
        }
    }

    private static void StyleAxis(Button b, bool on)
    {
        b.FontWeight = on ? FontWeight.Bold : FontWeight.Normal;
        b.Background = on ? GraphicalProfile.AccentFillBrush : GraphicalProfile.RaisedBrush;
        b.Foreground = on ? GraphicalProfile.OnAccentFillBrush : GraphicalProfile.TextBrush;
    }

    private void InvalidateDraftViews()
    {
        if (_cadEditor is null)
            return;
        _cadEditor.DraftViewport.InvalidateVisual();
        _cadEditor.Draft3DViewport.InvalidateVisual();
    }

    private void ExecTool(string tool) =>
        _cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.SetTool, Tool = tool });

    private void ExecCadPose(string pose)
    {
        var result = _cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.PoseMannequin,
            Mode = pose,
            Properties = new Dictionary<string, string> { ["pose"] = pose },
        });
        if (!result.Ok)
            _feedback.FlashError(result.Message);
        else
        {
            _feedback.SetStatus($"OK — pose {pose}");
            InvalidateDraftViews();
        }
    }

    private async Task ExecFeatureAsync(string actionId, string title, float fallback, string property)
    {
        var value = await AskNumberAsync(title, fallback);
        if (value is null)
            return;
        if (property == "height")
            ExecCad(actionId, height: value);
        else if (property == "diameter")
            ExecCad(actionId, diameter: value);
        else if (property == "radius")
            ExecCad(actionId, radius: value);
        else
            ExecCad(actionId, distance: value);
    }

    private void ExecBoolean(string operation)
    {
        var result = _cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.Boolean,
            Operation = operation,
        });
        if (!result.Ok)
            _feedback.FlashError(result.Message);
        else
        {
            _feedback.SetStatus($"OK — boolean {operation}");
            InvalidateDraftViews();
        }
    }

    private void OnMeasure()
    {
        var result = _cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.Measure });
        if (!result.Ok)
            _feedback.FlashError(result.Message);
        else
            _feedback.Flash(result.Message);
    }

    private void SetDisplayMode(CadDraftDisplayMode mode)
    {
        if (_workspace != StudioWorkspace.Draft3D)
            SetStudioWorkspace(StudioWorkspace.Draft3D);
        var result = _cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetDisplayMode,
            Kind = CadDraftDisplayModeParser.ToStorage(mode),
        });
        if (!result.Ok)
            _feedback.FlashError(result.Message);
        else
            _feedback.SetStatus(DraftStatusLine());
        InvalidateDraftViews();
    }

    private async Task OnImportDxfAsync()
    {
        if (_workspace == StudioWorkspace.Ship)
        {
            _feedback.FlashError("DXF import is available in generic CAD modes.");
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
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

        var result = _cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.ImportDxf,
            Path = path,
        });
        if (!result.Ok)
            _feedback.FlashError(result.Message);
        else
        {
            _bridgeDirty = true;
            _feedback.Flash(result.Message);
            InvalidateDraftViews();
            RefreshTitle();
        }
    }

    private async Task OnImportMeshAsync(string actionId, string extension, string label)
    {
        if (_workspace == StudioWorkspace.Ship)
        {
            _feedback.FlashError($"{label} import is available in generic CAD modes.");
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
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

        var result = _cad.Execute(new CadCommandDto
        {
            ActionId = actionId,
            Path = path,
        });
        if (!result.Ok)
            _feedback.FlashError(result.Message);
        else
        {
            _bridgeDirty = true;
            _feedback.Flash(result.Message);
            InvalidateDraftViews();
            RefreshTitle();
        }
    }

    private async Task OnExportCadAsync(string actionId, string extension, string label, string? view = null)
    {
        if (_workspace == StudioWorkspace.Ship)
        {
            _feedback.FlashError($"{label} export is available in generic CAD modes.");
            return;
        }

        var stem = Path.GetFileNameWithoutExtension(_doc.DocumentPath);
        if (string.IsNullOrWhiteSpace(stem))
            stem = "cad-document";
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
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

        var result = _cad.Execute(new CadCommandDto
        {
            ActionId = actionId,
            Path = path,
            Kind = view,
        });
        if (result.Ok)
            _feedback.Flash(result.Message);
        else
            _feedback.FlashError(result.Message);
    }

    private async Task OnExportCyclesAsync()
    {
        await OnRenderStillAsync("cycles", "document");
    }

    private async Task OnRenderStillAsync(string? engine = null, string? target = null)
    {
        if (_workspace == StudioWorkspace.Ship)
        {
            _feedback.FlashError("Rendering is available in generic CAD modes.");
            return;
        }

        var choice = await ResolveRenderChoiceAsync(engine, target);
        if (choice is null)
            return;
        if (!HasRenderSelection(choice.Value.Target))
            return;

        var path = await PickRenderPathAsync(choice.Value.Engine, choice.Value.Target);
        if (string.IsNullOrWhiteSpace(path))
            return;
        ExecuteRenderStill(choice.Value.Engine, choice.Value.Target, path);
    }

    private async Task<(string Engine, string Target)?> ResolveRenderChoiceAsync(string? engine, string? target)
    {
        engine ??= "software";
        target ??= _doc.SelectedIds.Count > 0 || _doc.SelectedId is not null ? "selection" : "document";
        if (engine != "ask" && target != "ask")
            return (engine, target);
        return await AskRenderAsync(engine == "ask" ? "software" : engine, target);
    }

    private bool HasRenderSelection(string target)
    {
        if (target != "selection" || _doc.SelectedIds.Count > 0 || _doc.SelectedId is not null)
            return true;
        _feedback.FlashError("Select one or more objects to render.");
        return false;
    }

    private async Task<string?> PickRenderPathAsync(string engine, string target)
    {
        if (engine is "cycles")
            return await PickCyclesFolderAsync(target);
        return await PickRenderPngPathAsync(engine);
    }

    private async Task<string?> PickCyclesFolderAsync(string target)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = target == "selection" ? "Render selection Cycles stills" : "Export Cycles stills",
            AllowMultiple = false,
        });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    private async Task<string?> PickRenderPngPathAsync(string engine)
    {
        var stem = Path.GetFileNameWithoutExtension(_doc.DocumentPath);
        if (string.IsNullOrWhiteSpace(stem))
            stem = "cad-document";
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = $"Render {engine}",
            SuggestedFileName = $"{stem}-{engine}.png",
            DefaultExtension = "png",
            FileTypeChoices = [new FilePickerFileType("PNG image") { Patterns = ["*.png"] }],
        });
        return file?.TryGetLocalPath();
    }

    private void ExecuteRenderStill(string engine, string target, string path)
    {
        _feedback.SetStatus($"Rendering {engine}…");
        var result = _cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.RenderStill,
            Path = path,
            Kind = engine,
            Realization = target,
            Mode = "iso",
        });
        if (result.Ok)
            _feedback.Flash(result.Message);
        else
            _feedback.FlashError(result.Message);
    }

    private CadCommandResultDto RenderStillFromHost(CadCommandDto command)
    {
        var engine = (command.Kind ?? "scene").Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(command.Path))
            return RenderStillFailure("path required.", "badPath");

        try
        {
            if (engine is "raylib" or "model")
                return RenderRaylibStill(command);
            return RenderSceneStill(command, engine);
        }
        catch (Exception ex)
        {
            return RenderStillFailure(ex.Message, "render");
        }
    }

    private CadCommandResultDto RenderRaylibStill(CadCommandDto command)
    {
        var previousStudio = _workspace;
        try
        {
            PrepareRaylibStill();
            using var hidden = HideUnselectedForRender(command);
            _cadEditor.ModelRenderer.Fit();
            WaitForUiTask(Task.Delay(120).ContinueWith(_ => true));
            var result = _cad.Execute(new CadCommandDto
            {
                ActionId = CadSessionActionIds.ExportModelPng,
                Path = command.Path,
            });
            return new CadCommandResultDto
            {
                Ok = result.Ok,
                ActionId = CadSessionActionIds.RenderStill,
                Message = result.Message,
                ErrorCode = result.ErrorCode,
                Paths = result.Paths,
            };
        }
        finally
        {
            SetStudioWorkspace(previousStudio);
        }
    }

    private void PrepareRaylibStill()
    {
        if (_scenePresenting)
        {
            _sceneEditor.StopPresenting();
            _scenePresenting = false;
        }

        _cadHost.IsVisible = true;
        _sceneHost.IsVisible = false;
        _cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetWorkspace,
            Workspace = CadWorkspaceMapping.ToStorage(CadWorkspace.Preview),
        });
        WaitForUiTask(Task.Delay(160).ContinueWith(_ => true));
    }

    private CadCommandResultDto RenderSceneStill(CadCommandDto command, string engine)
    {
        var previousBackend = _sceneBackend;
        try
        {
            SetSceneBackend(SceneBackendForEngine(engine));
            BridgeSelectionToScene(command);
            SetStudioWorkspace(StudioWorkspace.Stage);
            _sceneEditor.Viewport.Fit();
            _sceneEditor.Viewport.RequestPresent();
            WaitForUiTask(Task.Delay(160).ContinueWith(_ => true));
            return CaptureSceneStill(command, engine);
        }
        finally
        {
            RestoreSceneStill(previousBackend);
        }
    }

    private CadCommandResultDto CaptureSceneStill(CadCommandDto command, string engine)
    {
        var viewportError = _sceneEditor.Viewport.LastError;
        if (!string.IsNullOrWhiteSpace(viewportError))
            return RenderStillFailure(viewportError, "backend");

        var ok = engine is "scene" or "opengl"
            ? WaitForUiTask(SceneRenderActions.SaveRenderPngToAsync(_sceneEditor, _scene, command.Path!))
            : WaitForUiTask(SceneViewportExporter.ExportViewportPngAsync(_sceneEditor.Viewport, command.Path!));
        return new CadCommandResultDto
        {
            Ok = ok,
            ActionId = CadSessionActionIds.RenderStill,
            Message = ok ? command.Path! : "Scene still failed.",
            ErrorCode = ok ? null : "exportFailed",
            Paths = ok ? [command.Path!] : null,
        };
    }

    private void RestoreSceneStill(SceneViewportBackendKind previousBackend)
    {
        if (_sceneBackend != previousBackend)
            SetSceneBackend(previousBackend);
        _bridgeDirty = true;
        if (IsSceneWorkspace(_workspace))
            EnsureSceneFromCad(force: true);
    }

    private static SceneViewportBackendKind SceneBackendForEngine(string engine) =>
        engine switch
        {
            "cpu" => SceneViewportBackendKind.Cpu,
            "vulkan" => SceneViewportBackendKind.Vulkan,
            "scene-raylib" => SceneViewportBackendKind.Raylib,
            _ => SceneViewportBackendKind.OpenGl,
        };

    private static CadCommandResultDto RenderStillFailure(string message, string errorCode) =>
        new()
        {
            Ok = false,
            ActionId = CadSessionActionIds.RenderStill,
            Message = message,
            ErrorCode = errorCode,
        };

    private void BridgeSelectionToScene(CadCommandDto command)
    {
        IReadOnlyCollection<Guid>? solidIds = null;
        try
        {
            solidIds = CadExchangeActions.ResolveSolidIds(_doc, command, defaultToSelection: true);
        }
        catch (InvalidOperationException)
        {
            solidIds = null;
        }

        var scene = CadSceneBridge.ToSceneDocument(_doc.Document, new CadSceneBridgeOptions
        {
            EnsureStudioLights = true,
            SolidIds = solidIds,
        });
        _scene.ReplaceDocument(scene);
        _bridgeDirty = false;
    }

    private IDisposable HideUnselectedForRender(CadCommandDto command)
    {
        IReadOnlyCollection<Guid>? solidIds = null;
        try
        {
            solidIds = CadExchangeActions.ResolveSolidIds(_doc, command, defaultToSelection: true);
        }
        catch (InvalidOperationException)
        {
            solidIds = null;
        }

        if (solidIds is null)
            return new RestoreVisibility([]);

        var roots = CadRenderSelection.RemainingRoots(_doc.Document, solidIds).ToHashSet();
        var changed = new List<(CadEntity Entity, bool Visible)>();
        foreach (var entity in _doc.Document.Entities)
        {
            if (roots.Contains(entity.Id) || !entity.Visible)
                continue;
            changed.Add((entity, entity.Visible));
            entity.Visible = false;
        }

        _doc.Notify();
        return new RestoreVisibility(changed, _doc);
    }

    private void ReplaceSceneHost()
    {
        if (_scenePresenting)
        {
            _sceneEditor.StopPresenting();
            _scenePresenting = false;
        }

        var next = BuildSceneHost(_sceneEditor);
        var index = _host.Children.IndexOf(_sceneHost);
        _host.Children.Remove(_sceneHost);
        _sceneHost = next;
        _sceneHost.IsVisible = IsSceneWorkspace(_workspace);
        _host.Children.Insert(index < 0 ? 1 : index, _sceneHost);
    }

    private static void Detach(Control control)
    {
        if (control.Parent is Panel panel)
        {
            panel.Children.Remove(control);
            return;
        }

        if (control.Parent is Decorator decorator)
        {
            decorator.Child = null;
            return;
        }

        if (control.Parent is ContentControl content)
            content.Content = null;
    }

    private void OnSliceTop()
    {
        var result = _cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.SetSliceTop });
        if (!result.Ok)
            _feedback.FlashError(result.Message);
        else
            _feedback.SetStatus(result.Message);
        SetStudioWorkspace(StudioWorkspace.Draft3D);
        _cadEditor.Draft3DViewport.SetOrbit(0.72f, 0.92f);
        _cadEditor.Draft3DViewport.Fit();
    }

    private void OnClearSlice()
    {
        var result = _cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetSliceTop,
            Mode = "off",
        });
        if (!result.Ok)
            _feedback.FlashError(result.Message);
        else
            _feedback.SetStatus(result.Message);
    }

    private async void OnRenderCurrentView()
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Novolis",
            "CAD Studio",
            "renders");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"view-{DateTime.Now:yyyyMMdd-HHmmss}.png");
        if (_workspace == StudioWorkspace.Stage && _stagePage is not null)
        {
            var written = await _stagePage.RenderCurrentViewTo(path);
            if (File.Exists(path))
            {
                ShowRenderPreview(path);
                _feedback.SetStatus($"Rendered {path}");
            }
            else
                _feedback.FlashError(written);
            return;
        }

        if (_workspace != StudioWorkspace.Draft3D)
            SetStudioWorkspace(StudioWorkspace.Draft3D);

        var result = _cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.RenderCurrentView,
            Path = path,
        });
        if (!result.Ok)
        {
            _feedback.FlashError(result.Message);
            return;
        }

        ShowRenderPreview(path);
        _feedback.SetStatus($"Rendered {path}");
    }

    private void ShowRenderPreview(string path)
    {
        var image = new Image
        {
            Source = new Avalonia.Media.Imaging.Bitmap(path),
            Stretch = Avalonia.Media.Stretch.Uniform,
        };
        var save = new Button
        {
            Content = "Save As…",
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
            Margin = new Thickness(8),
        };
        AgentProperties.SetId(save, "cad.studio.render.saveAs");
        var close = new Button
        {
            Content = "Close",
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
            Margin = new Thickness(8),
        };
        AgentProperties.SetId(close, "cad.studio.render.close");
        var status = new TextBlock
        {
            Text = path,
            Margin = new Thickness(8, 8, 8, 0),
            TextWrapping = TextWrapping.Wrap,
        };
        var bar = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(save, Dock.Right);
        DockPanel.SetDock(close, Dock.Right);
        bar.Children.Add(save);
        bar.Children.Add(close);
        bar.Children.Add(status);
        var layout = new DockPanel();
        DockPanel.SetDock(bar, Dock.Bottom);
        layout.Children.Add(bar);
        layout.Children.Add(image);
        var window = new Window
        {
            Title = "Current view",
            Width = 960,
            Height = 680,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = layout,
            Background = GraphicalProfile.BackgroundBrush,
        };
        save.Click += async (_, _) =>
        {
            var saved = await SaveRenderCopyAsync(path);
            if (saved is not null)
                status.Text = saved;
        };
        close.Click += (_, _) => window.Close();
        window.Show(this);
    }

    private async Task OnSaveCurrentViewAsync()
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Novolis",
            "CAD Studio",
            "renders");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"view-{DateTime.Now:yyyyMMdd-HHmmss}.png");
        if (_workspace == StudioWorkspace.Stage && _stagePage is not null)
        {
            var written = await _stagePage.RenderCurrentViewTo(path);
            if (!File.Exists(path))
            {
                _feedback.FlashError(written);
                return;
            }
        }
        else
        {
            if (_workspace != StudioWorkspace.Draft3D)
                SetStudioWorkspace(StudioWorkspace.Draft3D);
            var result = _cad.Execute(new CadCommandDto
            {
                ActionId = CadSessionActionIds.RenderCurrentView,
                Path = path,
            });
            if (!result.Ok)
            {
                _feedback.FlashError(result.Message);
                return;
            }
        }

        var saved = await SaveRenderCopyAsync(path);
        if (saved is not null)
        {
            ShowRenderPreview(saved);
            _feedback.SetStatus($"Saved {saved}");
        }
    }

    private async Task<string?> SaveRenderCopyAsync(string sourcePath)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save render",
            SuggestedFileName = Path.GetFileName(sourcePath),
            FileTypeChoices =
            [
                new FilePickerFileType("PNG image") { Patterns = ["*.png"] },
            ],
        });
        var dest = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(dest))
            return null;
        File.Copy(sourcePath, dest, overwrite: true);
        return dest;
    }

    private async Task OnInsertUnitAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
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
            _doc.InsertUnit(path, name, 0f, 0f, 0f);
            _feedback.SetStatus($"Inserted {name}");
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or InvalidDataException)
        {
            _feedback.FlashError(ex.Message);
        }
    }

    private void SetSceneBackend(SceneViewportBackendKind backend)
    {
        if (_sceneBackend == backend)
            return;
        if (_scenePresenting)
        {
            _sceneEditor.StopPresenting();
            _scenePresenting = false;
        }

        _sceneBackend = backend;
        _sceneEditor = new SceneEditorSurface(_scene, composeDefaultLayout: false, _sceneBackend);
        var next = BuildSceneHost(_sceneEditor);
        var index = _host.Children.IndexOf(_sceneHost);
        _host.Children.Remove(_sceneHost);
        _sceneHost = next;
        _sceneHost.IsVisible = IsSceneWorkspace(_workspace);
        _host.Children.Insert(index < 0 ? 1 : index, _sceneHost);
        if (IsSceneWorkspace(_workspace))
        {
            _sceneEditor.StartPresenting();
            _scenePresenting = true;
            _sceneEditor.SetShadedPreview(true);
        }

        _feedback.SetStatus($"Stage presenter {backend}.");
    }

    private void AssignMaterial(string name)
    {
        var result = _cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetMaterial,
            Kind = name,
        });
        if (!result.Ok)
            _feedback.FlashError(result.Message);
        else
            _feedback.SetStatus($"Material {name}.");
    }

    private async Task OnMaterialLibraryAsync()
    {
        var listed = _cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.ListMaterials });
        var names = listed.Paths ?? [];
        string? chosen = null;
        var dialog = new Window
        {
            Title = "Material library",
            Width = 420,
            Height = 520,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = GraphicalProfile.BackgroundBrush,
        };
        var list = new ListBox
        {
            Margin = new Thickness(0, 0, 0, 12),
        };
        foreach (var name in names)
        {
            list.Items.Add(new ListBoxItem
            {
                Tag = name,
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        new CadMaterialSphere
                        {
                            Width = 36,
                            Height = 36,
                            Material = CadMaterialSphere.Resolve(_doc.Document, name),
                        },
                        new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center },
                    },
                },
            });
        }
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
        };
        var ok = new Button { Content = "Assign", Padding = new Thickness(12, 4) };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(12, 4) };
        ok.Click += (_, _) =>
        {
            chosen = list.SelectedItem is ListBoxItem { Tag: string tagged }
                ? tagged
                : list.SelectedItem?.ToString();
            dialog.Close();
        };
        cancel.Click += (_, _) => dialog.Close();
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        dialog.Content = new DockPanel
        {
            Margin = new Thickness(16),
            Children =
            {
                buttons,
                list,
            },
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        await dialog.ShowDialog(this);
        if (!string.IsNullOrWhiteSpace(chosen))
            AssignMaterial(chosen);
    }

    private async Task<(string Engine, string Target)?> AskRenderAsync(string engine, string target)
    {
        (string Engine, string Target)? result = null;
        var dialog = new Window
        {
            Title = "Render",
            Width = 380,
            Height = 240,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Background = GraphicalProfile.BackgroundBrush,
        };
        var engineBox = new ComboBox
        {
            ItemsSource = new[] { "software", "silk", "cycles", "raylib", "scene", "cpu", "vulkan" },
            SelectedItem = engine,
            Margin = new Thickness(0, 0, 0, 8),
        };
        var targetBox = new ComboBox
        {
            ItemsSource = new[] { "selection", "document" },
            SelectedItem = target is "selection" or "document" ? target : "selection",
            Margin = new Thickness(0, 0, 0, 12),
        };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
        };
        var ok = new Button { Content = "Render", Padding = new Thickness(12, 4) };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(12, 4) };
        ok.Click += (_, _) =>
        {
            result = (engineBox.SelectedItem?.ToString() ?? "software", targetBox.SelectedItem?.ToString() ?? "selection");
            dialog.Close();
        };
        cancel.Click += (_, _) => dialog.Close();
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        dialog.Content = new DockPanel
        {
            Margin = new Thickness(16),
            Children =
            {
                buttons,
                targetBox,
                new TextBlock { Text = "Target", Margin = new Thickness(0, 0, 0, 4), Foreground = GraphicalProfile.TextBrush },
                engineBox,
                new TextBlock { Text = "Engine", Margin = new Thickness(0, 0, 0, 4), Foreground = GraphicalProfile.TextBrush },
            },
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        DockPanel.SetDock(targetBox, Dock.Bottom);
        await dialog.ShowDialog(this);
        return result;
    }

    private static T WaitForUiTask<T>(Task<T> task)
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

    private async Task<float?> AskNumberAsync(string title, float fallback)
    {
        float? result = null;
        var dialog = new Window
        {
            Title = title,
            Width = 360,
            Height = 160,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Background = GraphicalProfile.BackgroundBrush,
        };
        var box = new TextBox
        {
            Text = fallback.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Margin = new Thickness(0, 0, 0, 12),
        };
        AgentProperties.SetId(box, "cad.studio.dialog.number");
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
        };
        var ok = new Button { Content = "OK", Padding = new Thickness(12, 4) };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(12, 4) };
        AgentProperties.SetId(ok, "cad.studio.dialog.ok");
        AgentProperties.SetId(cancel, "cad.studio.dialog.cancel");
        ok.Click += (_, _) =>
        {
            if (float.TryParse(box.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed)
                && parsed > 0f)
                result = parsed;
            dialog.Close();
        };
        cancel.Click += (_, _) => dialog.Close();
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        dialog.Content = new DockPanel
        {
            Margin = new Thickness(16),
            Children =
            {
                buttons,
                box,
                new TextBlock
                {
                    Text = title,
                    Margin = new Thickness(0, 0, 0, 8),
                    Foreground = GraphicalProfile.TextBrush,
                },
            },
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        DockPanel.SetDock(box, Dock.Bottom);
        await dialog.ShowDialog(this);
        return result;
    }

    private void ExecCad(string actionId, float? height = null, float? diameter = null, float? radius = null, float? distance = null)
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
        var result = _cad.Execute(new CadCommandDto { ActionId = actionId, Properties = props });
        if (!result.Ok)
            _feedback.FlashError(result.Message);
        else
        {
            _feedback.SetStatus($"OK — {actionId}");
            InvalidateDraftViews();
        }
    }

    private void ExecPrompt(string prompt)
    {
        var result = _cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.RunCommand,
            Prompt = prompt,
        });
        if (!result.Ok)
            _feedback.FlashError(result.Message);
        else
        {
            _feedback.SetStatus($"OK — {prompt}");
            InvalidateDraftViews();
        }
    }

    private async Task OnSaveAsAsync()
    {
        if (_workspace == StudioWorkspace.Ship)
        {
            await OnSaveShipAsAsync();
            return;
        }

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save CADJSON As",
            SuggestedFileName = Path.GetFileName(_doc.DocumentPath),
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
            _doc.SaveTo(path);
            _settings.Save();
            _feedback.Flash($"Saved {Path.GetFileName(path)}");
        }
        catch (Exception ex)
        {
            _feedback.FlashError($"Save As failed: {ex.Message}");
        }
    }

    private async Task OnExportPhysAsync()
    {
        if (_workspace == StudioWorkspace.Ship)
        {
            _feedback.FlashError("CAD Phys export is available in generic CAD modes.");
            return;
        }

        var suggested = Path.ChangeExtension(
                            Path.GetFileName(_doc.DocumentPath),
                            ".cadphys.json")
                        ?? "cad-document.cadphys.json";
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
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

        var result = _cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.ExportPhys,
            Path = path,
        });
        if (result.Ok)
            _feedback.Flash(result.Message);
        else
            _feedback.FlashError(result.Message);
    }

    private async Task OnDumpArtifactsAsync()
    {
        if (_workspace == StudioWorkspace.Ship)
        {
            _feedback.FlashError("Artifact dumps are available in generic CAD modes.");
            return;
        }

        if (_dumpBusy)
            return;

        _dumpBusy = true;
        try
        {
            var previous = _workspace;
            var result = await _artifacts.DumpAllAsync(
                this,
                _cadEditor.DraftViewport,
                _cadEditor.ModelHost,
                ensureModelViewAsync: async () =>
                {
                    _cadHost.IsVisible = true;
                    _sceneHost.IsVisible = false;
                    _cad.Execute(new CadCommandDto
                    {
                        ActionId = CadSessionActionIds.SetWorkspace,
                        Workspace = CadWorkspaceMapping.ToStorage(CadWorkspace.Preview),
                    });
                    await Task.Delay(80);
                },
                ensureDraftViewAsync: async () =>
                {
                    SetStudioWorkspace(StudioWorkspace.Draft2D);
                    await Task.Delay(40);
                });

            SetStudioWorkspace(previous);
            var outputs = new List<string> { $"doc={Path.GetFileName(result.DocumentPath)}" };
            if (result.DraftPngPath is not null)
                outputs.Add("draft.png");
            if (result.ModelPngPath is not null)
                outputs.Add("model.png");
            if (result.WindowPngPath is not null)
                outputs.Add("window.png");
            _feedback.Flash($"Dump → {_artifacts.DumpsDirectory} ({string.Join(", ", outputs)})");
        }
        catch (Exception ex)
        {
            _feedback.FlashError($"Dump failed: {ex.Message}");
        }
        finally
        {
            _dumpBusy = false;
        }
    }

    private void SetElevation(float elevation)
    {
        _settings.Settings.DrawElevation = elevation;
        SyncDraftOptionsUi();
        InvalidateDraftViews();
        RefreshTitle();
    }

    private void NudgeElevation(float delta) =>
        SetElevation(_settings.Settings.DrawElevation + delta);

    private void SetStudioWorkspace(StudioWorkspace workspace)
    {
        _workspace = workspace;
        if (workspace == StudioWorkspace.Ship)
        {
            EnterShipWorkspace();
            return;
        }

        LeaveShipWorkspace();
        var sceneMode = IsSceneWorkspace(workspace);
        ShowGenericHosts(workspace, sceneMode);
        if (sceneMode)
            EnterSceneWorkspace(workspace);
        else
            EnterDraftWorkspace(workspace);
        FinishWorkspaceSwitch(sceneMode);
    }

    private void EnterShipWorkspace()
    {
        StopScenePresenting();
        _cadHost.IsVisible = false;
        _sceneHost.IsVisible = false;
        _shipHost.IsVisible = true;
        _commandBar.IsVisible = false;
        _shipAttachment ??= ShipDesignChrome.Attach(_shipCad, _shipDesign);
        _modeBanner.Text = "Ship — PLAN / MODEL / ANALYZE · .shipjson is authoritative";
        RefreshModeChrome();
        RefreshTitle();
        _feedback.SetStatus(
            $"Ship · active={(_shipDesign.Path is null ? "new .shipjson" : Path.GetFileName(_shipDesign.Path))}");
        CadStudioRaylibHosts.ReleaseHidden(_cadEditor, _shipEditor, cadVisible: false, shipVisible: true);
    }

    private void LeaveShipWorkspace()
    {
        if (_shipAttachment is null)
            return;
        _shipAttachment.Dispose();
        _shipAttachment = null;
    }

    private void ShowGenericHosts(StudioWorkspace workspace, bool sceneMode)
    {
        _cad.Editor = _cadEditor;
        _commandBar.IsVisible = true;
        _cadHost.IsVisible = !sceneMode;
        if (sceneMode && (workspace == StudioWorkspace.Stage) != (_sceneHost is StagePage))
            ReplaceSceneHost();
        _sceneHost.IsVisible = sceneMode;
        _shipHost.IsVisible = false;
        _modeBanner.Text = WorkspaceBanner(workspace);
    }

    private static string WorkspaceBanner(StudioWorkspace workspace) =>
        workspace switch
        {
            StudioWorkspace.Draft2D => "Plan",
            StudioWorkspace.Draft3D => "Draft 3D",
            StudioWorkspace.Model => "Model",
            StudioWorkspace.Stage => "Stage",
            _ => StudioWorkspaceIds.ToDisplay(workspace),
        };

    private void EnterDraftWorkspace(StudioWorkspace workspace)
    {
        StopScenePresenting();
        var cadWs = workspace == StudioWorkspace.Draft3D ? CadWorkspace.Modeling : CadWorkspace.Cad;
        _cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetWorkspace,
            Workspace = CadWorkspaceMapping.ToStorage(cadWs),
        });
        if (workspace != StudioWorkspace.Draft3D)
            return;
        _cadEditor.Draft3DViewport.Fit();
        Dispatcher.UIThread.Post(() => _cadEditor.Draft3DViewport.Fit(), DispatcherPriority.Loaded);
        Dispatcher.UIThread.Post(() => _cadEditor.Draft3DViewport.Fit(), DispatcherPriority.Render);
        SyncDraftOptionsUi();
    }

    private void EnterSceneWorkspace(StudioWorkspace workspace)
    {
        EnsureSceneFromCad(force: _bridgeDirty || _scene.Document.Nodes.Count == 0);
        if (!_scenePresenting)
        {
            _sceneEditor.StartPresenting();
            _scenePresenting = true;
        }

        _sceneEditor.SetShadedPreview(true);
        if (workspace == StudioWorkspace.Stage)
            _scene.Execute(new AgentCommand { ActionId = SceneSessionActionIds.EnsureStudioLights });
        ApplyCadSelectionToScene();
        _sceneFitRetries = 0;
        Dispatcher.UIThread.Post(FitSceneViewport, DispatcherPriority.Loaded);
        Dispatcher.UIThread.Post(FitSceneViewport, DispatcherPriority.Render);
    }

    private void FitSceneViewport()
    {
        if (_sceneEditor.Viewport.Bounds.Width < 8 || _sceneEditor.Viewport.Bounds.Height < 8)
        {
            if (_sceneFitRetries++ < 12)
                Dispatcher.UIThread.Post(FitSceneViewport, DispatcherPriority.Background);
            return;
        }

        _sceneFitRetries = 0;
        _sceneEditor.Viewport.Fit();
        _sceneEditor.Viewport.RequestPresent();
        if (_workspace == StudioWorkspace.Stage)
            _stagePage?.EnsureDefaultCameras();
    }

    private void ApplyCadSelectionToScene()
    {
        var name = _doc.SelectedEntity?.Name;
        if (string.IsNullOrWhiteSpace(name))
            return;
        var node = _scene.Document.Nodes.FirstOrDefault(candidate =>
            string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));
        if (node is null)
            return;
        _scene.Execute(new AgentCommand
        {
            ActionId = SceneSessionActionIds.Select,
            NodeId = node.Id.ToString(),
        });
    }

    private void StopScenePresenting()
    {
        if (!_scenePresenting)
            return;
        _sceneEditor.StopPresenting();
        _scenePresenting = false;
    }

    private void FinishWorkspaceSwitch(bool sceneMode)
    {
        RefreshModeChrome();
        RefreshTitle();
        _feedback.SetStatus(DraftStatusLine());
        _commandBar.PromptLabel = _tools.PromptHint;
        _commandBar.Placeholder = _tools.PromptHint;
        CadStudioRaylibHosts.ReleaseHidden(_cadEditor, _shipEditor, cadVisible: !sceneMode, shipVisible: false);
    }

    private void RefreshModeChrome()
    {
        var ship = _workspace == StudioWorkspace.Ship;
        var scene = IsSceneWorkspace(_workspace);
        var draft = !ship && !scene;
        _exportPhysBtn.IsVisible = draft;
        _dumpBtn.IsVisible = draft;
        _undoBtn.IsVisible = draft;
        _redoBtn.IsVisible = draft;
        _deleteBtn.IsVisible = draft;
        _isolateSubgraphBtn.IsVisible = draft;
        _isolateSpaceBtn.IsVisible = draft;
        _toolbarIsolateSubgraphBtn.IsVisible = draft;
        _toolbarIsolateSpaceBtn.IsVisible = draft && !_doc.InWorkingSet;
        _commitWorkingSetBtn.IsVisible = draft;
        _bridgeBtn.IsVisible = !ship;
        _draftBarHost.IsVisible = draft;
        _commandBar.IsVisible = !ship;
        _portsLine.IsVisible = false;
        foreach (var tool in _planTools)
            tool.IsVisible = _workspace == StudioWorkspace.Draft2D;
        foreach (var option in _planOptions)
            option.IsVisible = _workspace == StudioWorkspace.Draft2D;
        foreach (var tool in _draft3dTools)
            tool.IsVisible = _workspace == StudioWorkspace.Draft3D;
        StyleMode(_modePlan, _workspace == StudioWorkspace.Draft2D);
        StyleMode(_modeDraft3D, _workspace == StudioWorkspace.Draft3D);
        StyleMode(_modeModel, _workspace == StudioWorkspace.Model);
        StyleMode(_modeStage, _workspace == StudioWorkspace.Stage);
        StyleActiveTool();
        SyncWorkingSetUi();
    }

    private void OnUndo()
    {
        if (_workspace != StudioWorkspace.Draft2D && _workspace != StudioWorkspace.Draft3D)
            return;
        _cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.Undo });
    }

    private void OnRedo()
    {
        if (_workspace != StudioWorkspace.Draft2D && _workspace != StudioWorkspace.Draft3D)
            return;
        _cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.Redo });
    }

    private void OnDelete()
    {
        if (_workspace != StudioWorkspace.Draft2D && _workspace != StudioWorkspace.Draft3D)
            return;
        _cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.DeleteSelection });
    }

    private void FitActiveView()
    {
        if (_workspace == StudioWorkspace.Ship)
        {
            if (_shipDesign.Workspace == ShipWorkspaceKind.Model)
                _shipEditor.Fit();
            return;
        }

        if (IsSceneWorkspace(_workspace))
            _scene.Execute(new AgentCommand { ActionId = SceneSessionActionIds.Fit });
        else
            _cadEditor.Fit();
    }

    private static TextBlock SectionLabel(string text) => new()
    {
        Text = text,
        FontSize = 11,
        FontWeight = FontWeight.SemiBold,
        Opacity = 0.65,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(4, 0, 6, 0),
        Foreground = GraphicalProfile.MutedBrush,
    };

    private sealed record UnitChoice(string Id, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record GridChoice(float Step, string Label)
    {
        public override string ToString() => Label;
    }

    private Control BuildSceneHost(SceneEditorSurface surface)
    {
        Detach(surface.Viewport);
        Detach(surface.ObjectManager);
        Detach(surface.Properties);
        Detach(surface.MeshAttributes);
        Detach(surface.ModifierStack);
        if (_workspace == StudioWorkspace.Stage)
        {
            _stagePage = new StagePage(_scene, surface);
            _stagePage.SetStatus(text => _feedback.SetStatus(text));
            _stagePage.SetPreview(path =>
            {
                ShowRenderPreview(path);
                return Task.CompletedTask;
            });
            return _stagePage;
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

    private void OnOpened(object? sender, EventArgs e)
    {
        _cad.Editor = _cadEditor;
        _doc.OpenOrCreateDefault();
        SyncDraftOptionsUi();
        SetStudioWorkspace(StudioWorkspace.Draft2D);
        RefreshTitle();
        _feedback.SetStatus(DraftStatusLine());
        _commandBar.PromptLabel = _tools.PromptHint;
        _commandBar.Placeholder = _tools.PromptHint;
        if (_migration.Failures.Count > 0)
            _feedback.FlashError($"Legacy data migration incomplete; originals were not changed. See {_migration.ManifestPath}");
        else if (_migration.FilesCopied > 0)
            _feedback.Flash(
                $"Imported {_migration.FilesCopied} legacy file(s) without conversion. Original formats remain under {_migration.ManifestPath}");
        _commandBar.FocusInput();
    }

    private void OnBridge()
    {
        if (_workspace == StudioWorkspace.Ship)
        {
            _feedback.FlashError("Use Ship mode's Export scene action for ship evaluation.");
            return;
        }

        var result = _cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.BridgeScene });
        if (!result.Ok)
            _feedback.FlashError(result.Message);
        else
        {
            _feedback.Flash(result.Message);
            SetStudioWorkspace(StudioWorkspace.Model);
        }
    }

    private void OnSceneBridged(SceneDocument scene)
    {
        _scene.ReplaceDocument(scene);
        _bridgeDirty = false;
        RefreshTitle();
    }

    private void EnsureSceneFromCad(bool force)
    {
        if (!force && !_bridgeDirty)
            return;

        var scene = CadSceneBridge.ToSceneDocument(_doc.Document, new CadSceneBridgeOptions
        {
            EnsureStudioLights = true,
        });
        _scene.ReplaceDocument(scene);
        _bridgeDirty = false;
    }

    private async Task OnExportSceneAsync()
    {
        if (_workspace == StudioWorkspace.Ship)
        {
            if (!_shipDesign.HasShip)
            {
                _feedback.FlashError("Create a ship before exporting a scene.");
                return;
            }

            var shipScenePath = Path.Combine(
                _shipDesign.DataRoot,
                "exports",
                "ship-analyze.nov3djson");
            Directory.CreateDirectory(Path.GetDirectoryName(shipScenePath)!);
            var evaluation = ShipDesignEvaluator.Evaluate(_shipDesign.Design, shipScenePath);
            _feedback.Flash(
                $"Scene export · {evaluation.MeshNodeCount} meshes · {evaluation.CutoutCount} cutouts → {shipScenePath}");
            return;
        }

        var suggested = Path.ChangeExtension(Path.GetFileName(_doc.DocumentPath), ".nov3djson") ?? "studio.nov3djson";
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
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

        var result = _cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.ExportScene,
            Path = path,
        });
        if (result.Ok)
            _feedback.Flash(result.Message);
        else
            _feedback.FlashError(result.Message);
    }

    private void OnSave()
    {
        if (_workspace == StudioWorkspace.Ship)
        {
            _shipDesign.Save();
            _feedback.Flash(
                _shipDesign.Path is { } shipPath
                    ? $"Saved {Path.GetFileName(shipPath)}"
                    : "Create a ship before saving.");
            RefreshTitle();
            return;
        }

        var cad = _cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.Save });
        if (cad.Ok)
            _feedback.Flash(cad.Message);
        else
            _feedback.FlashError(cad.Message);
    }

    private async Task OnNewAsync()
    {
        if (_workspace == StudioWorkspace.Ship)
        {
            _shipDesign.ClearToBlank();
            _feedback.Flash("New ship design");
            RefreshTitle();
            await Task.CompletedTask;
            return;
        }

        if (!await ConfirmLeaveAsync())
            return;

        _cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.New });
        _bridgeDirty = true;
        SetStudioWorkspace(StudioWorkspace.Draft2D);
        _feedback.Flash("New Cad document");
    }

    private async Task OnOpenAsync()
    {
        if (_workspace == StudioWorkspace.Ship)
        {
            await OnOpenShipAsync();
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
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
            _feedback.FlashError("Could not open file");
            return;
        }

        if (path.EndsWith(".shipjson", StringComparison.OrdinalIgnoreCase))
        {
            OpenShipPath(path);
            return;
        }

        if (!await ConfirmLeaveAsync())
            return;

        var result = _cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.Open, Path = path });
        if (!result.Ok)
            _feedback.FlashError(result.Message);
        else
        {
            _bridgeDirty = true;
            SetStudioWorkspace(StudioWorkspace.Draft2D);
            _feedback.Flash(result.Message);
        }
    }

    private async Task OnOpenShipAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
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
            _feedback.FlashError("Could not open ship file");
            return;
        }

        OpenShipPath(path);
    }

    private void OpenShipPath(string path)
    {
        try
        {
            _shipDesign.OpenFromPath(path);
            SetStudioWorkspace(StudioWorkspace.Ship);
            _feedback.Flash($"Opened {Path.GetFileName(path)}");
            RefreshTitle();
        }
        catch (Exception ex)
        {
            _feedback.FlashError($"Open ship failed: {ex.Message}");
        }
    }

    private async Task OnSaveShipAsAsync()
    {
        var suggested = _shipDesign.HasShip
            ? $"{_shipDesign.Design.Ship.Name}.shipjson"
            : "ship.shipjson";
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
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

        _shipDesign.SaveTo(path);
        _feedback.Flash($"Saved {Path.GetFileName(path)}");
        RefreshTitle();
    }

    private void RefreshTitle()
    {
        var dirty = _workspace == StudioWorkspace.Ship
            ? _shipDesign.IsDirty
            : _doc.IsDirty;
        var active = _workspace == StudioWorkspace.Ship
            ? (_shipDesign.Path is { } shipPath
                ? Path.GetFileName(shipPath)
                : _shipDesign.HasShip ? _shipDesign.Design.Ship.Name : "(untitled)")
            : Path.GetFileName(_doc.DocumentPath) ?? _scene.Document.Name;
        if (_workspace != StudioWorkspace.Ship && !IsSceneWorkspace(_workspace) && _doc.InWorkingSet)
        {
            var mode = CadWorkFrame.IsLocal(_doc.Document) ? "local" : "document";
            active = $"{Path.GetFileName(_doc.ParentPath ?? _doc.DocumentPath)} / {_doc.Document.Name} [{mode}]";
        }

        Title = $"Novolis CAD Studio — {StudioWorkspaceIds.ToDisplay(_workspace)} — {active}{(dirty ? " *" : "")}";
        SyncWorkingSetUi();
    }

    private void SyncWorkingSetUi()
    {
        _syncingDraftUi = true;
        var inSet = _doc.InWorkingSet;
        var hasSelection = _doc.SelectedId is not null || _doc.SelectedIds.Count > 0;
        var spaceName = _doc.SelectedSpaceName;
        _workingSetBanner.IsVisible = inSet && IsDraftWorkspace(_workspace);
        if (inSet)
        {
            var mode = CadWorkFrame.IsLocal(_doc.Document) ? "Local space" : "Document space";
            var space = CadWorkFrame.SpaceOf(_doc.Document);
            var name = string.IsNullOrWhiteSpace(space) ? _doc.Document.Name : space;
            _workingSetLabel.Text = $"Working set: {name}  ·  {mode}";
        }

        _localSpaceCheck.IsEnabled = inSet;
        _localSpaceCheck.IsChecked = !inSet || CadWorkFrame.IsLocal(_doc.Document);
        _commitWorkingSetBtn.IsEnabled = inSet;
        ToolTip.SetTip(_commitWorkingSetBtn, inSet
            ? "Write the working set back into the parent document"
            : "No working set is open");

        var subgraphTip = hasSelection ? "Edit the selected assembly in local space" : "Pick an assembly or part to isolate";
        _isolateSubgraphBtn.IsEnabled = true;
        _toolbarIsolateSubgraphBtn.IsEnabled = true;
        ToolTip.SetTip(_isolateSubgraphBtn, subgraphTip);
        ToolTip.SetTip(_toolbarIsolateSubgraphBtn, subgraphTip);

        var canIsolateSpace = !inSet && !string.IsNullOrWhiteSpace(spaceName);
        var spaceTip = inSet
            ? "Commit the current working set first"
            : canIsolateSpace ? $"Isolate space {spaceName}" : "Pick a space or a member of a named space";
        _isolateSpaceBtn.IsEnabled = !inSet;
        _toolbarIsolateSpaceBtn.IsEnabled = !inSet;
        ToolTip.SetTip(_isolateSpaceBtn, spaceTip);
        ToolTip.SetTip(_toolbarIsolateSpaceBtn, spaceTip);
        _syncingDraftUi = false;
    }

    private void OnIsolateSubgraph()
    {
        if (_doc.SelectedId is null && _doc.SelectedIds.Count == 0)
        {
            BeginIsolatePick("subgraph", "Pick an object to isolate");
            return;
        }

        ExecuteIsolate(CadSessionActionIds.IsolateSubgraph);
    }

    private void OnIsolateSpace()
    {
        if (!_doc.Document.Entities.Any(entity => entity.Kind.Equals("space", StringComparison.OrdinalIgnoreCase)))
        {
            _feedback.FlashWarning("This document has no named spaces.");
            _feedback.SetStatus("This document has no named spaces.");
            return;
        }

        if (string.IsNullOrWhiteSpace(_doc.SelectedSpaceName))
        {
            BeginIsolatePick("space", "Pick a space or a member of a named space");
            return;
        }

        ExecuteIsolate(CadSessionActionIds.IsolateSpace);
    }

    private void BeginIsolatePick(string kind, string hint)
    {
        _isolatePick = kind;
        ExecTool("select");
        _feedback.Flash(hint);
        _commandBar.PromptLabel = hint;
        _commandBar.Placeholder = hint;
        _feedback.SetStatus(DraftStatusLine());
    }

    private void TryCompleteIsolatePick()
    {
        if (_isolatePick is null)
            return;

        if (_isolatePick == "subgraph" && (_doc.SelectedId is not null || _doc.SelectedIds.Count > 0))
        {
            _isolatePick = null;
            ExecuteIsolate(CadSessionActionIds.IsolateSubgraph);
            return;
        }

        if (_isolatePick == "space" && !string.IsNullOrWhiteSpace(_doc.SelectedSpaceName))
        {
            _isolatePick = null;
            ExecuteIsolate(CadSessionActionIds.IsolateSpace);
        }
    }

    private void ExecuteIsolate(string actionId)
    {
        var result = _cad.Execute(new CadCommandDto { ActionId = actionId, Mode = "local" });
        if (!result.Ok)
            _feedback.FlashError(result.Message);
        else
        {
            _bridgeDirty = true;
            _feedback.Flash(result.Message);
        }

        RefreshTitle();
    }

    private void SetStandardView(CadStandardView view)
    {
        if (_workspace != StudioWorkspace.Draft3D)
            SetStudioWorkspace(StudioWorkspace.Draft3D);
        var result = _cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetStandardView,
            Kind = view.ToString(),
        });
        if (!result.Ok)
            _feedback.FlashError(result.Message);
        else
            _feedback.SetStatus(DraftStatusLine());
        InvalidateDraftViews();
    }

    private bool TryHandleTypedToolKey(KeyEventArgs e)
    {
        if (!_tools.IsDrawingTool)
            return false;

        if (e.Key == Key.Enter)
        {
            if (!_tools.HasTypedInput)
                return false;
            if (!_tools.TryApplyTyped())
                _feedback.FlashError("Type a length, x,z, or width x depth.");
            _commandBar.PromptLabel = _tools.PromptHint;
            _commandBar.Placeholder = _tools.PromptHint;
            _feedback.SetStatus(DraftStatusLine());
            InvalidateDraftViews();
            e.Handled = true;
            return true;
        }

        if (e.Key == Key.Back)
        {
            if (!_tools.TryBackspaceTyped())
                return false;
            _commandBar.PromptLabel = _tools.PromptHint;
            _commandBar.Placeholder = _tools.PromptHint;
            _feedback.SetStatus(DraftStatusLine());
            e.Handled = true;
            return true;
        }

        var ch = TypedChar(e);
        if (ch is null || !_tools.TryAppendTyped(ch.Value))
            return false;
        _commandBar.PromptLabel = _tools.PromptHint;
        _commandBar.Placeholder = _tools.PromptHint;
        _feedback.SetStatus(DraftStatusLine());
        e.Handled = true;
        return true;
    }

    private static char? TypedChar(KeyEventArgs e)
    {
        if (e.Key == Key.D2 && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            return '@';
        if (e.Key is >= Key.D0 and <= Key.D9 && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift)
            return e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? null : (char)('0' + (e.Key - Key.D0));
        if (e.Key is >= Key.NumPad0 and <= Key.NumPad9)
            return (char)('0' + (e.Key - Key.NumPad0));
        return e.Key switch
        {
            Key.OemPeriod or Key.Decimal => '.',
            Key.OemComma => ',',
            Key.OemMinus or Key.Subtract => '-',
            Key.X => 'x',
            _ => null,
        };
    }

    private void OnIncludeSupport()
    {
        var result = _cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.IncludeSupport });
        if (!result.Ok)
            _feedback.FlashError(result.Message);
        else
        {
            _bridgeDirty = true;
            _feedback.Flash(result.Message);
        }

        RefreshTitle();
    }

    private void OnCommitWorkingSet()
    {
        var result = _cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.CommitWorkingSet });
        if (!result.Ok)
            _feedback.FlashError(result.Message);
        else
        {
            _bridgeDirty = true;
            _feedback.Flash(result.Message);
        }

        RefreshTitle();
    }

    private async void OnLeaveWorkingSet() => await OnLeaveWorkingSetAsync();

    private void OnLeaveWorkingSet(bool confirm) => _ = OnLeaveWorkingSetAsync(confirm);

    private async Task OnLeaveWorkingSetAsync(bool confirm = true)
    {
        if (!_doc.InWorkingSet)
            return;
        if (confirm && _doc.IsDirty)
        {
            var choice = await AskChoiceAsync(
                "Leave working set",
                "Uncommitted working-set edits will be discarded.",
                "Leave",
                "Commit",
                "Cancel");
            if (choice == 2)
                return;
            if (choice == 1)
            {
                OnCommitWorkingSet();
                return;
            }
        }

        var result = _cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.LeaveWorkingSet });
        if (!result.Ok)
            _feedback.FlashError(result.Message);
        else
        {
            _bridgeDirty = true;
            _feedback.Flash(result.Message);
        }

        RefreshTitle();
    }

    private static string PortStatusLine()
    {
        var cad = Program.CadSurface?.HttpBaseUrl is { } c
            ? $"Cad HTTP {c} TCP :{Program.CadSurface.TcpPort}"
            : "Cad session off";
        var scene = Program.SceneSurface?.HttpBaseUrl is { } s
            ? $"Scene HTTP {s} TCP :{Program.SceneSurface.TcpPort}"
            : "Scene session off";
        return $"{cad}  ·  {scene}";
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Source is TextBox or NumericUpDown)
            return;
        if (TryHandleDraftEscape(e))
            return;
        if (IsDraftWorkspace(_workspace) && TryHandleTypedToolKey(e))
            return;
        if (TryHandleDraftEditKeys(e))
            return;
        if (TryHandleDraft3dViewKeys(e))
            return;
        if (TryHandleDraftToolKeys(e))
            return;
        if (TryHandleFileKeys(e))
            return;
        TryHandleAxisLockKeys(e);
    }

    private bool TryHandleDraftEscape(KeyEventArgs e)
    {
        if (e.Key != Key.Escape || !IsDraftWorkspace(_workspace))
            return false;
        if (_isolatePick is not null)
        {
            _isolatePick = null;
            _feedback.Flash("Isolate cancelled");
        }
        else
            _tools.Cancel();
        _commandBar.PromptLabel = _tools.PromptHint;
        _commandBar.Placeholder = _tools.PromptHint;
        _feedback.SetStatus(DraftStatusLine());
        e.Handled = true;
        return true;
    }

    private bool TryHandleDraftEditKeys(KeyEventArgs e)
    {
        if (!IsDraftWorkspace(_workspace))
            return false;
        if (e.Key == Key.Delete)
        {
            OnDelete();
            e.Handled = true;
            return true;
        }

        if (e.Key == Key.Z && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                OnRedo();
            else
                OnUndo();
            e.Handled = true;
            return true;
        }

        if (e.Key == Key.Y && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            OnRedo();
            e.Handled = true;
            return true;
        }

        return false;
    }

    private bool TryHandleDraft3dViewKeys(KeyEventArgs e)
    {
        if (_workspace != StudioWorkspace.Draft3D || e.KeyModifiers != KeyModifiers.None || _tools.HasTypedInput)
            return false;
        var view = StandardViewFromKey(e.Key);
        if (view is null)
            return false;
        SetStandardView(view.Value);
        e.Handled = true;
        return true;
    }

    private static CadStandardView? StandardViewFromKey(Key key) =>
        key switch
        {
            Key.D1 or Key.NumPad1 => CadStandardView.Front,
            Key.D2 or Key.NumPad2 => CadStandardView.Back,
            Key.D3 or Key.NumPad3 => CadStandardView.Left,
            Key.D4 or Key.NumPad4 => CadStandardView.Right,
            Key.D5 or Key.NumPad5 => CadStandardView.Top,
            Key.D6 or Key.NumPad6 => CadStandardView.Bottom,
            Key.D0 or Key.NumPad0 => CadStandardView.Iso,
            _ => null,
        };

    private bool TryHandleDraftToolKeys(KeyEventArgs e)
    {
        if (!IsDraftWorkspace(_workspace) || e.KeyModifiers != KeyModifiers.None || _tools.HasTypedInput)
            return false;
        var tool = DraftToolFromKey(e.Key);
        if (tool is null)
            return false;
        ExecTool(tool);
        StyleActiveTool();
        e.Handled = true;
        return true;
    }

    private string? DraftToolFromKey(Key key) =>
        key switch
        {
            Key.V => "select",
            Key.L when _workspace == StudioWorkspace.Draft2D => "line",
            Key.C when _workspace == StudioWorkspace.Draft2D => "circle",
            Key.R when _workspace == StudioWorkspace.Draft2D => "rect",
            Key.W when _workspace == StudioWorkspace.Draft2D => "wall",
            _ => null,
        };

    private bool TryHandleFileKeys(KeyEventArgs e)
    {
        if (e.Key == Key.S && e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            _ = OnSaveAsAsync();
            e.Handled = true;
            return true;
        }

        if (e.Key == Key.S && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            OnSave();
            e.Handled = true;
            return true;
        }

        if (e.Key == Key.N && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            _ = OnNewAsync();
            e.Handled = true;
            return true;
        }

        if (e.Key == Key.O && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            _ = OnOpenAsync();
            e.Handled = true;
            return true;
        }

        if (e.Key == Key.F && !e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            FitActiveView();
            e.Handled = true;
            return true;
        }

        return false;
    }

    private void TryHandleAxisLockKeys(KeyEventArgs e)
    {
        if (!IsDraftWorkspace(_workspace) || e.KeyModifiers.HasFlag(KeyModifiers.Control))
            return;
        var axis = AxisFromKey(e);
        if (axis is null)
            return;
        _cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.SetAxisLock, Kind = axis });
        SyncDraftOptionsUi();
        InvalidateDraftViews();
        e.Handled = true;
    }

    private static string? AxisFromKey(KeyEventArgs e)
    {
        if (e.Key == Key.X)
            return "x";
        if (e.Key == Key.Y)
            return "y";
        if (e.Key == Key.Z && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            return "z";
        return null;
    }

    private static bool IsSceneWorkspace(StudioWorkspace w) =>
        w is StudioWorkspace.Model or StudioWorkspace.Stage;

    private static bool IsDraftWorkspace(StudioWorkspace w) =>
        w is StudioWorkspace.Draft2D or StudioWorkspace.Draft3D;

    private static Button Btn(string text, Action action, string agentId, string? tip = null)
    {
        var b = new Button { Content = text, Padding = new Thickness(10, 4), Margin = new Thickness(0, 2) };
        AgentProperties.SetId(b, agentId, AgentRoleNames.Button);
        if (tip is not null)
            ToolTip.SetTip(b, tip);
        b.Click += (_, _) => action();
        return b;
    }

    private static Button CompactBtn(string text, Action action, string agentId, string? tip = null)
    {
        var b = new Button
        {
            Content = text,
            FontSize = 11,
            FontWeight = FontWeight.Medium,
            Padding = new Thickness(6, 2),
            MinHeight = 22,
            Margin = new Thickness(1),
        };
        AgentProperties.SetId(b, agentId, AgentRoleNames.Button);
        if (tip is not null)
            ToolTip.SetTip(b, tip);
        b.Click += (_, _) => action();
        return b;
    }

    private static Button IconBtn(string icon, Action action, string agentId, string tip)
    {
        var b = new Button
        {
            Content = StudioIcons.Create(icon),
            Width = 28,
            Height = 28,
            MinWidth = 28,
            MinHeight = 28,
            Padding = new Thickness(4),
            Margin = new Thickness(1),
        };
        AgentProperties.SetId(b, agentId, AgentRoleNames.Button);
        ToolTip.SetTip(b, tip);
        b.Click += (_, _) => action();
        return b;
    }

    private static Button BannerIcon(string icon, Action action, string agentId, string tip)
    {
        var button = IconBtn(icon, action, agentId, tip);
        button.Background = Brushes.Transparent;
        button.Foreground = GraphicalProfile.OnAccentFillBrush;
        StudioIcons.Tint(button.Content as Control, button.Foreground);
        return button;
    }

    private Button ToolIcon(string icon, string tool, Action action, string agentId, string tip)
    {
        var button = IconBtn(icon, action, agentId, tip);
        _toolButtons[tool] = button;
        return button;
    }

    private static WrapPanel ToolGroup() => new()
    {
        Orientation = Orientation.Horizontal,
        ItemWidth = 30,
    };

    private static Control GroupRule() => new Border
    {
        Height = 1,
        Margin = new Thickness(4, 3),
        Background = GraphicalProfile.BorderBrush,
        Opacity = 0.7,
    };

    private Control MoreDraft3dTools()
    {
        var more = IconBtn("more", () => { }, "cad.studio.tool.more", "Revolve, sweep, loft, shell, chamfer, and mannequin");
        more.Flyout = new MenuFlyout
        {
            Items =
            {
                FlyoutCmd("Revolve", () => ExecCad(CadSessionActionIds.Revolve)),
                FlyoutCmd("Sweep", () => ExecCad(CadSessionActionIds.Sweep)),
                FlyoutCmd("Loft", () => ExecCad(CadSessionActionIds.Loft)),
                FlyoutCmd("Shell", () => _ = ExecFeatureAsync(CadSessionActionIds.Shell, "Shell thickness (m)", 0.01f, "distance")),
                FlyoutCmd("Chamfer", () => _ = ExecFeatureAsync(CadSessionActionIds.Chamfer, "Chamfer distance (m)", 0.01f, "distance")),
                FlyoutCmd("Mannequin", () => ExecCad(CadSessionActionIds.AddMannequin)),
                FlyoutCmd("Sit", () => ExecCadPose("sit")),
                FlyoutCmd("Stand", () => ExecCadPose("stand")),
            },
        };
        return more;
    }

    private static MenuItem FlyoutCmd(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    private void StyleActiveTool()
    {
        var active = _dispatcher.ActiveTool.ToString().ToLowerInvariant();
        foreach (var (tool, button) in _toolButtons)
            StyleMode(button, string.Equals(tool, active, StringComparison.OrdinalIgnoreCase));
    }

    private void FrameSelection()
    {
        var result = _cad.Execute(new CadCommandDto { ActionId = CadSessionActionIds.FrameSelection });
        if (!result.Ok)
            _feedback.FlashError(result.Message);
    }

    private void OnHide() => ExecCad(CadSessionActionIds.Hide);

    private void OnShow() => ExecCad(CadSessionActionIds.Show);

    private void OnRename() => _cadEditor.PropertyPanel.FocusName();

    private void ToggleObjects()
    {
        _objectsVisible = !_objectsVisible;
        _objectsHost.IsVisible = _objectsVisible;
        SyncManagerColumn();
    }

    private void ToggleFeatures()
    {
        _cadEditor.FeatureTimeline.IsVisible = !_cadEditor.FeatureTimeline.IsVisible;
    }

    private void ToggleAttributes()
    {
        _attributesVisible = !_attributesVisible;
        _attributesHost.IsVisible = _attributesVisible;
        SyncManagerColumn();
    }

    private void SyncManagerColumn()
    {
        var open = _objectsVisible || _attributesVisible;
        _managersHost.IsVisible = open;
        _cadLayout.ColumnDefinitions[2].Width = new GridLength(open ? 312 : 0);
        if (_objectsVisible && _attributesVisible)
            _managersHost.RowDefinitions = new RowDefinitions("*,*");
        else if (_objectsVisible)
            _managersHost.RowDefinitions = new RowDefinitions("*,0");
        else
            _managersHost.RowDefinitions = new RowDefinitions("0,*");
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_forceClose)
        {
            if (_scenePresenting)
                _sceneEditor.StopPresenting();
            _shipAttachment?.Dispose();
            _settings.Save();
            return;
        }

        e.Cancel = true;
        if (!await ConfirmLeaveAsync(closing: true))
            return;
        _forceClose = true;
        Close();
    }

    private async Task<bool> ConfirmLeaveAsync(bool closing = false)
    {
        if (_workspace == StudioWorkspace.Ship)
            return true;

        if (_doc.InWorkingSet)
        {
            var choice = await AskChoiceAsync(
                "Working set",
                "A working set is open. Commit writes it back. Leave discards uncommitted edits.",
                "Commit",
                "Leave",
                "Cancel");
            if (choice == 2)
                return false;
            if (choice == 0)
                OnCommitWorkingSet();
            else
                OnLeaveWorkingSet(confirm: false);
        }

        if (!_doc.IsDirty)
            return true;

        var save = await AskChoiceAsync(
            closing ? "Save before closing?" : "Save changes?",
            "The document has unsaved changes.",
            "Save",
            "Discard",
            "Cancel");
        if (save == 2)
            return false;
        if (save == 0)
        {
            OnSave();
            return !_doc.IsDirty;
        }

        return true;
    }

    private async Task<int> AskChoiceAsync(string title, string message, string primary, string secondary, string cancel)
    {
        var result = 2;
        var dialog = new Window
        {
            Title = title,
            Width = 460,
            Height = 180,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Background = GraphicalProfile.BackgroundBrush,
        };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
        };
        Button Choice(string text, int value)
        {
            var button = new Button { Content = text, Padding = new Thickness(12, 4) };
            AgentProperties.SetId(button, value switch
            {
                0 => "cad.studio.dialog.primary",
                1 => "cad.studio.dialog.secondary",
                _ => "cad.studio.dialog.cancel",
            });
            button.Click += (_, _) =>
            {
                result = value;
                dialog.Close();
            };
            return button;
        }

        buttons.Children.Add(Choice(primary, 0));
        buttons.Children.Add(Choice(secondary, 1));
        buttons.Children.Add(Choice(cancel, 2));
        dialog.Content = new DockPanel
        {
            Margin = new Thickness(16),
            Children =
            {
                buttons,
                new TextBlock
                {
                    Text = message,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 16),
                    Foreground = GraphicalProfile.TextBrush,
                },
            },
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        await dialog.ShowDialog(this);
        return result;
    }

    private Button ModeBtn(string label, StudioWorkspace workspace, string agentId, string tip) =>
        CompactBtn(label, () => SetStudioWorkspace(workspace), agentId, tip);

    private static MenuItem MenuCmd(string header, Action action, string agentId, KeyGesture? gesture = null)
    {
        var item = new MenuItem { Header = header, InputGesture = gesture };
        AgentProperties.SetId(item, agentId);
        item.Click += (_, _) => action();
        return item;
    }

    private void AddPlanTool(Panel row, Control tool)
    {
        _planTools.Add(tool);
        row.Children.Add(tool);
    }

    private void AddDraft3dTool(Panel row, Control tool)
    {
        _draft3dTools.Add(tool);
        row.Children.Add(tool);
    }

    private static void StyleMode(Button button, bool on)
    {
        if (button is null)
            return;
        button.FontWeight = on ? FontWeight.Bold : FontWeight.Normal;
        button.Background = on ? GraphicalProfile.AccentFillBrush : GraphicalProfile.RaisedBrush;
        button.Foreground = on ? GraphicalProfile.OnAccentFillBrush : GraphicalProfile.TextBrush;
        StudioIcons.Tint(button.Content as Control, button.Foreground);
    }

    private string DraftStatusLine()
    {
        var selection = IsSceneWorkspace(_workspace)
            ? SceneSelectionLabel()
            : _doc.SelectedIds.Count > 1
                ? $"{_doc.SelectedIds.Count} selected"
                : _doc.SelectedEntity?.Name ?? (_doc.SelectedId is null ? "no selection" : "1 selected");
        var snap = _settings.Settings.SnapToGrid ? "snap on" : "snap off";
        var pick = _isolatePick == "space"
            ? "Pick a space to isolate"
            : _isolatePick == "subgraph" ? "Pick an object to isolate" : selection;
        var level = _workspace == StudioWorkspace.Draft2D
            ? $"  ·  level {_settings.Settings.DrawElevation:0.##}"
            : "";
        return $"{StudioWorkspaceIds.ToDisplay(_workspace)}  ·  {pick}  ·  {_settings.Settings.DisplayUnit}{level}  ·  {snap}";
    }

    private string SceneSelectionLabel()
    {
        if (_scene.Document.SelectionId is not { } id)
            return "no selection";
        return _scene.Document.Find(id)?.Name ?? "1 selected";
    }

    private static Control Sep() => new Border
    {
        Width = 1,
        Height = 18,
        Margin = new Thickness(4, 0),
        Background = GraphicalProfile.BorderBrush,
        Opacity = 0.7,
        VerticalAlignment = VerticalAlignment.Center,
    };
}