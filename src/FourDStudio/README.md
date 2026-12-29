# Novolis 4D Studio

Product host for the scene. 4D Studio authors `.nov3djson`: CAD links, native
meshes, Asset Studio look instances, lights, cameras, and scene time.

CAD Studio owns `.cadjson`. Asset Studio owns `.novmaterial.json`. Graph
surgery opens Asset Studio; this host binds recipe ids and exposed overrides.

The window docks the shared scene chrome: File, Edit, Display, Render,
Transform, primitives, generators, mesh tools, lights, and cameras. Link CAD,
Refresh CAD, Play, the look catalog, and Open Asset Studio sit in the Scene
cluster. The host opens an empty scene. The viewport opens shaded. Link CAD can attach more than one
`.cadjson`. Looks include catalog recipes and `.novmaterial.json` files under
`NOVOLIS_LOOK_ROOT`. The timeline under the viewport sets time, duration, and
keys for the selected node. Play runs those tracks. Agent commands `setkeyframe`
and `settime` use the same tracks.

See [scene studio boundaries](../../../novolis-governance/docs/scene-studio-boundaries.md).

## Run

```powershell
dotnet run --project d:\novolis-worktrees\scene-studio-split\novolis-apps\src\FourDStudio\FourDStudio.csproj -p:NovolisUseProjectReferences=true -p:NovolisLibraryRoot=d:\novolis-worktrees\scene-studio-split
```

Headless smoke:

```powershell
dotnet run --project d:\novolis-worktrees\scene-studio-split\novolis-apps\src\FourDStudio\FourDStudio.csproj -p:NovolisUseProjectReferences=true -p:NovolisLibraryRoot=d:\novolis-worktrees\scene-studio-split -- --smoke
```
