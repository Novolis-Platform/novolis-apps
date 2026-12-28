using Avalonia.Controls;
using Avalonia.Input;
using Novolis.Avalonia.Agent;
using Novolis.Avalonia.Cad.Core;
using Novolis.Avalonia.Cad.Session;
using Novolis.Avalonia.Cad.Ui;
using Novolis.Avalonia.Modeling;
using Novolis.Avalonia.Modeling.Ui;
using Novolis.Cad.Primitives;

namespace CadStudio;

/// <summary>Studio menu bar. Commands stay on the window host.</summary>
internal sealed class CadStudioMenus
{
    private readonly MainWindow _host;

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
        menu.Items.Add(BuildModifyMenu());
        menu.Items.Add(BuildMaterialsMenu());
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
        file.Items.Add(CadStudioUi.MenuCmd("Save", _host.OnSave, "cad.studio.tool.save", new KeyGesture(Key.S, KeyModifiers.Control)));
        file.Items.Add(CadStudioUi.MenuCmd("Save As…", () => _ = _host.OnSaveAsAsync(), "cad.studio.tool.saveAs", new KeyGesture(Key.S, KeyModifiers.Control | KeyModifiers.Shift)));
        file.Items.Add(new Separator());
        file.Items.Add(CadStudioUi.MenuCmd("Insert unit…", () => _ = _host.OnInsertUnitAsync(), "cad.studio.tool.insert"));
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
        return file;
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
        CommitWorkingSetBtn = CadStudioUi.MenuCmd("Commit working set", _host.OnCommitWorkingSet, "cad.studio.isolate.commit");
        isolate.Items.Add(IsolateSubgraphBtn);
        isolate.Items.Add(IsolateSpaceBtn);
        isolate.Items.Add(CadStudioUi.MenuCmd("Include support", _host.OnIncludeSupport, "cad.studio.isolate.support"));
        isolate.Items.Add(CommitWorkingSetBtn);
        isolate.Items.Add(CadStudioUi.MenuCmd("Leave working set", _host.OnLeaveWorkingSet, "cad.studio.isolate.leave"));
        return isolate;
    }

    private MenuItem BuildModifyMenu()
    {
        var modify = new MenuItem { Header = "Modify" };
        modify.Items.Add(CadStudioUi.MenuCmd("Select", () => _host.ExecTool("select"), "cad.studio.modify.select", new KeyGesture(Key.V)));
        modify.Items.Add(CadStudioUi.MenuCmd("Move", () => _host.ExecTool("move"), "cad.studio.modify.move", new KeyGesture(Key.E)));
        modify.Items.Add(new Separator());
        modify.Items.Add(CadStudioUi.MenuCmd("Extrude", () => _ = _host.ExecFeatureAsync(CadSessionActionIds.ExtrudeProfile, "Extrude height (m)", 2.4f, "height"), "cad.studio.modify.extrude"));
        modify.Items.Add(CadStudioUi.MenuCmd("Cut", () => _ = _host.ExecFeatureAsync(CadSessionActionIds.ExtrudeCut, "Cut depth (m)", 0.1f, "height"), "cad.studio.modify.cut"));
        modify.Items.Add(CadStudioUi.MenuCmd("Revolve", () => _host.ExecCad(CadSessionActionIds.Revolve), "cad.studio.modify.revolve"));
        modify.Items.Add(CadStudioUi.MenuCmd("Hole", () => _ = _host.ExecFeatureAsync(CadSessionActionIds.Hole, "Hole diameter (m)", 0.02f, "diameter"), "cad.studio.modify.hole"));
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
        modify.Items.Add(CadStudioUi.MenuCmd("Measure", _host.OnMeasure, "cad.studio.modify.measure", new KeyGesture(Key.M)));
        modify.Items.Add(new Separator());
        modify.Items.Add(CadStudioUi.MenuCmd("Weld", () => _host.ExecCad(CadSessionActionIds.Weld), "cad.studio.modify.weld"));
        modify.Items.Add(CadStudioUi.MenuCmd("Optimize", () => _host.ExecCad(CadSessionActionIds.Optimize), "cad.studio.modify.optimize"));
        modify.Items.Add(CadStudioUi.MenuCmd("Mesh from solid", () => _host.ExecCad(CadSessionActionIds.MeshFromSolid), "cad.studio.modify.mesh"));
        modify.Items.Add(CadStudioUi.MenuCmd("Group", () => _host.ExecCad(CadSessionActionIds.Group), "cad.studio.modify.group"));
        modify.Items.Add(new Separator());
        modify.Items.Add(CadStudioUi.MenuCmd("Slope", () => _host.ExecCad(CadSessionActionIds.Slope), "cad.studio.modify.slope"));
        modify.Items.Add(CadStudioUi.MenuCmd("Column", () => _host.ExecCad(CadSessionActionIds.Column), "cad.studio.modify.column"));
        return modify;
    }

    private MenuItem BuildMaterialsMenu()
    {
        var materials = new MenuItem { Header = "Materials" };
        materials.Items.Add(CadStudioUi.MenuCmd("Material library…", () => _ = _host.OnMaterialLibraryAsync(), "cad.studio.materials.library"));
        materials.Items.Add(CadStudioUi.MenuCmd("Assign Steel", () => _host.AssignMaterial("Steel"), "cad.studio.materials.steel"));
        materials.Items.Add(CadStudioUi.MenuCmd("Assign Aluminum", () => _host.AssignMaterial("Aluminum"), "cad.studio.materials.aluminum"));
        materials.Items.Add(CadStudioUi.MenuCmd("Assign Plastic", () => _host.AssignMaterial("Plastic"), "cad.studio.materials.plastic"));
        materials.Items.Add(CadStudioUi.MenuCmd("Assign Concrete", () => _host.AssignMaterial("Concrete"), "cad.studio.materials.concrete"));
        materials.Items.Add(CadStudioUi.MenuCmd("Assign Glass", () => _host.AssignMaterial("Glass"), "cad.studio.materials.glass"));
        materials.Items.Add(CadStudioUi.MenuCmd("Assign Rubber", () => _host.AssignMaterial("Rubber"), "cad.studio.materials.rubber"));
        materials.Items.Add(CadStudioUi.MenuCmd("Assign Oak", () => _host.AssignMaterial("Oak"), "cad.studio.materials.oak"));
        materials.Items.Add(CadStudioUi.MenuCmd("Assign Water", () => _host.AssignMaterial("Water"), "cad.studio.materials.water"));
        materials.Items.Add(new Separator());
        materials.Items.Add(CadStudioUi.MenuCmd("Paint Industrial yellow", () => _host.PaintSelection("Industrial-yellow"), "cad.studio.materials.paint.yellow"));
        materials.Items.Add(CadStudioUi.MenuCmd("Paint cabin white", () => _host.PaintSelection("Cabin-white"), "cad.studio.materials.paint.cabin"));
        materials.Items.Add(CadStudioUi.MenuCmd("Report looks", () => _host.ReportLooks(), "cad.studio.materials.looks"));
        return materials;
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
        view.Items.Add(new Separator());
        view.Items.Add(CadStudioUi.MenuCmd("Wireframe", () => _host.SetDisplayMode(CadDraftDisplayMode.Wire), "cad.studio.view.wire"));
        view.Items.Add(CadStudioUi.MenuCmd("Hidden line", () => _host.SetDisplayMode(CadDraftDisplayMode.Hidden), "cad.studio.view.hidden"));
        view.Items.Add(CadStudioUi.MenuCmd("Shaded", () => _host.SetDisplayMode(CadDraftDisplayMode.Shaded), "cad.studio.view.shaded"));
        view.Items.Add(CadStudioUi.MenuCmd("Shaded with edges", () => _host.SetDisplayMode(CadDraftDisplayMode.ShadedEdges), "cad.studio.view.shadededges"));
        view.Items.Add(new Separator());
        view.Items.Add(CadStudioUi.MenuCmd("Slice top", _host.OnSliceTop, "cad.studio.view.slice"));
        view.Items.Add(CadStudioUi.MenuCmd("Clear slice", _host.OnClearSlice, "cad.studio.view.slice.clear"));
        view.Items.Add(CadStudioUi.MenuCmd("Features", _host.ToggleFeatures, "cad.studio.view.features"));
        view.Items.Add(new Separator());
        view.Items.Add(CadStudioUi.MenuCmd("Objects", _host.ToggleObjects, "cad.studio.view.objects"));
        view.Items.Add(CadStudioUi.MenuCmd("Attributes", _host.ToggleAttributes, "cad.studio.view.attributes"));
        BridgeBtn = CadStudioUi.MenuCmd("Bridge to Model", _host.OnBridge, "cad.studio.bridge");
        view.Items.Add(BridgeBtn);
        return view;
    }

    private MenuItem BuildViewsMenu()
    {
        var views = new MenuItem { Header = "Views" };
        views.Items.Add(CadStudioUi.MenuCmd("Plan", () => _host.SetStudioWorkspace(StudioWorkspace.Draft2D), "cad.studio.menu.plan"));
        views.Items.Add(CadStudioUi.MenuCmd("Draft 3D", () => _host.SetStudioWorkspace(StudioWorkspace.Draft3D), "cad.studio.menu.draft3d"));
        views.Items.Add(CadStudioUi.MenuCmd("Model", () => _host.SetStudioWorkspace(StudioWorkspace.Model), "cad.studio.menu.model"));
        views.Items.Add(CadStudioUi.MenuCmd("Stage", () => _host.SetStudioWorkspace(StudioWorkspace.Stage), "cad.studio.menu.stage"));
        views.Items.Add(CadStudioUi.MenuCmd("Rendering", () => _host.SetStudioWorkspace(StudioWorkspace.Rendering), "cad.studio.menu.rendering"));
        views.Items.Add(CadStudioUi.MenuCmd("Simulation", () => _host.SetStudioWorkspace(StudioWorkspace.Simulation), "cad.studio.menu.simulation"));
        return views;
    }

    private MenuItem BuildRenderMenu()
    {
        var render = new MenuItem { Header = "Render" };
        render.Items.Add(CadStudioUi.MenuCmd("Current view", _host.OnRenderCurrentView, "cad.studio.render.current"));
        render.Items.Add(CadStudioUi.MenuCmd("Save current view…", () => _ = _host.OnSaveCurrentViewAsync(), "cad.studio.render.save"));
        render.Items.Add(CadStudioUi.MenuCmd("Render…", () => _ = _host.OnRenderStillAsync("ask", "ask"), "cad.studio.render.still"));
        var stills = new MenuItem { Header = "Stills" };
        stills.Items.Add(CadStudioUi.MenuCmd("Plan PNG…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportPlanPng, "png", "PNG image"), "cad.studio.render.plan"));
        stills.Items.Add(CadStudioUi.MenuCmd("Model PNG…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportModelPng, "png", "PNG image"), "cad.studio.render.model"));
        stills.Items.Add(CadStudioUi.MenuCmd("Shaded iso…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportShadedPng, "png", "PNG image", "iso"), "cad.studio.render.shaded"));
        stills.Items.Add(CadStudioUi.MenuCmd("Shaded front…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportShadedPng, "png", "PNG image", "front"), "cad.studio.render.front"));
        stills.Items.Add(CadStudioUi.MenuCmd("Shaded top…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportShadedPng, "png", "PNG image", "top"), "cad.studio.render.top"));
        stills.Items.Add(CadStudioUi.MenuCmd("Shaded left…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportShadedPng, "png", "PNG image", "left"), "cad.studio.render.left"));
        stills.Items.Add(CadStudioUi.MenuCmd("Shaded right…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportShadedPng, "png", "PNG image", "right"), "cad.studio.render.right"));
        stills.Items.Add(CadStudioUi.MenuCmd("Shaded back…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportShadedPng, "png", "PNG image", "back"), "cad.studio.render.back"));
        stills.Items.Add(CadStudioUi.MenuCmd("Shaded SVG…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportSvg, "svg", "SVG drawing", "iso"), "cad.studio.render.svg"));
        stills.Items.Add(CadStudioUi.MenuCmd("Cycles stills…", () => _ = _host.OnExportCyclesAsync(), "cad.studio.render.cycles"));
        stills.Items.Add(CadStudioUi.MenuCmd("Raylib still…", () => _ = _host.OnRenderStillAsync("raylib", "document"), "cad.studio.render.raylib"));
        stills.Items.Add(CadStudioUi.MenuCmd("CPU path trace…", () => _ = _host.OnRenderStillAsync("cpu", "document"), "cad.studio.render.cpu"));
        stills.Items.Add(CadStudioUi.MenuCmd("Vulkan path trace…", () => _ = _host.OnRenderStillAsync("vulkan", "document"), "cad.studio.render.vulkan"));
        render.Items.Add(stills);
        var movies = new MenuItem { Header = "Movies" };
        movies.Items.Add(CadStudioUi.MenuCmd("Orbit…", () => _ = _host.OnRenderMovieAsync("orbit"), "cad.studio.render.movie.orbit"));
        movies.Items.Add(CadStudioUi.MenuCmd("Flyby…", () => _ = _host.OnRenderMovieAsync("flyby"), "cad.studio.render.movie.flyby"));
        movies.Items.Add(CadStudioUi.MenuCmd("Walk…", () => _ = _host.OnRenderMovieAsync("walk"), "cad.studio.render.movie.walk"));
        movies.Items.Add(CadStudioUi.MenuCmd("Captain look…", () => _ = _host.OnRenderMovieAsync("captain"), "cad.studio.render.movie.captain"));
        render.Items.Add(movies);
        var sheets = new MenuItem { Header = "Sheets and tours" };
        sheets.Items.Add(CadStudioUi.MenuCmd("Contact sheet…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportContactSheet, "png", "PNG image"), "cad.studio.render.sheet"));
        sheets.Items.Add(CadStudioUi.MenuCmd("View tour…", () => _ = _host.OnExportCadAsync(CadSessionActionIds.ExportViewTour, "png", "PNG image"), "cad.studio.render.tour"));
        render.Items.Add(sheets);
        var selection = new MenuItem { Header = "Render selection" };
        selection.Items.Add(CadStudioUi.MenuCmd("Software…", () => _ = _host.OnRenderStillAsync("software", "selection"), "cad.studio.render.sel.software"));
        selection.Items.Add(CadStudioUi.MenuCmd("Silk…", () => _ = _host.OnRenderStillAsync("silk", "selection"), "cad.studio.render.sel.silk"));
        selection.Items.Add(CadStudioUi.MenuCmd("Cycles…", () => _ = _host.OnRenderStillAsync("cycles", "selection"), "cad.studio.render.sel.cycles"));
        selection.Items.Add(CadStudioUi.MenuCmd("Raylib…", () => _ = _host.OnRenderStillAsync("raylib", "selection"), "cad.studio.render.sel.raylib"));
        selection.Items.Add(CadStudioUi.MenuCmd("Scene…", () => _ = _host.OnRenderStillAsync("scene", "selection"), "cad.studio.render.sel.scene"));
        selection.Items.Add(CadStudioUi.MenuCmd("CPU…", () => _ = _host.OnRenderStillAsync("cpu", "selection"), "cad.studio.render.sel.cpu"));
        selection.Items.Add(CadStudioUi.MenuCmd("Vulkan…", () => _ = _host.OnRenderStillAsync("vulkan", "selection"), "cad.studio.render.sel.vulkan"));
        render.Items.Add(selection);
        render.Items.Add(BuildStageBackendMenu());
        return render;
    }

    private MenuItem BuildStageBackendMenu()
    {
        var stageBackend = new MenuItem { Header = "Stage presenter" };
        stageBackend.Items.Add(CadStudioUi.MenuCmd("OpenGL", () => _host.SetSceneBackend(SceneViewportBackendKind.OpenGl), "cad.studio.render.backend.opengl"));
        stageBackend.Items.Add(CadStudioUi.MenuCmd("CPU", () => _host.SetSceneBackend(SceneViewportBackendKind.Cpu), "cad.studio.render.backend.cpu"));
        stageBackend.Items.Add(CadStudioUi.MenuCmd("Vulkan", () => _host.SetSceneBackend(SceneViewportBackendKind.Vulkan), "cad.studio.render.backend.vulkan"));
        stageBackend.Items.Add(CadStudioUi.MenuCmd("Raylib", () => _host.SetSceneBackend(SceneViewportBackendKind.Raylib), "cad.studio.render.backend.raylib"));
        return stageBackend;
    }
}
