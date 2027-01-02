# Novolis 4D Studio

4D Studio expresses a scene via a stage. The stage is the `.stage.json`
authoring document: linked CAD models, stage cameras, stage lights,
environment, look instances, and animation. The scene is what is rendered to
stills and videos.

CAD Studio owns `.cadjson` and is where each model is built. Asset Studio owns
`.novmaterial.json`. Graph surgery opens Asset Studio; this host binds recipe
ids and exposed overrides. 4D Studio has no mesh modelling tools.

A new stage opens with a preview camera, empty **Models**, **Cameras**,
**Lights**, **Paths**, **Effects**, a space skybox, sun, and ambient. Link model attaches a `.cadjson` as
one placed object. A stage can hold several models, such as a ship, a station, and a worker bee. Each linked model keeps its own node identities even when CAD hierarchy folders share names. Sub-parts stay selectable for inspection. Their geometry
is read-only. Hatch open, slide, travel, and lamp intensity are scene states
on that model instance. CAD cameras stay in the CAD document. Ship and
station lamps stay on the model; stage lights light the shot. The
`.stage.json` stores the model link, placement, and instance state. Opening
or refreshing retessellates the CAD file off the UI thread. Animation seek and
play keep the window live and refresh linked model states in the background.
Refresh models keeps placement, looks, and animation.

The Animation timeline is a ruler and dope sheet. The Time Segment lane
paints each camera range as a colored clip named for the live camera. Each
camera has its own lane and color. Vertical cut lines and flags use the
incoming camera color. Arrow marks on the lanes show the jump off one
camera and onto the next. A rail camera keeps a continuous travel line for
the whole duration, including while another camera is on the cut, and its
follow keys span the stage length so a 30-second take keeps moving. Keyed
placement, path follow, stage-light intensity, and scene states appear as
diamonds. Click or drag the ruler to seek; click a camera lane to select it.
Play evaluates those tracks, so a hatch can open or a lamp can dim while
the take runs.

The viewport draws a 16:9 film gate so the live framing matches publication export. Space plays or pauses. Home and End jump to the take ends; Left and Right step one frame. F fits the view. Look through aims the viewport at the selected camera. The title shows an asterisk while the stage is unsaved, and New, Open, and Close ask before leaving those changes. Edit Undo and Redo restore stage placement, cameras, shots, and keys without dropping linked meshes.

The Scene panel writes the time-segment list. Cut jumps to one camera.
Multicam stacks two or three cameras vertically; four cameras become a 2×2
layout. A camera on a path rail keeps moving when the scene cuts away and
back. A model or camera can follow a path spline and a second rail spline:
the path places it, and the rail banks it for jaunty angles. A camera can
also look at a moving model while it rides a rail. Enable Smooth on a spline
to round its control-point corners into continuous motion; leave it off for
intentional hard turns. Engine burn
and glow emitters live on the stage. Attach engine burns places them on
linked model nozzles, or on aft RCS pods when a craft has no main engine;
intensity can be keyed so the engines light during the take. Those stage emitters can be deleted without unlinking the model. Hatch, iris
occurrence, and lamp intensity are scene states on the linked model. Export Video offers Draft 1920×1080 for timing and Final 3840×2160 for the publication take, shows progress, and can be cancelled. Both write a 24 fps MP4
through persistent Cycles workers, with every linked model's coatings,
atlas-baked face markings, lamps, placement, light from stage particles,
and the stage skybox. Draft uses a smaller raster and fewer samples and bounces; it is never a
viewport or GPU-preview export. Cycles remains the authoritative master still
and video. Render GPU Still and Export GPU Video are explicit rasterized
companion commands: they keep authored geometry, finish textures, atlas
decals, model and stage lamps, particles, skybox, animated poses, and
multicamera composition, and they are not lighting-equivalent to Cycles.
Raylib also draws visible glow sprites; Cycles does not draw those sprites.
GPU video uses one Raylib renderer at the output size and pipes frames into
FFmpeg, matching CAD Studio movies. Rigid model motion reuses GPU geometry;
CAD state or authored lighting changes reload the scene. GPU companion export
never replaces or silently follows a Cycles take.
Stage cameras store a vertical field of view,
matching the shaded preview; publication export converts that to the
horizontal field used by the CAD renderer. Multicam tiles keep that 16:9 frame
and letterbox into the stack or 2×2 slot. Cycles traces each view at the
resolution needed for its slot, using the same sample and lighting settings
as a full-frame camera. Each raster size reuses one persistent worker for
all its cuts, and completed timeline frames go to FFmpeg while remaining
views render. Workers load the linked CAD states once per raster size, then
apply the animated stage transforms per frame, so an iris can open, a lamp
can come up, or a ship can fly the take.
Still renders use the full Cycles publication path when linked CAD models are
present.

File covers New, Open, Save, Link model, Refresh models, Open Asset Studio,
and Dump. `--open` loads a `.stage.json` or a `.nov3djson` dump; `--link` or a
`.cadjson` path links that model onto the stage. A path that Windows splits on
spaces is joined again when the joined file exists. Window dumps paint the live
OpenGL viewport into the chrome capture.

See [scene studio boundaries](../../../novolis-governance/docs/scene-studio-boundaries.md).

## Run

```powershell
dotnet run --project d:\novolis\novolis-apps\src\FourDStudio\FourDStudio.csproj -p:NovolisUseProjectReferences=true
```

Headless smoke:

```powershell
dotnet run --project d:\novolis\novolis-apps\src\FourDStudio\FourDStudio.csproj -p:NovolisUseProjectReferences=true -- --smoke
```
