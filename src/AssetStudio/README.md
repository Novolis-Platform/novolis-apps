# Novolis Asset Studio

Product host for parametric materials and coatings. Asset Studio makes and
experiments with the material shader stack. A `.novmaterial.json` recipe can
represent any stock or coating through layers, channels, and exposed
parameters.

The host composes `Novolis.Avalonia.AssetStudio` and installs the Novolis
Graphical Profile during `Application.Initialize`. Preview is a material
sphere or a coating-over-stock coupon. Scene assembly, CAD features, lights,
cameras, and animation belong in 4D Studio and CAD Studio.

Layers can be added, removed, and muted. Pattern is a named combo. Map paths
can be typed or browsed. `--recipe` opens a catalog look; `--open` opens a
`.novmaterial.json` file. The host opens a blank material. The command bar
accepts `save path`, `name`, and `id`.

See [scene studio boundaries](../../../novolis-governance/docs/scene-studio-boundaries.md).

## Run

```powershell
dotnet run --project d:\novolis-worktrees\scene-studio-split\novolis-apps\src\AssetStudio\AssetStudio.csproj -p:NovolisUseProjectReferences=true -p:NovolisLibraryRoot=d:\novolis-worktrees\scene-studio-split
```

Open a catalog look:

```powershell
dotnet run --project d:\novolis-worktrees\scene-studio-split\novolis-apps\src\AssetStudio\AssetStudio.csproj -p:NovolisUseProjectReferences=true -p:NovolisLibraryRoot=d:\novolis-worktrees\scene-studio-split -- --recipe cad.stock.red-brick
```

Type `validate` in the command bar to refresh the shared Visual compiler
diagnostics.
