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

internal sealed class CadStudioChrome
{
    private readonly MainWindow _w;
    public CadStudioChrome(MainWindow window) => _w = window;

    public Control BuildLayout()
    {
        var chrome = StudioChrome.Create();
        _w._feedback = chrome.CreateFeedback();
        AgentProperties.SetId(chrome.StatusLine, "cad.studio.status");
        AgentProperties.SetId(chrome.FlashLine, "cad.studio.flash");

        _w._menus = new CadStudioMenus(_w);
        var menu = _w._menus.Build();
        _w._exportPhysBtn = _w._menus.ExportPhysBtn;
        _w._dumpBtn = _w._menus.DumpBtn;
        _w._undoBtn = _w._menus.UndoBtn;
        _w._redoBtn = _w._menus.RedoBtn;
        _w._deleteBtn = _w._menus.DeleteBtn;
        _w._isolateSubgraphBtn = _w._menus.IsolateSubgraphBtn;
        _w._isolateSpaceBtn = _w._menus.IsolateSpaceBtn;
        _w._commitWorkingSetBtn = _w._menus.CommitWorkingSetBtn;
        _w._bridgeBtn = _w._menus.BridgeBtn;
        var toolbar = _w.BuildModeBar();
        _w._draftBarHost = _w.BuildDraftOptionsBar();
        _w._workingSetBanner = _w.BuildWorkingSetBanner();

        _w._modeBanner = new TextBlock
        {
            Margin = new Thickness(12, 2, 12, 4),
            FontSize = 12,
            Foreground = GraphicalProfile.MutedBrush,
            Text = "Plan",
            IsVisible = false,
        };
        AgentProperties.SetId(_w._modeBanner, "cad.studio.modeBanner");

        _w._cadEditor = new CadEditorSurface(_w._doc, _w._settings, _w._bus, _w._dispatcher, _w._tools, _w._modelRenderer);
        AgentProperties.SetId(_w._cadEditor.DraftViewport, "cad.studio.viewport.plan");
        AgentProperties.SetId(_w._cadEditor.Draft3DViewport, "cad.studio.viewport.draft3d");
        _w._cadEditor.Draft3DViewport.SetDisplayChipIdPrefix("cad.draft3d.display");
        AgentProperties.SetId(_w._cadEditor.ModelHost, "cad.studio.viewport.preview");
        AgentProperties.SetId(_w._cadEditor.SceneTree, "cad.studio.sceneTree");
        AgentProperties.SetId(_w._cadEditor.PropertyPanel, "cad.studio.properties");

        _w._sceneEditor = new SceneEditorSurface(_w._scene, composeDefaultLayout: false, _w._sceneBackend);
        _w._cadHost = _w.BuildCadHost(_w._cadEditor);

        _w._shipEditor = new CadEditorSurface(
            _w._shipCad.Document,
            _w._shipCad.Settings,
            _w._shipCad.Bus,
            _w._shipCad.Dispatcher,
            _w._shipTools,
            new CadModelRenderer(_w._shipCad.Document, _w._shipCad.Settings));
        AgentProperties.SetId(_w._shipEditor.ModelHost, "cad.studio.ship.viewport.model");
        _w._shipEditor.Draft3DViewport.SetDisplayChipIdPrefix("cad.studio.ship.draft3d.display");
        _w._shipCad.Editor = _w._shipEditor;
        var shipStatus = new TextBlock
        {
            Text = "PLAN",
            Margin = new Thickness(8, 4),
            Foreground = GraphicalProfile.TextBrush,
        };
        AgentProperties.SetId(shipStatus, "cad.studio.ship.status");
        _w._shipHost = ShipDesignChrome.CreateShell(_w._shipCad, _w._shipDesign, _w._shipEditor, shipStatus);
        _w._shipHost.IsVisible = false;

        _w._host = new Panel();
        _w._host.Children.Add(_w._cadHost);
        _w._host.Children.Add(_w._shipHost);

        _w._commandBar = new StudioCommandBar();
        AgentProperties.SetId(_w._commandBar, "cad.studio.commandBar.host");
        if (_w._commandBar.Content is Border { Child: Panel commandRow })
        {
            foreach (var child in commandRow.Children)
            {
                if (child is TextBox input)
                    AgentProperties.SetId(input, "cad.studio.commandBar", AgentRoleNames.TextBox);
            }
        }

        _w.SyncCommandHint();
        _w._commandBar.Submitted += (_, e) =>
        {
            if (_w._tools.IsDrawingTool && CadToolController.LooksLikeTypedInput(e.Text))
            {
                if (!_w._tools.TryApplyTyped(e.Text))
                    _w._feedback.FlashError("Type a length, x,z, or width x depth.");
                else
                    _w._feedback.SetStatus(_w.DraftStatusLine());
                _w.SyncCommandHint();
                _w.InvalidateDraftViews();
                return;
            }

            var result = _w._cad.Execute(new CadCommandDto
            {
                ActionId = CadSessionActionIds.RunCommand,
                Prompt = e.Text,
            });
            if (!result.Ok)
                _w._feedback.FlashError(result.Message);
            else
            {
                _w._feedback.SetStatus(result.Message is "OK." or ""
                    ? $"OK — {e.Text}"
                    : $"OK — {result.Message}");
                _w.SyncDraftOptionsUi();
                _w._cadEditor.Draft3DViewport.Refresh();
                _w._cadEditor.DraftViewport.InvalidateVisual();
            }

            _w.SyncCommandHint();
        };
        _w._commandBar.Cancelled += (_, _) =>
        {
            _w._tools.Cancel();
            _w.SyncCommandHint();
        };

        var topStack = new StackPanel { Spacing = 0 };
        topStack.Children.Add(menu);
        topStack.Children.Add(toolbar);
        topStack.Children.Add(_w._workingSetBanner);
        topStack.Children.Add(_w._draftBarHost);
        topStack.Children.Add(_w._modeBanner);

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        root.Children.Add(topStack);
        Grid.SetRow(_w._host, 1);
        root.Children.Add(_w._host);
        Grid.SetRow(_w._commandBar, 2);
        root.Children.Add(_w._commandBar);

        _w._portsLine = new TextBlock
        {
            Margin = new Thickness(10, 2),
            FontSize = 11,
            Opacity = 0.75,
            Foreground = GraphicalProfile.TextBrush,
            Text = MainWindow.PortStatusLine(),
            IsVisible = false,
        };
        AgentProperties.SetId(_w._portsLine, "cad.studio.ports");

        var bottom = new StackPanel
        {
            Spacing = 0,
            Children = { chrome.FlashLine, chrome.StatusLine, _w._portsLine },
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

    public Control BuildModeBar()
    {
        var toolbar = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(10, 4, 10, 4),
        };
        AgentProperties.SetId(toolbar, "cad.studio.toolbar");

        _w._modePlan = _w.ModeBtn("Plan", StudioWorkspace.Draft2D, "cad.studio.ws.draft2d", "Plan");
        _w._modeDraft3D = _w.ModeBtn("Draft 3D", StudioWorkspace.Draft3D, "cad.studio.ws.draft3d", "Draft 3D");
        _w._modeSimulation = _w.ModeBtn("Simulation", StudioWorkspace.Simulation, "cad.studio.ws.simulation", "Simulation");
        toolbar.Children.Add(_w._modePlan);
        toolbar.Children.Add(_w._modeDraft3D);
        toolbar.Children.Add(_w._modeSimulation);
        toolbar.Children.Add(Sep());
        _w._selectModeSep = Sep();
        toolbar.Children.Add(_w._selectModeSep);
        _w._selectObject = CompactBtn("Object", () => _w.SetSelectionMode(CadSelectionMode.Object), "cad.studio.select.object", "Select whole objects");
        _w._selectPoint = CompactBtn("Point", () => _w.SetSelectionMode(CadSelectionMode.Vertex), "cad.studio.select.point", "Select points");
        _w._selectEdge = CompactBtn("Edge", () => _w.SetSelectionMode(CadSelectionMode.Edge), "cad.studio.select.edge", "Select edges");
        _w._selectFace = CompactBtn("Face", () => _w.SetSelectionMode(CadSelectionMode.Face), "cad.studio.select.face", "Select faces");
        toolbar.Children.Add(_w._selectObject);
        toolbar.Children.Add(_w._selectPoint);
        toolbar.Children.Add(_w._selectEdge);
        toolbar.Children.Add(_w._selectFace);
        toolbar.Children.Add(Sep());
        toolbar.Children.Add(IconBtn("undo", _w.OnUndo, "cad.studio.toolbar.undo", "Undo"));
        toolbar.Children.Add(IconBtn("redo", _w.OnRedo, "cad.studio.toolbar.redo", "Redo"));
        toolbar.Children.Add(IconBtn("fit", _w.FitActiveView, "cad.studio.toolbar.fit", "Fit"));
        toolbar.Children.Add(IconBtn("frame", _w.FrameSelection, "cad.studio.toolbar.frame", "Frame selection"));
        toolbar.Children.Add(Sep());
        _w._toolbarIsolateSubgraphBtn = IconBtn("isolate", _w.OnIsolateSubgraph, "cad.studio.toolbar.isolate.subgraph", "Isolate subgraph");
        _w._toolbarIsolateSpaceBtn = IconBtn("space", _w.OnIsolateSpace, "cad.studio.toolbar.isolate.space", "Isolate space");
        toolbar.Children.Add(_w._toolbarIsolateSubgraphBtn);
        toolbar.Children.Add(_w._toolbarIsolateSpaceBtn);
        return toolbar;
    }

    public Border BuildWorkingSetBanner()
    {
        _w._workingSetLabel = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 11,
            Margin = new Thickness(8, 0, 10, 0),
            Foreground = GraphicalProfile.TextBrush,
        };
        _w._localSpaceCheck = new CheckBox
        {
            Content = "Local",
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 8, 0),
            IsChecked = true,
        };
        ToolTip.SetTip(_w._localSpaceCheck, "Local space rebases the isolation. Uncheck for document coordinates.");
        AgentProperties.SetId(_w._localSpaceCheck, "cad.studio.isolate.local", AgentRoleNames.CheckBox);
        _w._localSpaceCheck.IsCheckedChanged += (_, _) =>
        {
            if (_w._syncingDraftUi || !_w._doc.InWorkingSet)
                return;
            var result = _w._cad.Execute(new CadCommandDto
            {
                ActionId = CadSessionActionIds.SetWorkingSpace,
                Mode = _w._localSpaceCheck.IsChecked == true ? "local" : "document",
            });
            if (!result.Ok)
                _w._feedback.FlashError(result.Message);
            else
                _w._feedback.Flash(result.Message);
            _w._bridgeDirty = true;
            _w.RefreshTitle();
        };

