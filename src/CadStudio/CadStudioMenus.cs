using Avalonia.Controls;
using Avalonia.Input;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.Cad.Core;
using Novolis.Avalonia.Cad.Session;
using Novolis.Avalonia.Cad.Ui;
using Novolis.Cad.Primitives;

namespace CadStudio;

/// <summary>Studio menu bar. Commands stay on the window host.</summary>
internal sealed class CadStudioMenus
{
    private readonly MainWindow _host;
    private MenuItem _recentMenu = null!;

    public CadStudioMenus(MainWindow host) => _host = host;

    public Control ExportPhysBtn { get; private set; } = null!;
    public Control DumpBtn { get; private set; } = null!;
    public Control UndoBtn { get; private set; } = null!;
    public Control RedoBtn { get; private set; } = null!;
    public Control DeleteBtn { get; private set; } = null!;
    public Control IsolateSubgraphBtn { get; private set; } = null!;
    public Control IsolateSpaceBtn { get; private set; } = null!;
    public Control CommitWorkingSetBtn { get; private set; } = null!;
    public Control BridgeBtn { get; private set; } = null!;

    public Menu Build()
    {
        var menu = new Menu { Margin = new Avalonia.Thickness(4, 2, 4, 0) };
        AgentProperties.SetId(menu, "cad.studio.menu");
        menu.Items.Add(BuildFileMenu());
        menu.Items.Add(BuildEditMenu());
        menu.Items.Add(BuildCreateMenu());
        menu.Items.Add(BuildModifyMenu());
        menu.Items.Add(BuildIsolateMenu());
        menu.Items.Add(BuildViewMenu());
        menu.Items.Add(BuildRenderMenu());
        menu.Items.Add(BuildViewsMenu());
        return menu;
    }

