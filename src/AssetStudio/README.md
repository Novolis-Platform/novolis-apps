# Novolis Asset Studio

Product host for parametric materials and coatings. Asset Studio makes and
experiments with the material shader stack. A `.novmaterial.json` recipe can
represent any stock or coating through layers, channels, and exposed
parameters.

The host composes `Novolis.Avalonia.AssetStudio` and installs the Novolis
Graphical Profile during `Application.Initialize`. Preview is a material
sphere or a coating-over-stock coupon. Scene assembly, CAD features, lights,
cameras, and animation belong in 4D Studio and CAD Studio.

See [scene studio boundaries](../../../novolis-governance/docs/scene-studio-boundaries.md).

## Run

```powershell
dotnet run --project d:\novolis-worktrees\scene-studio-split\novolis-apps\src\AssetStudio\AssetStudio.csproj -p:NovolisUseProjectReferences=true -p:NovolisLibraryRoot=d:\novolis-worktrees\scene-studio-split
```

Type `validate` in the command bar to refresh the shared Visual compiler
diagnostics.
