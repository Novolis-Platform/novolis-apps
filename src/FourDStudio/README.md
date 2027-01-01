# Novolis 4D Studio

4D Studio expresses a scene via a stage. The stage is the `.stage.json`
authoring document: linked CAD models, stage cameras, stage lights,
environment, look instances, and animation. The scene is what is rendered to
stills and videos.

CAD Studio owns `.cadjson` and is where each model is built. Asset Studio owns
`.novmaterial.json`. Graph surgery opens Asset Studio; this host binds recipe
ids and exposed overrides. 4D Studio has no mesh modelling tools.

A new stage opens with a preview camera, empty **Models**, **Cameras**,
**Lights**, **Paths**, sun, and ambient. Link model attaches a `.cadjson`.
CAD cameras stay in the CAD document. Ship and station lamps stay on the
model; stage lights light the shot. Refresh models retessellates without
throwing away placement, looks, or animation.

The Animation bar keys placement, path follow, and light intensity. Model
state (hatch open, lamp intensity) is stored on the linked model and can be
keyed. Play evaluates those tracks.

The Scene panel writes the shot list. Cut jumps to one camera. Multicam
stacks two or three cameras vertically; four cameras become a 2×2 layout.
A camera on a path rail keeps moving when the scene cuts away and back.
Export Video renders that program as one MP4.

File covers New, Open, Save, Link model, Refresh models, Open Asset Studio,
and Dump. `--open` loads a `.stage.json` or a `.nov3djson` dump; `--link` or a
`.cadjson` path links that model onto the stage.

See [scene studio boundaries](../../../novolis-governance/docs/scene-studio-boundaries.md).

## Run

```powershell
dotnet run --project d:\novolis\novolis-apps\src\FourDStudio\FourDStudio.csproj -p:NovolisUseProjectReferences=true
```

Headless smoke:

```powershell
dotnet run --project d:\novolis\novolis-apps\src\FourDStudio\FourDStudio.csproj -p:NovolisUseProjectReferences=true -- --smoke
```