    private MenuItem BuildFileMenu()
    {
        var file = new MenuItem { Header = "File" };
        file.Items.Add(CadStudioUi.MenuCmd("New", () => _ = _host.OnNewAsync(), "cad.studio.tool.new", new KeyGesture(Key.N, KeyModifiers.Control)));
        file.Items.Add(CadStudioUi.MenuCmd("Open…", () => _ = _host.OnOpenAsync(), "cad.studio.tool.open", new KeyGesture(Key.O, KeyModifiers.Control)));
        _recentMenu = new MenuItem { Header = "Open Recent" };
        AgentProperties.SetId(_recentMenu, "cad.studio.tool.openRecent");
        file.Items.Add(_recentMenu);
        file.Items.Add(CadStudioUi.MenuCmd("Save", _host.OnSave, "cad.studio.tool.save", new KeyGesture(Key.S, KeyModifiers.Control)));
        file.Items.Add(CadStudioUi.MenuCmd("Save As…", () => _ = _host.OnSaveAsAsync(), "cad.studio.tool.saveAs", new KeyGesture(Key.S, KeyModifiers.Control | KeyModifiers.Shift)));
        file.Items.Add(CadStudioUi.MenuCmd("Reload", _host.OnReload, "cad.studio.tool.reload", new KeyGesture(Key.F5)));
        file.SubmenuOpened += (_, _) => RefreshRecentMenu();
        RefreshRecentMenu();
        file.Items.Add(new Separator());
        file.Items.Add(CadStudioUi.MenuCmd("Insert unit…", () => _ = _host.OnInsertUnitAsync(), "cad.studio.tool.insert"));
        file.Items.Add(CadStudioUi.MenuCmd("Insert reference…", () => _ = _host.OnInsertReferenceAsync(), "cad.studio.tool.insertReference"));
        file.Items.Add(CadStudioUi.MenuCmd("Open reference", _host.OnOpenReference, "cad.studio.tool.openReference"));
        file.Items.Add(CadStudioUi.MenuCmd("Reload references", _host.OnReloadReferences, "cad.studio.tool.reloadReferences"));
        file.Items.Add(CadStudioUi.MenuCmd("References…", () => _ = CadReferenceBrowser.BrowseAsync(_host, _host.Document, _host.SetStudioWorkspace, _host.Feedback), "cad.studio.tool.references"));
        file.Items.Add(new Separator());
        file.Items.Add(CadStudioUi.MenuCmd("Import DXF…", () => _ = _host.OnImportDxfAsync(), "cad.studio.import.dxf"));
        file.Items.Add(CadStudioUi.MenuCmd("Import STL…", () => _ = _host.OnImportMeshAsync(CadSessionActionIds.ImportStl, "stl", "STL mesh"), "cad.studio.import.stl"));
        file.Items.Add(CadStudioUi.MenuCmd("Import OBJ…", () => _ = _host.OnImportMeshAsync(CadSessionActionIds.ImportObj, "obj", "Wavefront OBJ"), "cad.studio.import.obj"));
        file.Items.Add(CadStudioUi.MenuCmd("Import STEP…", () => _ = _host.OnImportMeshAsync(CadSessionActionIds.ImportStep, "step", "STEP"), "cad.studio.import.step"));
        file.Items.Add(CadStudioUi.MenuCmd("Export DXF…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportDxf, "dxf", "DXF"), "cad.studio.export.dxf"));
        file.Items.Add(CadStudioUi.MenuCmd("Export STL…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportStl, "stl", "STL mesh"), "cad.studio.export.stl"));
        file.Items.Add(CadStudioUi.MenuCmd("Export OBJ…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportObj, "obj", "Wavefront OBJ"), "cad.studio.export.obj"));
        file.Items.Add(CadStudioUi.MenuCmd("Export STEP…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportStep, "step", "STEP"), "cad.studio.export.step"));
        ExportPhysBtn = CadStudioUi.MenuCmd("Export Phys…", () => _ = _host.OnExportPhysAsync(), "cad.studio.tool.exportPhys");
        DumpBtn = CadStudioUi.MenuCmd("Dump…", () => _ = _host.OnDumpArtifactsAsync(), "cad.studio.tool.dump");
        file.Items.Add(ExportPhysBtn);
        file.Items.Add(DumpBtn);
        file.Items.Add(CadStudioUi.MenuCmd("Export Scene…", () => _ = _host.OnExportSceneAsync(), "cad.studio.exportScene"));
        file.Items.Add(CadStudioUi.MenuCmd("Open in 4D Studio", _host.OnOpenInFourD, "cad.studio.openFourD"));
        file.Items.Add(CadStudioUi.MenuCmd("Open Asset Studio", _host.OnOpenAssetStudio, "cad.studio.openAssetStudio"));
        return file;
    }

    private void RefreshRecentMenu()
    {
        _recentMenu.Items.Clear();
        var paths = _host._settings.RecentDocuments();
        if (paths.Count == 0)
        {
            var empty = new MenuItem { Header = "No recent files", IsEnabled = false };
            AgentProperties.SetId(empty, "cad.studio.recent.empty");
            _recentMenu.Items.Add(empty);
            return;
        }

        for (var i = 0; i < paths.Count; i++)
        {
            var path = paths[i];
            var item = CadStudioUi.MenuCmd(
                CadStudioRecentFiles.MenuHeader(path, paths),
                () => _ = _host.OnOpenRecentAsync(path),
                $"cad.studio.recent.{i}");
            ToolTip.SetTip(item, path);
            _recentMenu.Items.Add(item);
        }

        _recentMenu.Items.Add(new Separator());
        _recentMenu.Items.Add(CadStudioUi.MenuCmd("Clear Recent", _host.OnClearRecent, "cad.studio.tool.clearRecent"));
    }

    private MenuItem BuildEditMenu()
    {
        var edit = new MenuItem { Header = "Edit" };
        UndoBtn = CadStudioUi.MenuCmd("Undo", _host.OnUndo, "cad.studio.undo", new KeyGesture(Key.Z, KeyModifiers.Control));
        RedoBtn = CadStudioUi.MenuCmd("Redo", _host.OnRedo, "cad.studio.redo", new KeyGesture(Key.Y, KeyModifiers.Control));
        DeleteBtn = CadStudioUi.MenuCmd("Delete", _host.OnDelete, "cad.studio.delete", new KeyGesture(Key.Delete));
        edit.Items.Add(UndoBtn);
        edit.Items.Add(RedoBtn);
        edit.Items.Add(DeleteBtn);
        edit.Items.Add(CadStudioUi.MenuCmd("Assembly positions…",
            () => _ = new AssemblyPositions(_host._cad).ShowDialog(_host), "cad.studio.assembly.positions"));
        edit.Items.Add(new Separator());
        edit.Items.Add(CadStudioUi.MenuCmd("Hide", _host.OnHide, "cad.studio.hide", new KeyGesture(Key.H)));
        edit.Items.Add(CadStudioUi.MenuCmd("Show", _host.OnShow, "cad.studio.show", new KeyGesture(Key.H, KeyModifiers.Shift)));
        edit.Items.Add(CadStudioUi.MenuCmd("Rename", _host.OnRename, "cad.studio.rename", new KeyGesture(Key.F2)));
        return edit;
    }

    private MenuItem BuildIsolateMenu()
    {
        var isolate = new MenuItem { Header = "Isolate" };
        IsolateSubgraphBtn = CadStudioUi.MenuCmd("Isolate subgraph", _host.OnIsolateSubgraph, "cad.studio.isolate.subgraph");
        IsolateSpaceBtn = CadStudioUi.MenuCmd("Isolate space", _host.OnIsolateSpace, "cad.studio.isolate.space");
        CommitWorkingSetBtn = CadStudioUi.MenuCmd("Apply to model", _host.OnCommitWorkingSet, "cad.studio.isolate.commit");
        isolate.Items.Add(CadStudioUi.MenuCmd("Isolate objects", _host.OnIsolateObjects, "cad.studio.isolate.objects"));
        isolate.Items.Add(CadStudioUi.MenuCmd("End isolate", _host.OnEndIsolateObjects, "cad.studio.isolate.endObjects"));
        isolate.Items.Add(new Separator());
        isolate.Items.Add(IsolateSubgraphBtn);
        isolate.Items.Add(IsolateSpaceBtn);
        isolate.Items.Add(CadStudioUi.MenuCmd("Isolate as file", _host.OnIsolateAsFile, "cad.studio.isolate.asFile"));
        isolate.Items.Add(CadStudioUi.MenuCmd("Include support", _host.OnIncludeSupport, "cad.studio.isolate.support"));
        isolate.Items.Add(CommitWorkingSetBtn);
        isolate.Items.Add(CadStudioUi.MenuCmd("Leave isolation", _host.OnLeaveWorkingSet, "cad.studio.isolate.leave"));
        return isolate;
    }

    private MenuItem BuildCreateMenu()
    {
        var create = new MenuItem { Header = "Create" };
        create.Items.Add(CadStudioUi.MenuCmd("Line", () => _host.ExecTool("line"), "cad.studio.create.line"));
        create.Items.Add(CadStudioUi.MenuCmd("Circle", () => _host.ExecTool("circle"), "cad.studio.create.circle"));
        create.Items.Add(CadStudioUi.MenuCmd("Arc", () => _host.ExecTool("arc"), "cad.studio.create.arc"));
        create.Items.Add(CadStudioUi.MenuCmd("Rectangle", () => _host.ExecTool("rect"), "cad.studio.create.rect"));
        create.Items.Add(CadStudioUi.MenuCmd("Polyline", () => _host.ExecTool("polyline"), "cad.studio.create.polyline"));
        create.Items.Add(CadStudioUi.MenuCmd("Spline", () => _host.ExecTool("spline"), "cad.studio.create.spline"));
        create.Items.Add(CadStudioUi.MenuCmd("Wall", () => _host.ExecTool("wall"), "cad.studio.create.wall"));
        create.Items.Add(new Separator());
        create.Items.Add(CadStudioUi.MenuCmd("Box", () => _host.ExecPrompt("Box(1,1,1)"), "cad.studio.create.box"));
        create.Items.Add(CadStudioUi.MenuCmd("Cylinder", () => _host.ExecPrompt("Cylinder(0.5,1)"), "cad.studio.create.cylinder"));
        create.Items.Add(CadStudioUi.MenuCmd("Sphere", () => _host.ExecPrompt("Sphere(0.5)"), "cad.studio.create.sphere"));
        create.Items.Add(CadStudioUi.MenuCmd("Cone", () => _host.ExecPrompt("Cone(0.5,1)"), "cad.studio.create.cone"));
        create.Items.Add(CadStudioUi.MenuCmd("Tube", () => _host.ExecPrompt("Tube(0.5,0.35,1)"), "cad.studio.create.tube"));
        create.Items.Add(CadStudioUi.MenuCmd("Wedge", () => _host.ExecPrompt("Wedge(1,1,1)"), "cad.studio.create.wedge"));
        create.Items.Add(new Separator());
        create.Items.Add(CadStudioUi.MenuCmd("Sketch", () => _host.ExecCad(CadSessionActionIds.AddSketch), "cad.studio.create.sketch"));
        create.Items.Add(CadStudioUi.MenuCmd("Mannequin", () => _host.ExecCad(CadSessionActionIds.AddMannequin), "cad.studio.create.mannequin"));
        return create;
    }

    private MenuItem BuildModifyMenu()
    {
        var modify = new MenuItem { Header = "Modify" };
        modify.Items.Add(CadStudioUi.MenuCmd("Select", () => _host.ExecTool("select"), "cad.studio.modify.select", new KeyGesture(Key.V)));
        modify.Items.Add(CadStudioUi.MenuCmd("Object selection", () => _host.SetSelectionMode(CadSelectionMode.Object), "cad.studio.modify.select.object"));
        modify.Items.Add(CadStudioUi.MenuCmd("Point selection", () => _host.SetSelectionMode(CadSelectionMode.Vertex), "cad.studio.modify.select.point"));
        modify.Items.Add(CadStudioUi.MenuCmd("Edge selection", () => _host.SetSelectionMode(CadSelectionMode.Edge), "cad.studio.modify.select.edge"));
        modify.Items.Add(CadStudioUi.MenuCmd("Face selection", () => _host.SetSelectionMode(CadSelectionMode.Face), "cad.studio.modify.select.face"));
        modify.Items.Add(CadStudioUi.MenuCmd("Move", () => _host.ExecTool("move"), "cad.studio.modify.move", new KeyGesture(Key.E)));
        modify.Items.Add(CadStudioUi.MenuCmd("Move by distance…", () => _ = _host.OnMoveByDistanceAsync(), "cad.studio.modify.moveDistance"));
        modify.Items.Add(CadStudioUi.MenuCmd("Align…", () => _ = _host.OnAlignAsync(), "cad.studio.modify.align"));
        modify.Items.Add(CadStudioUi.MenuCmd("Copy", () => _host.ExecCad(CadSessionActionIds.Copy), "cad.studio.modify.copy", new KeyGesture(Key.D, KeyModifiers.Control)));
        modify.Items.Add(CadStudioUi.MenuCmd("Rotate", () => _ = _host.ExecFeatureAsync(CadSessionActionIds.Rotate, "Rotate degrees", 90f, "degrees"), "cad.studio.modify.rotate"));
        modify.Items.Add(CadStudioUi.MenuCmd("Scale", () => _ = _host.ExecFeatureAsync(CadSessionActionIds.Scale, "Scale factor", 2f, "factor"), "cad.studio.modify.scale"));
        modify.Items.Add(new Separator());
        modify.Items.Add(CadStudioUi.MenuCmd("Offset", () => _ = _host.ExecFeatureAsync(CadSessionActionIds.Offset, "Offset distance (m)", 0.1f, "distance"), "cad.studio.modify.offset"));
        modify.Items.Add(CadStudioUi.MenuCmd("Trim", () => _host.ExecCad(CadSessionActionIds.Trim), "cad.studio.modify.trim"));
        modify.Items.Add(CadStudioUi.MenuCmd("Extend", () => _host.ExecCad(CadSessionActionIds.Extend), "cad.studio.modify.extend"));
        modify.Items.Add(new Separator());
        modify.Items.Add(CadStudioUi.MenuCmd("Extrude", () => _ = _host.ExecFeatureAsync(CadSessionActionIds.ExtrudeProfile, "Extrude height (m)", 2.4f, "height"), "cad.studio.modify.extrude"));
        modify.Items.Add(CadStudioUi.MenuCmd("Cut", () => _ = _host.ExecFeatureAsync(CadSessionActionIds.ExtrudeCut, "Cut depth (m)", 0.1f, "height"), "cad.studio.modify.cut"));
        modify.Items.Add(CadStudioUi.MenuCmd("Revolve", () => _host.ExecCad(CadSessionActionIds.Revolve), "cad.studio.modify.revolve"));
        modify.Items.Add(CadStudioUi.MenuCmd("Hole", () => _ = _host.ExecFeatureAsync(CadSessionActionIds.Hole, "Hole diameter (m)", 0.02f, "diameter"), "cad.studio.modify.hole"));
        modify.Items.Add(CadStudioUi.MenuCmd("Paint face…", () => _ = _host.OnPaintFaceAsync(), "cad.studio.modify.paint"));
        modify.Items.Add(CadStudioUi.MenuCmd("Decal…", () => _ = _host.OnDecalAsync(), "cad.studio.modify.decal"));
        modify.Items.Add(CadStudioUi.MenuCmd("Fillet", () => _ = _host.ExecFeatureAsync(CadSessionActionIds.Fillet, "Fillet radius (m)", 0.01f, "radius"), "cad.studio.modify.fillet"));
        modify.Items.Add(CadStudioUi.MenuCmd("Chamfer", () => _ = _host.ExecFeatureAsync(CadSessionActionIds.Chamfer, "Chamfer distance (m)", 0.01f, "distance"), "cad.studio.modify.chamfer"));
        modify.Items.Add(CadStudioUi.MenuCmd("Sweep", () => _host.ExecCad(CadSessionActionIds.Sweep), "cad.studio.modify.sweep"));
        modify.Items.Add(CadStudioUi.MenuCmd("Loft", () => _host.ExecCad(CadSessionActionIds.Loft), "cad.studio.modify.loft"));
        modify.Items.Add(CadStudioUi.MenuCmd("Shell", () => _ = _host.ExecFeatureAsync(CadSessionActionIds.Shell, "Shell thickness (m)", 0.01f, "distance"), "cad.studio.modify.shell"));
        modify.Items.Add(new Separator());
        modify.Items.Add(CadStudioUi.MenuCmd("Boolean subtract", () => _host.ExecBoolean("subtract"), "cad.studio.modify.subtract"));
        modify.Items.Add(CadStudioUi.MenuCmd("Boolean union", () => _host.ExecBoolean("union"), "cad.studio.modify.union"));
        modify.Items.Add(CadStudioUi.MenuCmd("Boolean intersect", () => _host.ExecBoolean("intersect"), "cad.studio.modify.intersect"));
        modify.Items.Add(CadStudioUi.MenuCmd("Mirror", () => _host.ExecCad(CadSessionActionIds.Symmetry), "cad.studio.modify.mirror"));
        modify.Items.Add(CadStudioUi.MenuCmd("Linear array", () => _host.ExecCad(CadSessionActionIds.Clone), "cad.studio.modify.clone"));
        modify.Items.Add(CadStudioUi.MenuCmd("Polar array", () => _ = _host.ExecFeatureAsync(CadSessionActionIds.PolarArray, "Polar array count", 6f, "count"), "cad.studio.modify.polar"));
        modify.Items.Add(CadStudioUi.MenuCmd("Instance", () => _host.ExecCad(CadSessionActionIds.Instance), "cad.studio.modify.instance"));
        modify.Items.Add(CadStudioUi.MenuCmd("Connect", () => _host.ExecCad(CadSessionActionIds.Connect), "cad.studio.modify.connect"));
        modify.Items.Add(CadStudioUi.MenuCmd("Split", () => _host.ExecCad(CadSessionActionIds.Split), "cad.studio.modify.split"));
        modify.Items.Add(CadStudioUi.MenuCmd("Bridge", () => _host.ExecCad(CadSessionActionIds.Bridge), "cad.studio.modify.bridge"));
        modify.Items.Add(CadStudioUi.MenuCmd("Measure", _host.OnMeasure, "cad.studio.modify.measure", new KeyGesture(Key.M)));
        modify.Items.Add(new Separator());
        modify.Items.Add(CadStudioUi.MenuCmd("Weld", () => _host.ExecCad(CadSessionActionIds.Weld), "cad.studio.modify.weld"));
        modify.Items.Add(CadStudioUi.MenuCmd("Optimize", () => _host.ExecCad(CadSessionActionIds.Optimize), "cad.studio.modify.optimize"));
        modify.Items.Add(CadStudioUi.MenuCmd("Mesh from solid", () => _host.ExecCad(CadSessionActionIds.MeshFromSolid), "cad.studio.modify.mesh"));
        modify.Items.Add(CadStudioUi.MenuCmd("Group", () => _host.ExecCad(CadSessionActionIds.Group), "cad.studio.modify.group", new KeyGesture(Key.G, KeyModifiers.Alt)));
        modify.Items.Add(CadStudioUi.MenuCmd("Ungroup", () => _host.ExecCad(CadSessionActionIds.Ungroup), "cad.studio.modify.ungroup", new KeyGesture(Key.G, KeyModifiers.Alt | KeyModifiers.Shift)));
        modify.Items.Add(CadStudioUi.MenuCmd("Move out", () => _host.ExecCad(CadSessionActionIds.MoveOut), "cad.studio.modify.moveOut"));
        modify.Items.Add(CadStudioUi.MenuCmd("Select children", () => _host.ExecCad(CadSessionActionIds.SelectChildren), "cad.studio.modify.selectChildren"));
        modify.Items.Add(new Separator());
        modify.Items.Add(CadStudioUi.MenuCmd("Slope", () => _host.ExecCad(CadSessionActionIds.Slope), "cad.studio.modify.slope"));
        modify.Items.Add(CadStudioUi.MenuCmd("Column", () => _host.ExecCad(CadSessionActionIds.Column), "cad.studio.modify.column"));
        return modify;
    }

    private MenuItem BuildViewMenu()
    {
        var view = new MenuItem { Header = "View" };
        view.Items.Add(CadStudioUi.MenuCmd("Fit", _host.FitActiveView, "cad.studio.fit", new KeyGesture(Key.F)));
        view.Items.Add(CadStudioUi.MenuCmd("Frame selection", _host.FrameSelection, "cad.studio.frame", new KeyGesture(Key.F, KeyModifiers.Shift)));
        view.Items.Add(CadStudioUi.MenuCmd("Top", () => _host.SetStandardView(CadStandardView.Top), "cad.studio.view.top"));
        view.Items.Add(CadStudioUi.MenuCmd("Bottom", () => _host.SetStandardView(CadStandardView.Bottom), "cad.studio.view.bottom"));
        view.Items.Add(CadStudioUi.MenuCmd("Front", () => _host.SetStandardView(CadStandardView.Front), "cad.studio.view.front"));
        view.Items.Add(CadStudioUi.MenuCmd("Back", () => _host.SetStandardView(CadStandardView.Back), "cad.studio.view.back"));
        view.Items.Add(CadStudioUi.MenuCmd("Left", () => _host.SetStandardView(CadStandardView.Left), "cad.studio.view.left"));
        view.Items.Add(CadStudioUi.MenuCmd("Right", () => _host.SetStandardView(CadStandardView.Right), "cad.studio.view.right"));
        view.Items.Add(CadStudioUi.MenuCmd("Iso", () => _host.SetStandardView(CadStandardView.Iso), "cad.studio.view.iso"));
        view.Items.Add(CadStudioUi.MenuCmd("All views", _host.ToggleDraft3DLayout, "cad.studio.view.quad"));
        view.Items.Add(new Separator());
        view.Items.Add(CadStudioUi.MenuCmd("Wireframe", () => _host.SetDisplayMode(CadDraftDisplayMode.Wire), "cad.studio.view.wire"));
        view.Items.Add(CadStudioUi.MenuCmd("Hidden line", () => _host.SetDisplayMode(CadDraftDisplayMode.Hidden), "cad.studio.view.hidden"));
        view.Items.Add(CadStudioUi.MenuCmd("Simple shade", () => _host.SetDisplayMode(CadDraftDisplayMode.Simple), "cad.studio.view.simple"));
        view.Items.Add(CadStudioUi.MenuCmd("Shaded", () => _host.SetDisplayMode(CadDraftDisplayMode.Shaded), "cad.studio.view.shaded"));
        view.Items.Add(CadStudioUi.MenuCmd("Shaded with edges", () => _host.SetDisplayMode(CadDraftDisplayMode.ShadedEdges), "cad.studio.view.shadededges"));
        view.Items.Add(new Separator());
        view.Items.Add(CadStudioUi.MenuCmd("Slice top", _host.OnSliceTop, "cad.studio.view.slice"));
        view.Items.Add(CadStudioUi.MenuCmd("Clear slice", _host.OnClearSlice, "cad.studio.view.slice.clear"));
        view.Items.Add(CadStudioUi.MenuCmd("Features", _host.ToggleFeatures, "cad.studio.view.features"));
        view.Items.Add(new Separator());
        view.Items.Add(CadStudioUi.MenuCmd("Objects", _host.ToggleObjects, "cad.studio.view.objects"));
        view.Items.Add(CadStudioUi.MenuCmd("Attributes", _host.ToggleAttributes, "cad.studio.view.attributes"));
        BridgeBtn = CadStudioUi.MenuCmd("Publish scene…", _host.OnBridge, "cad.studio.bridge");
        view.Items.Add(BridgeBtn);
        return view;
    }

    private MenuItem BuildViewsMenu()
    {
        var views = new MenuItem { Header = "Views" };
        views.Items.Add(CadStudioUi.MenuCmd("Plan", () => _host.SetStudioWorkspace(StudioWorkspace.Draft2D), "cad.studio.menu.plan"));
        views.Items.Add(CadStudioUi.MenuCmd("Draft 3D", () => _host.SetStudioWorkspace(StudioWorkspace.Draft3D), "cad.studio.menu.draft3d"));
        views.Items.Add(CadStudioUi.MenuCmd("Simulation", () => _host.SetStudioWorkspace(StudioWorkspace.Simulation), "cad.studio.menu.simulation"));
        return views;
    }

    private MenuItem BuildRenderMenu()
    {
        var render = new MenuItem { Header = "Render" };
        render.Items.Add(CadStudioUi.MenuCmd("Walkabout", _host.ToggleWalkabout, "cad.studio.render.walkabout"));
        render.Items.Add(CadStudioUi.MenuCmd("Current view", _host.OnRenderCurrentView, "cad.studio.render.current"));
        render.Items.Add(CadStudioUi.MenuCmd("Picture Viewer", _host.OnOpenPictureViewer, "cad.studio.render.viewer.menu"));
        render.Items.Add(CadStudioUi.MenuCmd("Settings…", () => _ = _host.OnRenderSettingsAsync(), "cad.studio.render.settings.menu"));
        render.Items.Add(CadStudioUi.MenuCmd("Preview camera…", () => _ = CadStudioPreviewCameraDialog.ShowAsync(_host), "cad.studio.render.camera"));
        render.Items.Add(CadStudioUi.MenuCmd("Engine stills…", () => _ = _host.OnRenderEngineStillsAsync(), "cad.studio.render.engineStills"));
        render.Items.Add(CadStudioUi.MenuCmd("Cycles stills…", () => _ = _host.OnExportCyclesAsync(), "cad.studio.render.cycles"));
        render.Items.Add(CadStudioUi.MenuCmd("Save current preview…", () => _ = _host.OnSaveCurrentPreviewAsync(), "cad.studio.render.save"));
        var stills = new MenuItem { Header = "Stills" };
        stills.Items.Add(CadStudioUi.MenuCmd("Plan PNG…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportPlanPng, "png", "PNG image"), "cad.studio.render.plan"));
        stills.Items.Add(CadStudioUi.MenuCmd("Shaded iso…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportShadedPng, "png", "PNG image", "iso"), "cad.studio.render.shaded"));
        stills.Items.Add(CadStudioUi.MenuCmd("Shaded front…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportShadedPng, "png", "PNG image", "front"), "cad.studio.render.front"));
        stills.Items.Add(CadStudioUi.MenuCmd("Shaded top…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportShadedPng, "png", "PNG image", "top"), "cad.studio.render.top"));
        stills.Items.Add(CadStudioUi.MenuCmd("Shaded left…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportShadedPng, "png", "PNG image", "left"), "cad.studio.render.left"));
        stills.Items.Add(CadStudioUi.MenuCmd("Shaded right…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportShadedPng, "png", "PNG image", "right"), "cad.studio.render.right"));
        stills.Items.Add(CadStudioUi.MenuCmd("Shaded back…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportShadedPng, "png", "PNG image", "back"), "cad.studio.render.back"));
        stills.Items.Add(CadStudioUi.MenuCmd("Shaded SVG…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportSvg, "svg", "SVG drawing", "iso"), "cad.studio.render.svg"));
        render.Items.Add(stills);
        render.Items.Add(CadStudioUi.MenuCmd("Contact sheet…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportContactSheet, "png", "PNG image"), "cad.studio.render.sheet"));
        return render;
    }
}
