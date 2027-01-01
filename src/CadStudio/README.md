# Novolis CAD Studio

Windows desktop app for professional **2D + 3D CAD drafting** and solid modelling: shaded Draft 3D mesh preview, isolate, drawings, and CAD stills. Staging, look assignment, animation, and shot rendering belong in **4D Studio**. Look graphs belong in **Asset Studio**. CAD Studio stays the place to model each `.cadjson`. Dual **Cad** and **Scene** agent surfaces share the same session `Execute` catalog the UI and LLM use — no parallel write paths. See [scene studio boundaries](../../../novolis-governance/docs/scene-studio-boundaries.md).

Open any `.cadjson` document or import DXF. The studio reopens the last CAD document. File > Open Recent lists the last CAD files. Opening a document fits the current Plan or Draft 3D view. Export STL, OBJ, STEP, DXF, Phys, and scene. File > Open in 4D Studio links the saved CAD document into 4D Studio. File > Open Asset Studio opens the selected stock or coating recipe. The default CAD views work on generic geometry, layers, spaces, tags, and assemblies. Plan, Draft 3D, and Simulation are views. Draft 3D can show one camera or All views (Top, Iso, Front, Right). Walkabout is a Raylib rendering mode of Draft 3D, not a view. It opens in its own window beside the studio from the current Draft 3D camera, and walkabout movement writes that camera back to the preview. Click in walkabout to select; manipulate the selection in Draft 3D. File > Reload and disk changes reload the open `.cadjson`, including walkabout. Edit > Undo covers CAD commands and state changes such as hatch open. Tools, Objects, and Attributes panels resize with splitters. Mesh DCC, staging, and scene render belong in 4D Studio. `exportscene` still writes a one-way `.nov3djson` publication. Simulation lists cadspec, envelope, hidden-solid, plate-screen, and geometry findings on the right, marks the affected solids in the viewport, and supports Show all, Show selected, and multi-select. Clicking a finding selects and frames that solid. Large documents skip the pairwise overlap check and say the checks are incomplete; isolate a space or subgraph to validate. Named leaves, plates, bulkheads, and hatches get a 1 atm plate screen on smaller documents. Named leaf and seat pairs also report mesh gap from the same CadQuery screening the pressure-tube lab uses. Attributes show the assigned stock or coating name as read-only text. Draft 3D, Walkabout, and CAD stills honor CADJSON material, coating, and face decals. Shell plates, the inner mould, and visual finish stay in the tree and draw when isolated, or when they carry an authored look. Hull-hidden, isolate, and slice views stay on that same mesh preview. Mesh DCC lookdev graphs still belong in 4D Studio. Draft 3D offers wire, hidden-line, simple shade, shaded, and shaded-with-edges display, plus an optional All views layout. Simple shade uses a default material, no decals, and no shadows, with wireframe edges. Top, Front, Right, and the other directional views use that simple look even when Iso is shaded. Each Draft 3D view has a rendering chip; click it to change that view. The Render menu writes Plan PNG, Draft 3D mesh-preview stills, SVG, and a contact sheet. Plan, Draft 3D, and Simulation share one Tools / Viewport / Objects and Attributes shell. Selecting a consumed operand stills the remaining feature result. Isolate objects hides everything except the selection, like Cinema 4D Viewport Solo. Isolate subgraph opens the selected assembly as an isolation. Isolate space opens a named space. Isolate as file writes the selection to a sibling CADJSON file and leaves a live reference. Include support adds the parent solids that isolation stands on. Local space rebases that isolation so the assembly or space sits near the origin. Uncheck Local space to edit in document coordinates. Apply to model writes the isolation back by entity ID. Save while an isolation is open applies into the parent file and does not replace the document with the subgraph. Apply to model and Leave isolation are CAD edits, not git operations. Objects includes a Layers / Spaces / Tags manager with View, Solo, Lock, Select, and Assign. Drag in Objects to reparent or reorder, matching Cinema 4D. Group, Ungroup, Move out, and Show this branch live on the Objects toolbar. Modify > Move by distance and Align place objects by meters. Draft 3D has Object, Point, Edge, and Face selection. Face selection drives Hole, Paint, and Decal. In Point, Edge, or Face mode, Move edits the selected components.