        var row = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 2) };
        row.Children.Add(_w._workingSetLabel);
        row.Children.Add(_w._localSpaceCheck);
        row.Children.Add(BannerIcon("support", _w.OnIncludeSupport, "cad.studio.banner.support", "Include support"));
        row.Children.Add(BannerIcon("commit", _w.OnCommitWorkingSet, "cad.studio.banner.commit", "Apply isolation to the model"));
        row.Children.Add(BannerIcon("leave", _w.OnLeaveWorkingSet, "cad.studio.banner.leave", "Leave isolation"));

        var banner = new Border
        {
            Background = GraphicalProfile.AccentFillBrush,
            BorderBrush = GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = row,
            IsVisible = false,
        };
        AgentProperties.SetId(banner, "cad.studio.isolation");
        return banner;
    }

    public Control BuildCadHost(CadEditorSurface editor)
    {
        var tools = BuildToolsColumn();
        var managers = _w.BuildManagersColumn(editor);
        HideMeshModeStrips(editor);
        _w._sceneHost = _w.BuildSceneHost(_w._sceneEditor);
        _w._sceneHost.IsVisible = false;
        _w._viewportHost = new Panel();
        _w._viewportHost.Children.Add(editor);
        _w._viewportHost.Children.Add(_w._sceneHost);
        return _w.ComposeCadLayout(tools, _w._viewportHost, managers);
    }

    public DockPanel BuildToolsColumn()
    {
        var tools = new DockPanel { Margin = new Thickness(2, 2, 2, 2), MinWidth = 56 };
        _w._toolPaletteHost = tools;
        var toolsTitle = ManagerTitle("Tools");
        DockPanel.SetDock(toolsTitle, Dock.Top);
        tools.Children.Add(toolsTitle);
        tools.Children.Add(_w._toolPalette);
        return tools;
    }

    public Grid BuildManagersColumn(CadEditorSurface editor)
    {
        var objectsBody = new Grid
        {
            RowDefinitions = new RowDefinitions("*,6,Auto,Auto"),
            ClipToBounds = true,
        };
        var classifySplit = new GridSplitter
        {
            Height = 6,
            ResizeDirection = GridResizeDirection.Rows,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        AgentProperties.SetId(classifySplit, "cad.studio.layout.classifySplit");
        Grid.SetRow(editor.SceneTree, 0);
        Grid.SetRow(classifySplit, 1);
        Grid.SetRow(editor.ClassificationPanel, 2);
        Grid.SetRow(editor.FeatureTimeline, 3);
        objectsBody.Children.Add(editor.SceneTree);
        objectsBody.Children.Add(classifySplit);
        objectsBody.Children.Add(editor.ClassificationPanel);
        objectsBody.Children.Add(editor.FeatureTimeline);
        var objects = BuildManagerPane("Objects", objectsBody);
        _w._objectsHost = objects;
        AgentProperties.SetId(editor.FeatureTimeline, "cad.studio.features");
        var attributesBody = new Grid();
        _w._attributesBody = attributesBody;
        _w._modelManagers = BuildModelManagers(_w._sceneEditor);
        _w._modelManagers.IsVisible = false;
        attributesBody.Children.Add(editor.PropertyPanel);
        attributesBody.Children.Add(_w._modelManagers);
        var attributes = BuildManagerPane("Attributes", attributesBody);
        _w._attributesHost = attributes;
        _w._simulationPage = new SimulationPage();
        _w._simulationPage.SetMarksChanged(_w.ApplyFindingMarks);
        _w._simulationPage.SetFindingActivated(_w.ActivateFinding);
        _w._simulationPage.IsVisible = false;
        AgentProperties.SetId(_w._simulationPage, "cad.studio.simulation");
        _w._simulationHost = BuildManagerPane("Simulation", _w._simulationPage);
        _w._simulationHost.IsVisible = false;
        _w._stagePage = CreateStagePage(_w._sceneEditor);
        _w._renderingPage = CreateRenderingPage(_w._sceneEditor);
        _w._stagePage.IsVisible = false;
        _w._renderingPage.IsVisible = false;
        var managers = new Grid { RowDefinitions = new RowDefinitions("3*,2*"), MinWidth = 240 };
        _w._managersHost = managers;
        Grid.SetRow(objects, 0);
        Grid.SetRow(attributes, 1);
        Grid.SetRow(_w._simulationHost, 1);
        Grid.SetRow(_w._stagePage, 1);
        Grid.SetRow(_w._renderingPage, 1);
        managers.Children.Add(objects);
        managers.Children.Add(attributes);
        managers.Children.Add(_w._simulationHost);
        managers.Children.Add(_w._stagePage);
        managers.Children.Add(_w._renderingPage);
        return managers;
    }

    public Control BuildModelManagers(SceneEditorSurface surface)
    {
        MainWindow.Detach(surface.MeshAttributes);
        MainWindow.Detach(surface.ModifierStack);
        MainWindow.Detach(surface.Properties);
        surface.MeshAttributes.Width = double.NaN;
        surface.ModifierStack.Width = double.NaN;
        surface.Properties.Width = double.NaN;
        surface.MeshAttributes.HorizontalAlignment = HorizontalAlignment.Stretch;
        surface.ModifierStack.HorizontalAlignment = HorizontalAlignment.Stretch;
        surface.Properties.HorizontalAlignment = HorizontalAlignment.Stretch;
        var managers = new ScrollViewer
        {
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
        AgentProperties.SetId(managers, "cad.studio.modelManagers");
        return managers;
    }

    public StagePage CreateStagePage(SceneEditorSurface surface)
    {
        var page = new StagePage(_w._scene, surface);
        page.SetStatus(text => _w._feedback.SetStatus(text));
        page.SetPreview(path =>
        {
            _w.ShowRenderPreview(path);
            return Task.CompletedTask;
        });
        return page;
    }

    public void RebuildSceneManagers()
    {
        if (_w._managersHost is null)
            return;
        if (_w._stagePage is not null)
            _w._managersHost.Children.Remove(_w._stagePage);
        if (_w._renderingPage is not null)
            _w._managersHost.Children.Remove(_w._renderingPage);
        if (_w._modelManagers is not null)
            _w._attributesBody.Children.Remove(_w._modelManagers);

        _w._modelManagers = BuildModelManagers(_w._sceneEditor);
        _w._modelManagers.IsVisible = _w._workspace == StudioWorkspace.Model;
        _w._attributesBody.Children.Add(_w._modelManagers);

        _w._stagePage = CreateStagePage(_w._sceneEditor);
        _w._renderingPage = CreateRenderingPage(_w._sceneEditor);
        _w._stagePage.IsVisible = _w._workspace == StudioWorkspace.Stage;
        _w._renderingPage.IsVisible = _w._workspace == StudioWorkspace.Rendering;
        Grid.SetRow(_w._stagePage, 1);
        Grid.SetRow(_w._renderingPage, 1);
        _w._managersHost.Children.Add(_w._stagePage);
        _w._managersHost.Children.Add(_w._renderingPage);
    }

    public RenderingPage CreateRenderingPage(SceneEditorSurface surface)
    {
        var page = new RenderingPage(_w._scene, surface, _w._render.Settings);
        page.SetStatus(text => _w._feedback.SetStatus(text));
        page.SetPreview(path =>
        {
            _w.ShowRenderPreview(path);
            return Task.CompletedTask;
        });
        page.SetSaveAs(() => _w.OnSaveCurrentViewAsync());
        page.SetRenderCurrent(() => _w.OnRenderCurrentView());
        page.SetOpenSettings(() => _ = _w.OnRenderSettingsAsync());
        return page;
    }

    public static DockPanel BuildManagerPane(string title, Control body)
    {
        var pane = new DockPanel { Margin = new Thickness(4) };
        var heading = ManagerTitle(title);
        DockPanel.SetDock(heading, Dock.Top);
        pane.Children.Add(heading);
        pane.Children.Add(body);
        return pane;
    }

    public static void HideMeshModeStrips(CadEditorSurface editor)
    {
        editor.SelectionModeBar.IsVisible = false;
        editor.ToolStrip.IsVisible = false;
    }

    public Grid ComposeCadLayout(Control tools, Control center, Control managers)
    {
        _w._cadLayout = new Grid { ColumnDefinitions = new ColumnDefinitions("68,6,*,6,340") };
        var leftSplit = new GridSplitter { Width = 6, ResizeDirection = GridResizeDirection.Columns };
        var rightSplit = new GridSplitter { Width = 6, ResizeDirection = GridResizeDirection.Columns };
        AgentProperties.SetId(leftSplit, "cad.studio.layout.leftSplit");
        AgentProperties.SetId(rightSplit, "cad.studio.layout.rightSplit");
        leftSplit.DragCompleted += (_, _) => RememberPanelWidths();
        rightSplit.DragCompleted += (_, _) => RememberPanelWidths();
        Grid.SetColumn(tools, 0);
        Grid.SetColumn(leftSplit, 1);
        Grid.SetColumn(center, 2);
        Grid.SetColumn(rightSplit, 3);
        Grid.SetColumn(managers, 4);
        _w._cadLayout.Children.Add(tools);
        _w._cadLayout.Children.Add(leftSplit);
        _w._cadLayout.Children.Add(center);
        _w._cadLayout.Children.Add(rightSplit);
        _w._cadLayout.Children.Add(managers);
        return _w._cadLayout;
    }

    void RememberPanelWidths()
    {
        if (_w._cadLayout.ColumnDefinitions[0].ActualWidth > 40)
            _w._toolsWidth = _w._cadLayout.ColumnDefinitions[0].ActualWidth;
        if (_w._cadLayout.ColumnDefinitions[4].ActualWidth > 80)
            _w._managersWidth = _w._cadLayout.ColumnDefinitions[4].ActualWidth;
    }

    public Control BuildDraftOptionsBar()
    {
        var tools = CreateToolPalette();
        FillToolPalette(tools);
        var options = CreateDraftOptionsRow();
        FillDraftOptionsRow(options);
        _w.SyncDraftOptionsUi();
        StyleActiveTool();
        return new Border
        {
            Background = GraphicalProfile.SurfaceBrush,
            BorderBrush = GraphicalProfile.BorderBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = options,
        };
    }

    public StackPanel CreateToolPalette()
    {
        var tools = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Margin = new Thickness(2, 2, 2, 2),
            Spacing = 2,
        };
        AgentProperties.SetId(tools, "cad.studio.toolPalette");
        _w._toolPalette = new ScrollViewer
        {
            Content = tools,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        };
        return tools;
    }

    public void FillToolPalette(Panel row)
    {
        row.Children.Add(_w.ToolIcon("select", "select", () => _w.ExecTool("select"), "cad.studio.tool.select", "Select"));
        row.Children.Add(_w.ToolIcon("move", "move", () => _w.ExecTool("move"), "cad.studio.tool.move", "Move"));
        row.Children.Add(IconBtn("copy", () => _w.ExecCad(CadSessionActionIds.Copy), "cad.studio.tool.copy", "Copy"));
        row.Children.Add(IconBtn("rotate", () => _ = _w.ExecFeatureAsync(CadSessionActionIds.Rotate, "Rotate degrees", 90f, "degrees"), "cad.studio.tool.rotate", "Rotate"));
        row.Children.Add(IconBtn("scale", () => _ = _w.ExecFeatureAsync(CadSessionActionIds.Scale, "Scale factor", 2f, "factor"), "cad.studio.tool.scale", "Scale"));
        row.Children.Add(BuildDrawTools());
        row.Children.Add(GroupRule());
        row.Children.Add(BuildInspectTools());
        row.Children.Add(GroupRule());
        row.Children.Add(BuildDisplayTools());
        row.Children.Add(GroupRule());
        row.Children.Add(BuildViewTools());
    }

    public WrapPanel BuildModelTools()
    {
        var tools = ToolGroup();
        AddHiddenTool(tools, _w._modelTools, "model", () => _w.ExecCad(CadSessionActionIds.MeshFromSolid), "cad.studio.tool.mesh", "Mesh from solid");
        AddHiddenTool(tools, _w._modelTools, "commit", () => _w.ExecCad(CadSessionActionIds.Weld), "cad.studio.tool.weld", "Weld");
        AddHiddenTool(tools, _w._modelTools, "fit", () => _w.ExecCad(CadSessionActionIds.Optimize), "cad.studio.tool.optimize", "Optimize");
        return tools;
    }

    public WrapPanel BuildStageTools()
    {
        var tools = ToolGroup();
        AddHiddenTool(tools, _w._stageTools, "stage", () => _w._stagePage?.AddCameraFromCurrentView(), "cad.studio.toolbar.stage.camera", "Add camera from view");
        AddHiddenTool(tools, _w._stageTools, "iso", () => _w._stagePage?.LookThroughSelected(), "cad.studio.toolbar.stage.look", "Look through");
        AddHiddenTool(tools, _w._stageTools, "shade", () => _w._stagePage?.EnsureStudioLights(), "cad.studio.toolbar.stage.lights", "Studio lights");
        return tools;
    }

    public WrapPanel BuildRenderingTools()
    {
        var tools = ToolGroup();
        AddHiddenTool(tools, _w._renderingTools, "stage", () => _w._renderingPage?.AddCameraFromCurrentView(), "cad.studio.toolbar.rendering.camera", "Add camera from view");
        AddHiddenTool(tools, _w._renderingTools, "iso", () => _w._renderingPage?.LookThroughSelected(), "cad.studio.toolbar.rendering.look", "Look through");
        AddHiddenTool(tools, _w._renderingTools, "shade", () => _w._renderingPage?.RenderCurrent(), "cad.studio.toolbar.rendering.render", "Render current view");
        return tools;
    }

    private static void AddHiddenTool(Panel row, List<Control> bucket, string icon, Action action, string agentId, string tip)
    {
        var tool = IconBtn(icon, action, agentId, tip);
        tool.IsVisible = false;
        bucket.Add(tool);
        row.Children.Add(tool);
    }

    public WrapPanel BuildDrawTools()
    {
        var draw = ToolGroup();
        AddPlanTool(draw, _w.ToolIcon("line", "line", () => _w.ExecTool("line"), "cad.studio.tool.line", "Line"));
        AddPlanTool(draw, _w.ToolIcon("circle", "circle", () => _w.ExecTool("circle"), "cad.studio.tool.circle", "Circle"));
        AddPlanTool(draw, _w.ToolIcon("arc", "arc", () => _w.ExecTool("arc"), "cad.studio.tool.arc", "Arc"));
        AddPlanTool(draw, _w.ToolIcon("rect", "rect", () => _w.ExecTool("rect"), "cad.studio.tool.rect", "Rectangle"));
        AddPlanTool(draw, _w.ToolIcon("polyline", "polyline", () => _w.ExecTool("polyline"), "cad.studio.tool.polyline", "Polyline"));
        AddPlanTool(draw, _w.ToolIcon("spline", "spline", () => _w.ExecTool("spline"), "cad.studio.tool.spline", "Spline"));
        AddPlanTool(draw, _w.ToolIcon("wall", "wall", () => _w.ExecTool("wall"), "cad.studio.tool.wall", "Wall"));
        AddPlanTool(draw, _w.ToolIcon("dimension", "dimension", () => _w.ExecTool("dimension"), "cad.studio.tool.dimension", "Dimension"));
        AddDraft3dTool(draw, IconBtn("box", () => _w.ExecPrompt("Box(1,1,1)"), "cad.studio.tool.box", "Box"));
        AddDraft3dTool(draw, IconBtn("cylinder", () => _w.ExecPrompt("Cylinder(0.5,1)"), "cad.studio.tool.cylinder", "Cylinder"));
        AddDraft3dTool(draw, IconBtn("sphere", () => _w.ExecPrompt("Sphere(0.5)"), "cad.studio.tool.sphere", "Sphere"));
        AddDraft3dTool(draw, IconBtn("cone", () => _w.ExecPrompt("Cone(0.5,1)"), "cad.studio.tool.cone", "Cone"));
        AddDraft3dTool(draw, IconBtn("tube", () => _w.ExecPrompt("Tube(0.5,0.35,1)"), "cad.studio.tool.tube", "Tube"));
        AddDraft3dTool(draw, IconBtn("wedge", () => _w.ExecPrompt("Wedge(1,1,1)"), "cad.studio.tool.wedge", "Wedge"));
        AddDraft3dTool(draw, IconBtn("extrude", () => _w.ExecPrompt("Extrude(2.4)"), "cad.studio.tool.extrude", "Extrude"));
        AddDraft3dTool(draw, IconBtn("sketch", () => _w.ExecCad(CadSessionActionIds.AddSketch), "cad.studio.tool.sketch", "Sketch"));
        AddDraft3dTool(draw, IconBtn("cut", () => _ = _w.ExecFeatureAsync(CadSessionActionIds.ExtrudeCut, "Cut depth (m)", 0.1f, "height"), "cad.studio.tool.cut", "Cut"));
        AddDraft3dTool(draw, IconBtn("hole", () => _ = _w.ExecFeatureAsync(CadSessionActionIds.Hole, "Hole diameter (m)", 0.02f, "diameter"), "cad.studio.tool.hole", "Hole"));
        AddDraft3dTool(draw, IconBtn("fillet", () => _ = _w.ExecFeatureAsync(CadSessionActionIds.Fillet, "Fillet radius (m)", 0.01f, "radius"), "cad.studio.tool.fillet", "Fillet"));
        AddDraft3dTool(draw, IconBtn("sweep", () => _w.ExecCad(CadSessionActionIds.Sweep), "cad.studio.tool.sweep", "Sweep"));
        AddDraft3dTool(draw, IconBtn("loft", () => _w.ExecCad(CadSessionActionIds.Loft), "cad.studio.tool.loft", "Loft"));
        AddDraft3dTool(draw, IconBtn("shell", () => _ = _w.ExecFeatureAsync(CadSessionActionIds.Shell, "Shell thickness (m)", 0.01f, "distance"), "cad.studio.tool.shell", "Shell"));
        return draw;
    }

    public WrapPanel BuildInspectTools()
    {
        var inspect = ToolGroup();
        AddDraft3dTool(inspect, IconBtn("measure", _w.OnMeasure, "cad.studio.tool.measure", "Measure"));
        AddDraft3dTool(inspect, IconBtn("boolean", () => _w.ExecBoolean("subtract"), "cad.studio.tool.boolean", "Boolean"));
        AddDraft3dTool(inspect, IconBtn("mirror", () => _w.ExecCad(CadSessionActionIds.Symmetry), "cad.studio.tool.mirror", "Mirror"));
        AddDraft3dTool(inspect, IconBtn("array", () => _w.ExecCad(CadSessionActionIds.Clone), "cad.studio.tool.array", "Linear array"));
        AddDraft3dTool(inspect, _w.MoreDraft3dTools());
        return inspect;
    }

    public WrapPanel BuildDisplayTools()
    {
        var display = ToolGroup();
        AddDraft3dTool(display, IconBtn("wire", () => _w.SetDisplayMode(CadDraftDisplayMode.Wire), "cad.studio.toolbar.wire", "Wireframe"));
        AddDraft3dTool(display, IconBtn("hidden", () => _w.SetDisplayMode(CadDraftDisplayMode.Hidden), "cad.studio.toolbar.hidden", "Hidden line"));
        AddDraft3dTool(display, IconBtn("simple", () => _w.SetDisplayMode(CadDraftDisplayMode.Simple), "cad.studio.toolbar.simple", "Simple shade with edges"));
        AddDraft3dTool(display, IconBtn("shade", () => _w.SetDisplayMode(CadDraftDisplayMode.Shaded), "cad.studio.toolbar.shade", "Shaded"));
        AddDraft3dTool(display, IconBtn("edges", () => _w.SetDisplayMode(CadDraftDisplayMode.ShadedEdges), "cad.studio.toolbar.shadededges", "Shaded with edges"));
        _w._modeWalkabout = IconBtn("walk", _w.ToggleWalkabout, "cad.studio.render.walkabout.toolbar", "Raylib walkabout rendering");
        AddDraft3dTool(display, _w._modeWalkabout);
        return display;
    }

    public WrapPanel BuildViewTools()
    {
        var views = ToolGroup();
        AddDraft3dTool(views, IconBtn("top", () => _w.SetStandardView(CadStandardView.Top), "cad.studio.toolbar.top", "Top"));
        AddDraft3dTool(views, IconBtn("front", () => _w.SetStandardView(CadStandardView.Front), "cad.studio.toolbar.front", "Front"));
        AddDraft3dTool(views, IconBtn("right", () => _w.SetStandardView(CadStandardView.Right), "cad.studio.toolbar.right", "Right"));
        AddDraft3dTool(views, IconBtn("iso", () => _w.SetStandardView(CadStandardView.Iso), "cad.studio.toolbar.iso", "Iso"));
        AddDraft3dTool(views, IconBtn("quad", _w.ToggleDraft3DLayout, "cad.studio.toolbar.quad", "All views"));
        return views;
    }

    public StackPanel CreateDraftOptionsRow()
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

    public void FillDraftOptionsRow(Panel row)
    {
        AddUnitControls(row);
        AddSnapControls(row);
        AddGridControls(row);
        AddContinuousControl(row);
        AddLevelControls(row);
        AddIsolateLevelControl(row);
        AddAxisLockControls(row);
    }

    public void AddUnitControls(Panel row)
    {
        row.Children.Add(SectionLabel("Units"));
        _w._unitCombo = new ComboBox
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
        AgentProperties.SetId(_w._unitCombo, "cad.studio.units", AgentRoleNames.ComboBox);
        _w._unitCombo.SelectionChanged += OnUnitChanged;
        row.Children.Add(_w._unitCombo);
        row.Children.Add(Sep());
    }

    public void OnUnitChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_w._syncingDraftUi || _w._unitCombo.SelectedItem is not UnitChoice choice)
            return;
        _w._settings.Settings.DisplayUnit = choice.Id;
        _w.InvalidateDraftViews();
        _w.RefreshTitle();
    }

    public void AddSnapControls(Panel row)
    {
        row.Children.Add(SectionLabel("Snap"));
        _w._snapCheck = new CheckBox
        {
            Content = "Snap to grid",
            IsChecked = _w._settings.Settings.SnapToGrid,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 8, 0),
        };
        AgentProperties.SetId(_w._snapCheck, "cad.studio.snap", AgentRoleNames.CheckBox);
        _w._snapCheck.IsCheckedChanged += OnSnapChanged;
        row.Children.Add(_w._snapCheck);
    }

    public void OnSnapChanged(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_w._syncingDraftUi)
            return;
        _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetSnap,
            Snap = _w._snapCheck.IsChecked == true,
        });
        _w.InvalidateDraftViews();
    }

    public void AddGridControls(Panel row)
    {
        row.Children.Add(SectionLabel("Grid"));
        _w._gridCombo = new ComboBox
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
        AgentProperties.SetId(_w._gridCombo, "cad.studio.grid", AgentRoleNames.ComboBox);
        _w._gridCombo.SelectionChanged += OnGridChanged;
        row.Children.Add(_w._gridCombo);
        row.Children.Add(Sep());
    }

    public void OnGridChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_w._syncingDraftUi || _w._gridCombo.SelectedItem is not GridChoice g)
            return;
        _w._cad.Execute(new CadCommandDto
        {
            ActionId = CadSessionActionIds.SetGrid,
            GridStep = g.Step,
        });
        _w.InvalidateDraftViews();
    }

    public void AddContinuousControl(Panel row)
    {
        _w._continuousCheck = new CheckBox
        {
            Content = "Continuous",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 8, 0),
        };
        _w._planTools.Add(_w._continuousCheck);
        _w._planOptions.Add(_w._continuousCheck);
        ToolTip.SetTip(_w._continuousCheck, "Line: chain from the last endpoint (Esc ends)");
        AgentProperties.SetId(_w._continuousCheck, "cad.studio.continuous", AgentRoleNames.CheckBox);
        _w._continuousCheck.IsCheckedChanged += OnContinuousChanged;
        row.Children.Add(_w._continuousCheck);
    }

    public void OnContinuousChanged(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_w._syncingDraftUi)
            return;
        _w._tools.ContinuousLine = _w._continuousCheck.IsChecked == true;
        _w._settings.Settings.ContinuousLine = _w._tools.ContinuousLine;
        _w._settings.Save();
        _w.SyncCommandHint();
    }

    public void AddLevelControls(Panel row)
    {
        var levelLabel = SectionLabel("Level");
        _w._planOptions.Add(levelLabel);
        row.Children.Add(levelLabel);
        _w._elevationBox = new NumericUpDown
        {
            Width = 112,
            Minimum = -1000,
            Maximum = 1000,
            Increment = 0.5m,
            FormatString = "0.##",
            VerticalAlignment = VerticalAlignment.Center,
        };
        AgentProperties.SetId(_w._elevationBox, "cad.studio.elevation", AgentRoleNames.TextBox);
        ToolTip.SetTip(_w._elevationBox, "Drawing plane elevation (world Y)");
        _w._elevationBox.ValueChanged += OnElevationChanged;
        row.Children.Add(_w._elevationBox);
        _w._planOptions.Add(_w._elevationBox);
        var up = Btn("+1", () => _w.NudgeElevation(1f), "cad.studio.elevation.up", "Next level / +1 m");
        var down = Btn("−1", () => _w.NudgeElevation(-1f), "cad.studio.elevation.down", "Previous level / −1 m");
        var zero = Btn("0", () => _w.SetElevation(0f), "cad.studio.elevation.zero");
        _w._planOptions.Add(up);
        _w._planOptions.Add(down);
        _w._planOptions.Add(zero);
        row.Children.Add(up);
        row.Children.Add(down);
        row.Children.Add(zero);
    }

    public void OnElevationChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        if (_w._syncingDraftUi || e.NewValue is null)
            return;
        _w._settings.Settings.DrawElevation = (float)e.NewValue.Value;
        _w.InvalidateDraftViews();
        _w.RefreshTitle();
    }

    public void AddIsolateLevelControl(Panel row)
    {
        _w._isolateCheck = new CheckBox
        {
            Content = "Isolate level",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 8, 0),
        };
        ToolTip.SetTip(_w._isolateCheck, "Plan view: hide entities away from the current level. Draft 3D always shows the model.");
        AgentProperties.SetId(_w._isolateCheck, "cad.studio.isolate", AgentRoleNames.CheckBox);
        _w._isolateCheck.IsCheckedChanged += OnIsolateLevelChanged;
        row.Children.Add(_w._isolateCheck);
        _w._planOptions.Add(_w._isolateCheck);
        row.Children.Add(Sep());
    }

    public void OnIsolateLevelChanged(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_w._syncingDraftUi)
            return;
        _w._settings.Settings.IsolateLevel = _w._isolateCheck.IsChecked == true;
        _w._cadEditor.DraftViewport.Fit();
        _w.InvalidateDraftViews();
        _w.RefreshTitle();
    }

    public void AddAxisLockControls(Panel row)
    {
        row.Children.Add(SectionLabel("Axis lock"));
        _w._lockNone = _w.AxisLockBtn("Free", "none", "cad.studio.axis.none");
        _w._lockX = _w.AxisLockBtn("X", "x", "cad.studio.axis.x");
        _w._lockY = _w.AxisLockBtn("Y", "y", "cad.studio.axis.y");
        _w._lockZ = _w.AxisLockBtn("Z", "z", "cad.studio.axis.z");
        row.Children.Add(_w._lockNone);
        row.Children.Add(_w._lockX);
        row.Children.Add(_w._lockY);
        row.Children.Add(_w._lockZ);
    }

    public static TextBlock ManagerTitle(string text) => new()
    {
        Text = text,
        FontWeight = FontWeight.Medium,
        FontSize = 11,
        Margin = new Thickness(4, 4, 4, 2),
        Foreground = GraphicalProfile.MutedBrush,
    };

    public Button AxisLockBtn(string label, string axis, string agentId)
    {
        var b = CompactBtn(label, () =>
        {
            _w._cad.Execute(new CadCommandDto
            {
                ActionId = CadSessionActionIds.SetAxisLock,
                Kind = axis,
            });
            _w.SyncDraftOptionsUi();
            _w.InvalidateDraftViews();
        }, agentId, $"Lock move to {axis} axis");
        return b;
    }

    public void SyncDraftOptionsUi()
    {
        if (_w._snapCheck is null
            || _w._gridCombo is null
            || _w._unitCombo is null
            || _w._continuousCheck is null
            || _w._elevationBox is null
            || _w._isolateCheck is null)
            return;

        _w._syncingDraftUi = true;
        try
        {
            if (_w._unitCombo.ItemsSource is IEnumerable<UnitChoice> units)
            {
                _w._unitCombo.SelectedItem = units.FirstOrDefault(
                    unit => string.Equals(
                        unit.Id,
                        _w._settings.Settings.DisplayUnit,
                        StringComparison.OrdinalIgnoreCase))
                    ?? units.FirstOrDefault();
            }

            _w._snapCheck.IsChecked = _w._settings.Settings.SnapToGrid;
            _w._continuousCheck.IsChecked = _w._settings.Settings.ContinuousLine;
            _w._tools.ContinuousLine = _w._settings.Settings.ContinuousLine;
            _w._elevationBox.Value = (decimal)_w._settings.Settings.DrawElevation;
            _w._isolateCheck.IsChecked = _w._settings.Settings.IsolateLevel;
            var step = _w._settings.Settings.GridStep;
            if (_w._gridCombo.ItemsSource is IEnumerable<GridChoice> choices)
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
                    _w._gridCombo.SelectedItem = match;
                else if (_w._gridCombo.SelectedItem is null)
                    _w._gridCombo.SelectedIndex = 2;
            }

            var axis = _w._settings.Settings.AxisLock.Trim().ToLowerInvariant();
            StyleAxis(_w._lockNone, axis is "none" or "");
            StyleAxis(_w._lockX, axis == "x");
            StyleAxis(_w._lockY, axis == "y");
            StyleAxis(_w._lockZ, axis == "z");
        }
        finally
        {
            _w._syncingDraftUi = false;
        }
    }

    public static void StyleAxis(Button b, bool on)
    {
        b.FontWeight = on ? FontWeight.Bold : FontWeight.Normal;
        b.Background = on ? GraphicalProfile.AccentFillBrush : GraphicalProfile.RaisedBrush;
        b.Foreground = on ? GraphicalProfile.OnAccentFillBrush : GraphicalProfile.TextBrush;
    }

    public static TextBlock SectionLabel(string text) => new()
    {
        Text = text,
        FontSize = 11,
        FontWeight = FontWeight.SemiBold,
        Opacity = 0.65,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(4, 0, 6, 0),
        Foreground = GraphicalProfile.MutedBrush,
    };

    public static Button Btn(string text, Action action, string agentId, string? tip = null)
    {
        var b = new Button { Content = text, Padding = new Thickness(10, 4), Margin = new Thickness(0, 2) };
        AgentProperties.SetId(b, agentId, AgentRoleNames.Button);
        if (tip is not null)
            ToolTip.SetTip(b, tip);
        b.Click += (_, _) => action();
        return b;
    }

    public static Button CompactBtn(string text, Action action, string agentId, string? tip = null)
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

    public static Button IconBtn(string icon, Action action, string agentId, string tip)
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

    public static Button BannerIcon(string icon, Action action, string agentId, string tip)
    {
        var button = IconBtn(icon, action, agentId, tip);
        button.Background = Brushes.Transparent;
        button.Foreground = GraphicalProfile.OnAccentFillBrush;
        StudioIcons.Tint(button.Content as Control, button.Foreground);
        return button;
    }

    public Button ToolIcon(string icon, string tool, Action action, string agentId, string tip)
    {
        var button = IconBtn(icon, action, agentId, tip);
        _w._toolButtons[tool] = button;
        return button;
    }

    public static WrapPanel ToolGroup() => new()
    {
        Orientation = Orientation.Horizontal,
        ItemWidth = 30,
    };

    public static Control GroupRule() => new Border
    {
        Height = 1,
        Margin = new Thickness(4, 3),
        Background = GraphicalProfile.BorderBrush,
        Opacity = 0.7,
    };

    public Control MoreDraft3dTools()
    {
        var more = IconBtn("more", () => { }, "cad.studio.tool.more", "Revolve, boolean, mirror, array, chamfer, and mannequin");
        more.Flyout = new MenuFlyout
        {
            Items =
            {
                FlyoutCmd("Revolve", () => _w.ExecCad(CadSessionActionIds.Revolve)),
                FlyoutCmd("Sweep", () => _w.ExecCad(CadSessionActionIds.Sweep)),
                FlyoutCmd("Loft", () => _w.ExecCad(CadSessionActionIds.Loft)),
                FlyoutCmd("Shell", () => _ = _w.ExecFeatureAsync(CadSessionActionIds.Shell, "Shell thickness (m)", 0.01f, "distance")),
                FlyoutCmd("Chamfer", () => _ = _w.ExecFeatureAsync(CadSessionActionIds.Chamfer, "Chamfer distance (m)", 0.01f, "distance")),
                FlyoutCmd("Boolean subtract", () => _w.ExecBoolean("subtract")),
                FlyoutCmd("Boolean union", () => _w.ExecBoolean("union")),
                FlyoutCmd("Boolean intersect", () => _w.ExecBoolean("intersect")),
                FlyoutCmd("Mirror", () => _w.ExecCad(CadSessionActionIds.Symmetry)),
                FlyoutCmd("Linear array", () => _w.ExecCad(CadSessionActionIds.Clone)),
                FlyoutCmd("Polar array", () => _ = _w.ExecFeatureAsync(CadSessionActionIds.PolarArray, "Polar array count", 6f, "count")),
                FlyoutCmd("Copy", () => _w.ExecCad(CadSessionActionIds.Copy)),
                FlyoutCmd("Rotate", () => _ = _w.ExecFeatureAsync(CadSessionActionIds.Rotate, "Rotate degrees", 90f, "degrees")),
                FlyoutCmd("Scale", () => _ = _w.ExecFeatureAsync(CadSessionActionIds.Scale, "Scale factor", 2f, "factor")),
                FlyoutCmd("Offset", () => _ = _w.ExecFeatureAsync(CadSessionActionIds.Offset, "Offset distance (m)", 0.1f, "distance")),
                FlyoutCmd("Instance", () => _w.ExecCad(CadSessionActionIds.Instance)),
                FlyoutCmd("Connect", () => _w.ExecCad(CadSessionActionIds.Connect)),
                FlyoutCmd("Mannequin", () => _w.ExecCad(CadSessionActionIds.AddMannequin)),
                FlyoutCmd("Sit", () => _w.ExecCadPose("sit")),
                FlyoutCmd("Stand", () => _w.ExecCadPose("stand")),
            },
        };
        more.Click += (_, _) => more.Flyout?.ShowAt(more);
        return more;
    }

    public static MenuItem FlyoutCmd(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    public void StyleActiveTool()
    {
        var active = _w._dispatcher.ActiveTool.ToString().ToLowerInvariant();
        foreach (var (tool, button) in _w._toolButtons)
            StyleMode(button, string.Equals(tool, active, StringComparison.OrdinalIgnoreCase));
    }

    public Button ModeBtn(string label, StudioWorkspace workspace, string agentId, string tip) =>
        CompactBtn(label, () => _w.SetStudioWorkspace(workspace), agentId, tip);

    public static MenuItem MenuCmd(string header, Action action, string agentId, KeyGesture? gesture = null)
    {
        var item = new MenuItem { Header = header, InputGesture = gesture };
        AgentProperties.SetId(item, agentId);
        item.Click += (_, _) => action();
        return item;
    }

    public void AddPlanTool(Panel row, Control tool)
    {
        _w._planTools.Add(tool);
        row.Children.Add(tool);
    }

    public void AddDraft3dTool(Panel row, Control tool)
    {
        _w._draft3dTools.Add(tool);
        row.Children.Add(tool);
    }

    public void AddModelTool(Panel row, Control tool)
    {
        _w._modelTools.Add(tool);
        row.Children.Add(tool);
    }

    public void AddStageTool(Panel row, Control tool)
    {
        _w._stageTools.Add(tool);
        row.Children.Add(tool);
    }

    public void AddRenderingTool(Panel row, Control tool)
    {
        _w._renderingTools.Add(tool);
        row.Children.Add(tool);
    }

    public static void StyleMode(Button button, bool on)
    {
        if (button is null)
            return;
        button.FontWeight = on ? FontWeight.Bold : FontWeight.Normal;
        button.Background = on ? GraphicalProfile.AccentFillBrush : GraphicalProfile.RaisedBrush;
        button.Foreground = on ? GraphicalProfile.OnAccentFillBrush : GraphicalProfile.TextBrush;
        StudioIcons.Tint(button.Content as Control, button.Foreground);
    }

    public static Control Sep() => new Border
    {
        Width = 1,
        Height = 18,
        Margin = new Thickness(4, 0),
        Background = GraphicalProfile.BorderBrush,
        Opacity = 0.7,
        VerticalAlignment = VerticalAlignment.Center,
    };

    sealed record UnitChoice(string Id, string Label)
    {
        public override string ToString() => Label;
    }

    sealed record GridChoice(float Step, string Label)
    {
        public override string ToString() => Label;
    }

}
