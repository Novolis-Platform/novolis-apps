# Novolis 4D Studio

Product host for the scene. 4D Studio authors `.nov3djson`: CAD links, native
meshes, Asset Studio look instances, lights, cameras, and scene time.

CAD Studio owns `.cadjson`. Asset Studio owns `.novmaterial.json`. Graph
surgery opens Asset Studio; this host binds recipe ids and exposed overrides.

The window docks a File menu and a compact scene chrome: Edit, Display, Render,
Transform, Fit, primitives, generators, mesh tools, lights, and cameras. Object
and property panels resize with splitters. Play updates transforms without
retessellating meshes or rebuilding the shaded preview buffers. Link CAD,
Refresh CAD, Play, the look catalog, and Open Asset Studio sit in the Scene
cluster. The host opens an empty scene unless a launch path is given. `--open` loads a
`.nov3djson`; `--link` or a `.cadjson` path links CAD. File covers New, Open,
Save, Import mesh, Link CAD, Refresh CAD, Open Asset Studio, and Dump. The viewport opens shaded. Link CAD can attach more than one
`.cadjson`. Looks include catalog recipes and `.novmaterial.json` files under
`NOVOLIS_LOOK_ROOT`. The timeline under the viewport sets time, duration, and
keys for the selected node. Play runs those tracks. Agent commands `setkeyframe`
and `settime` use the same tracks.

See [scene studio boundaries](../../../novolis-governance/docs/scene-studio-boundaries.md).

## Run

```powershell
dotnet run --project d:\novolis\novolis-apps\src\FourDStudio\FourDStudio.csproj -p:NovolisUseProjectReferences=true
```

Headless smoke:

```powershell
dotnet run --project d:\novolis\novolis-apps\src\FourDStudio\FourDStudio.csproj -p:NovolisUseProjectReferences=true -- --smoke
```