CAD Studio views are Plan, Draft 3D, and Simulation. Plan and Draft 3D keep a quiet axis triad and view caption in the viewport corners, including each pane of All views.

UI work follows the [3D CAD UX rulebook](../../docs/cad-studio/ux-rulebook.md): viewport first, Object Manager on the left, Attributes on the right, and tools that change with the current view.

**Platform:** Windows x64 (Avalonia + WGL + Raylib).

## Run

```powershell
dotnet run --project d:\novolis\novolis-apps\src\CadStudio\CadStudio.csproj -p:NovolisUseProjectReferences=true
```

Headless smoke (no UI):

```powershell
dotnet run --project d:\novolis\novolis-apps\src\CadStudio\CadStudio.csproj -p:NovolisUseProjectReferences=true -- --smoke
```

With agent attach (ports bind only when these are set):

```powershell
$env:NOVOLIS_CAD_SESSION = "1"
$env:NOVOLIS_SCENE_SESSION = "1"
dotnet run --project d:\novolis\novolis-apps\src\CadStudio\CadStudio.csproj -p:NovolisUseProjectReferences=true
```

## Local development (ProjectReference mode)

Cross-repo iteration on Cad/3D packages: open **`Novolis.Platform.slnx`** or build with ProjectReference mode:

```powershell
dotnet build d:\novolis\novolis-apps\src\CadStudio\CadStudio.csproj -p:NovolisUseProjectReferences=true
dotnet test d:\novolis\novolis-apps\tests\CadStudio.Unit\CadStudio.Unit.csproj -p:NovolisUseProjectReferences=true
```

Committed builds use **NuGet-only** (`Novolis.*` `2027.0.*` from GitHub Packages + nuget.org). No local folder feeds.

## Key Novolis packages

| Package | Role |
|---------|------|
| `Novolis.Avalonia.Cad` | Plan viewport, command DSL, `.cadjson` session |
| `Novolis.Avalonia.Ship.Design` | `.shipjson` session internals |
| `Novolis.Avalonia.Modeling` | Scene editor, mesh/lights/cameras |
| `Novolis.Cad.SceneBridge` | `exportscene` / `bridgescene` → `.nov3djson` |
| `Novolis.Avalonia.Studio` | Command bar, workspace chrome, feedback |
| `Novolis.Avalonia.Agent` | LLM/MCP agent host |
| `Novolis.Avalonia.Raylib` | 3D model viewport |

## Agent surfaces

Cad and Scene transports attach only when `NOVOLIS_CAD_SESSION` / `NOVOLIS_SCENE_SESSION` are set.

| Surface | HTTP | TCP | Purpose |
|---------|------|-----|---------|
| Cad | `:18775` | `:18776` | Draft 2D/3D, appearance, export/bridge |
| Scene | `:18785` | `:18786` | Mesh, lights, cameras, render/save |

Command bar accepts AutoCAD-ish scripts (`;`-separated), e.g. `Line(Point(0,1), Point(1,1)); Extrude(2.4);`. Create covers Line, Circle, Arc, Rect, Polyline, Spline, Box, Cylinder, Sphere, Cone, Tube, and Wedge. Modify covers Copy, Rotate, Scale, Offset, Trim, Extend, Extrude, Revolve, Sweep, Loft, Hole, Fillet, Chamfer, Shell, Boolean, Mirror, Linear array, and Polar array.

Agent smoke details: [AGENT-SMOKE.md](AGENT-SMOKE.md).

## Data migration

On first launch, the product consolidates the former `Draft Studio`, `CAD
Studio 3D`, and `Ship Designer` data roots into `migrations`. Copies never
overwrite existing files, delete source data, or convert `.shipjson` to
`.cadjson`; the original directory structure and document formats remain
available for explicit opening.

## Releases

Published on merge to `main` as `CadStudioSetup-{version}-win-x64.exe` and portable zip. See [novolis-apps release catalog](../../README.md#releases).
