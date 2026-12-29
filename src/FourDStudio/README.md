# Novolis 4D Studio

Product host for the scene. 4D Studio authors `.nov3djson`: CAD links, native
meshes, Asset Studio look instances, lights, cameras, and scene time.

CAD Studio owns `.cadjson`. Asset Studio owns `.novmaterial.json`. Graph
surgery opens Asset Studio; this host binds recipe ids and exposed overrides.

See [scene studio boundaries](../../../novolis-governance/docs/scene-studio-boundaries.md).

## Run

```powershell
dotnet run --project d:\novolis-worktrees\scene-studio-split\novolis-apps\src\FourDStudio\FourDStudio.csproj -p:NovolisUseProjectReferences=true -p:NovolisLibraryRoot=d:\novolis-worktrees\scene-studio-split
```

Headless smoke:

```powershell
dotnet run --project d:\novolis-worktrees\scene-studio-split\novolis-apps\src\FourDStudio\FourDStudio.csproj -p:NovolisUseProjectReferences=true -p:NovolisLibraryRoot=d:\novolis-worktrees\scene-studio-split -- --smoke
```
