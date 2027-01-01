# Novolis CAD Studio

CAD Studio is the Plan, Draft 3D, and Simulation host for `.cadjson`. Look authoring lives in Asset Studio. Look assignment, lights, cameras, and scene render live in 4D Studio.

**Agent Surface rule:** every UI mutation goes through the same Cad session `Execute` catalog the UI uses. No parallel write paths.

## Command DSL

Cad Studio command bar / `runcommand` accepts AutoCAD-ish scripts (`;`-separated):

```text
Line(Point(0.0,1.0), Point(1.0,1.0)); Circle(Point(2.0,2.0), 0.5); Rect(Point(0,0), Point(4,3)); Extrude(2.4);
Cylinder(0.5,1); Sphere(0.5); Cone(0.5,1); Tube(0.5,0.35,1); Wedge(1,1,1); Copy(1,0,0); Rotate(90); Scale(1.5);
```

`Point(x,z)` is plan (current Level Y); `Point(x,y,z)` is world. Flat forms still work (`Line(0,1,1,1)`). Unknown verbs forward to the Cad session action catalog when possible (`ExportScene(path)`, `BridgeScene()`).

## Ports

Cad transport attaches only when `NOVOLIS_CAD_SESSION` is set.

| Surface | HTTP | TCP | Purpose |
|---------|------|-----|---------|
| Cad | `:18775` | `:18776` | Plan, Draft 3D, Simulation, `exportscene` / `bridgescene`, Cad dumps |

## LLM script (same as UI)

```text
Cad: new → setstudioworkspace draft2d → addrect → extrudeprofile → setfeaturesize → hole → undo/redo → fillet → chamfer
Cad: addcylinder → addsphere → addcone → addtube → addwedge → copy → rotate → scale → polararray
Cad: setstudioworkspace draft3d → setdisplaymode shaded
Cad: exportscene / bridgescene
```

## Build / smoke

```powershell
dotnet build d:\novolis-worktrees\scene-studio-split\novolis-apps\src\CadStudio\CadStudio.csproj -p:NovolisUseProjectReferences=true -p:NovolisLibraryRoot=d:\novolis-worktrees\scene-studio-split
dotnet run --project d:\novolis-worktrees\scene-studio-split\novolis-apps\src\CadStudio\CadStudio.csproj -p:NovolisUseProjectReferences=true -p:NovolisLibraryRoot=d:\novolis-worktrees\scene-studio-split -- --smoke
dotnet test d:\novolis-worktrees\scene-studio-split\novolis-apps\tests\CadStudio.Unit\CadStudio.Unit.csproj -p:NovolisUseProjectReferences=true -p:NovolisLibraryRoot=d:\novolis-worktrees\scene-studio-split
```

## Run with agent attach

```powershell
$env:NOVOLIS_CAD_SESSION = "1"
dotnet run --project d:\novolis-worktrees\scene-studio-split\novolis-apps\src\CadStudio\CadStudio.csproj -p:NovolisUseProjectReferences=true -p:NovolisLibraryRoot=d:\novolis-worktrees\scene-studio-split
```

CAD is the source of truth (`.cadjson`). The host opens an empty untitled document. Export Scene writes a one-way `.nov3djson` for 4D Studio. Draft 3D is a simple stock-albedo mesh preview. Attributes show stock and coating names as read-only text. Plan keeps Level; Draft 3D hides it.

CAD Studio views are Plan, Draft 3D, and Simulation. Draft 3D layout is `single` or `quad` (`setdraft3dlayout`).
