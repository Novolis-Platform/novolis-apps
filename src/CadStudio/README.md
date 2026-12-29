# Novolis CAD Studio

Windows desktop app for professional **2D + 3D CAD drafting**, solid modelling, and explicit **Ship** authoring: shaded Draft 3D, stock and coating assignment, isolate, drawings, and CAD stills. Mesh DCC, scene staging, lookdev graphs, and scene time belong in **4D Studio** and **Asset Studio**. Dual **Cad** and **Scene** agent surfaces share the same session `Execute` catalog the UI and LLM use — no parallel write paths. See [scene studio boundaries](../../../novolis-governance/docs/scene-studio-boundaries.md).

Open any `.cadjson` document, or import DXF. Export STL, OBJ, STEP, DXF, Phys, and scene. The default CAD views work on generic geometry, layers, spaces, tags, and assemblies. Plan, Draft 3D, and Simulation are views. Mesh DCC, staging, and scene render belong in 4D Studio. `exportscene` still writes a one-way `.nov3djson` publication. Simulation lists cadspec and geometry findings on the right, marks the affected solids in the viewport, and supports Show all, Show selected, and multi-select. The Materials menu assigns stock presets, including Glass, Rubber, Oak, and Water, and whole-part paint. Attributes shows material and coating separately, with albedo, roughness, metalness, coat, sheen, emission, grain, relief, transmission, IOR, alpha, anisotropy, and density. Face paint and layered decals use `Paint` and `Decal`. Default decal order is 0. Same-order decals cannot occupy the same face area. Draft 3D, software stills, Silk, Scene, Raylib, CPU, Vulkan, and Cycles draw the same resolved material. Draft 3D offers wire, hidden-line, shaded, and shaded-with-edges display. Rendering is the live lit view of the selected camera. Render current view captures that live framebuffer. The Render menu writes shaded PNG stills, SVG, contact sheets, view tours, Cycles stills, Raylib stills, and CPU or Vulkan path-trace stills. Render… stills the current selection or the whole document with Software, Novolis Silk, Cycles, Raylib, Scene OpenGL, CPU, or Vulkan. Movies records orbit, flyby, walk, and captain-look H.264 from the Raylib CAD renderer. Plan, Draft 3D, and Simulation share one Tools / Viewport / Objects and Attributes shell. Mesh DCC, staging, and scene render live in 4D Studio. Selecting a consumed operand stills the remaining feature result. Isolate subgraph opens the selected assembly as a working set. Isolate space opens a named space. Include support adds the parent solids that working set stands on. Local space rebases that working set so the assembly or space sits near the origin. Uncheck Local space to edit in document coordinates. Commit writes the working set back by entity ID. Save while a working set is open commits into the parent file and does not replace the document with the subgraph.

Ship mode is optional and stays on `.shipjson`.

UI work follows the [3D CAD UX rulebook](../../docs/cad-studio/ux-rulebook.md): viewport first, Object Manager on the left, Attributes on the right, and tools that change with the current view.

**Platform:** Windows x64 (Avalonia + WGL + Raylib).

## Run

```powershell
dotnet run --project d:\novolis-worktrees\scene-studio-split\novolis-apps\src\CadStudio\CadStudio.csproj -p:NovolisUseProjectReferences=true -p:NovolisLibraryRoot=d:\novolis-worktrees\scene-studio-split
```

Headless smoke (no UI):

```powershell
dotnet run --project d:\novolis-worktrees\scene-studio-split\novolis-apps\src\CadStudio\CadStudio.csproj -p:NovolisUseProjectReferences=true -p:NovolisLibraryRoot=d:\novolis-worktrees\scene-studio-split -- --smoke
```

With agent attach (ports bind only when these are set):

```powershell
$env:NOVOLIS_CAD_SESSION = "1"
$env:NOVOLIS_SCENE_SESSION = "1"
dotnet run --project d:\novolis-worktrees\scene-studio-split\novolis-apps\src\CadStudio\CadStudio.csproj -p:NovolisUseProjectReferences=true -p:NovolisLibraryRoot=d:\novolis-worktrees\scene-studio-split
```

## Local development (ProjectReference mode)

Cross-repo iteration on Cad/3D packages: open **`Novolis.Platform.slnx`** or build with ProjectReference mode:

```powershell
dotnet build d:\novolis-worktrees\scene-studio-split\novolis-apps\src\CadStudio\CadStudio.csproj -p:NovolisUseProjectReferences=true -p:NovolisLibraryRoot=d:\novolis-worktrees\scene-studio-split
dotnet test d:\novolis-worktrees\scene-studio-split\novolis-apps\tests\CadStudio.Unit\CadStudio.Unit.csproj -p:NovolisUseProjectReferences=true -p:NovolisLibraryRoot=d:\novolis-worktrees\scene-studio-split
```

Committed builds use **NuGet-only** (`Novolis.*` `2027.0.*` from GitHub Packages + nuget.org). No local folder feeds.

## Key Novolis packages

| Package | Role |
|---------|------|
| `Novolis.Avalonia.Cad` | Plan viewport, command DSL, `.cadjson` session |
| `Novolis.Avalonia.Ship.Design` | Ship PLAN / MODEL / ANALYZE mode and `.shipjson` session |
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

Command bar accepts AutoCAD-ish scripts (`;`-separated), e.g. `Line(Point(0,1), Point(1,1)); Extrude(2.4); Material("Concrete");`. Ship mode keeps `.shipjson` authoritative and uses `.cadjson` only as an explicit projection/import/export bridge.

Agent smoke details: [AGENT-SMOKE.md](AGENT-SMOKE.md).

## Data migration

On first launch, the product consolidates the former `Draft Studio`, `CAD
Studio 3D`, and `Ship Designer` data roots into `migrations`. Copies never
overwrite existing files, delete source data, or convert `.shipjson` to
`.cadjson`; the original directory structure and document formats remain
available for explicit opening.

## Releases

Published on merge to `main` as `CadStudioSetup-{version}-win-x64.exe` and portable zip. See [novolis-apps release catalog](../../README.md#releases).
