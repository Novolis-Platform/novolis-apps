# 3D CAD UX rulebook

This is the design contract for Novolis CAD Studio and the Avalonia CAD editor. Follow it when adding chrome, tools, panels, or viewport behavior.

The primary reference is Cinema 4D: a dominant viewport, an Object Manager for the model tree, an Attribute Manager for the current selection, and layouts that change with the task. Supporting practice comes from professional CAD and DCC tools (SketchUp, Fusion, SolidWorks, Blender): shared selection, mode-specific tools, predictable navigation, and progressive disclosure.

Sources:

- [Cinema 4D user interface](https://help.maxon.net/c4d/en-us/Content/html/5220.html)
- [Cinema 4D Object Manager](https://help.maxon.net/c4d/en-us/Content/html/5743.html)
- [Cinema 4D operation and managers](https://help.maxon.net/c4d/en-us/Content/html/5425.html)
- [SketchUp UX guidelines](https://developer.sketchup.com/article-ux-guidelines)
- [Ansys Discovery tool usage](https://developer.synopsys.com/docs/discovery/discovery-quick-reference-for-tool-usage/reference)

## 1. Viewport first

The model view is the work. Chrome exists to serve it.

- Give the viewport the center of the window and the majority of the pixels. Side panels stay narrow and collapsible.
- Keep persistent chrome to a menu/command strip, a compact view bar, the object tree, the attribute panel, and a status line.
- Put document-wide settings (units, grid, snap) in a quiet options strip or the status bar. Keep them reachable and visually secondary.
- Open a working-set banner only while a working set is active. Show Isolate, Local/Document space, and Commit there.
- Prefer pictogram tools in tight groups. Keep labels in tooltips. Wrap extra tools into overflow, a flyout, or the menu.
- Use short mouse paths. Place the tools used every minute next to the viewport.

## 2. Cinema 4D layout

Default CAD layout, left to right, matching Cinema 4D:

```text
┌ Menu / document commands ─────────────────────────────────────┐
│ Views: Plan | Draft 3D | Model | Stage | Rendering | Simulation │
│ View options: units, snap, grid                               │
├──────┬──────────────────────────────────────┬─────────────────┤
│Tools │                                      │ Objects         │
│Select│                                      │ hierarchy       │
│Move  │              Viewport                │ filter          │
│Box   │              shaded                  │ visibility      │
│...   │                                      ├─────────────────┤
│      │                                      │ Attributes      │
│      │                                      │ of selection    │
├──────┴──────────────────────────────────────┴─────────────────┤
│ Status: tool hint · selection · units · level · snap          │
│ Command line (optional, for exact input and agents)           │
└───────────────────────────────────────────────────────────────┘
```

Managers stay live together:

- Clicking in the viewport selects in the object tree and fills Attributes.
- Clicking in the object tree selects in the viewport and fills Attributes.
- Editing a value in Attributes updates the viewport immediately.
- Changing view swaps the tool strip and the default Attributes hint. The document, selection, and camera stay.

Layouts follow the task, as Cinema 4D modeling vs animation layouts do:

| View | Viewport | Tools | Attributes focus |
| --- | --- | --- | --- |
| Plan | Fitted plan of the current level | Select, Line, Circle, Rect, Wall, Dim | 2D size, level, layer, space |
| Draft 3D | Orbit shaded view | Select, Box, Extrude, Hole, Fillet | 3D size, placement |
| Model | Bridged mesh | Mesh From Solid, Weld, Optimize | Mesh / modifier |
| Stage | Lit preview | Cameras, walkthrough path, lights | Lighting and cameras |
| Rendering | Lit output of the selected camera or view | Cameras, look through, render current view, save | Cameras and render |
| Simulation | Draft 3D with red finding marks | Cadspec and geometry findings on the right; Show all, Show selected, multi-select | Validation errors |

## 3. Object Manager

The left panel is the model, named the way a designer thinks about it.

- Show the ownership hierarchy only: document or assembly root, systems, parts, then entities. Expand the first level. Collapse deep entity lists until the user opens them or filters.
- Realize child rows only when a node expands. Page long child lists so opening a large assembly never blocks the UI thread.
- Treat hierarchy, space, layer, and tag as perpendicular axes. Spaces, layers, and tags never appear as sibling branches of assemblies.
- Filter the tree by name, and by space, layer, and tag. Those filters combine with AND. Filtering expands matches and keeps ancestors visible.
- Use readable names. Show kind as a quiet suffix or icon, and show child counts on groups.
- Selecting a group selects its members and frames them.
- Selecting in the viewport highlights the matching tree row and its parents.
- Provide a visibility toggle on groups and entities, matching Cinema 4D viewport dots. Hidden objects leave the viewport and stay in the tree.
- Keep tags, layer, and space as attributes and filters. The tree itself stays a hierarchy.
- Double-click a name to rename when rename is supported. Until then, rename lives in Attributes.

## 4. Attribute Manager

The right panel always describes the current selection.

- With nothing selected, show document defaults and a one-line hint for the current mode.
- With one object selected, show name, kind, and the editable fields for that kind: size, placement, material, level, layer, space, tags.
- With many objects selected, show shared fields and mark mixed values.
- Apply edits through the same session commands the viewport and agent use.
- Keep identity (id, parent) in a collapsed Details section.
- Stay bound to the live selection. Clearing selection clears the object fields.

## 5. Feature availability

Every command has a home. Frequency decides how close that home sits to the viewport.

| Frequency | Home |
| --- | --- |
| Constant | Mode tool strip, viewport HUD, status |
| Often | Menu plus shortcut |
| Occasional | Menu, overflow, or Attributes |
| Rare / dangerous | Menu, with confirmation when data would be lost |

Rules:

- Show tools that belong to the current mode. Hide tools that belong to another mode.
- Keep a visible command enabled when it can run. When it cannot run, disable it and put the reason in the tooltip ("Select a space to isolate").
- Support both orders: select then command, or command then select. If a command needs a selection and none exists, enter a pick state and say what to pick.
- Keep the active tool selected after it finishes, unless the tool is a one-shot such as Fit.
- Esc cancels the current tool step and returns the tool to its idle state.
- Highlight the active tool in the strip.
- Put every toolbar command in a menu so it can be found and later given a shortcut.
- Keep the context menu for actions on the clicked object: Isolate, Hide, Frame, Properties.

## 6. Selection and picking

- Hover pre-highlights the object a click would take.
- Click selects. Ctrl/Cmd toggles. Shift adds. Empty click clears.
- Selection is one session state shared by viewport, tree, Attributes, isolate, and agents.
- Framing follows an explicit Frame/Fit command or a tree selection of a group. A single viewport click keeps the current camera.
- In Plan, pick the visible footprint. In 3D, pick the visible solid or mesh.

## 7. Navigation

Navigation must feel the same on a small part and on a large assembly.

- Plan: wheel zooms to cursor, middle-drag or space-drag pans, Fit frames the document or selection.
- 3D: orbit, pan, zoom to cursor, Fit.
- Standard views are one click or one key away.
- Zoom and pan speed follow the distance to the model.
- Fit runs on open and when the user asks. Camera stays put during ordinary selection clicks in the viewport.

## 8. Tools and exact input

- Each tool does one job. Split tools when the selection type changes the operation.
- Show the current tool step in the status line: "Line: pick end point. Esc ends."
- Accept typed lengths and coordinates while a tool is active.
- Keep the command line for scripts, exact verbs, and agents. The default prompt is the active tool hint.
- Snap, grid, axis lock, and continuous line are tool modifiers. Show them beside the tools, with the current state visible.

## 9. Working sets and isolation

Isolation is a temporary room, like entering a Cinema 4D group.

- Isolate subgraph from the selected assembly or part. Isolate space from a named space.
- Isolation can nest: isolate a space, then isolate a subgraph inside it. Commit returns one level.
- While isolated, show a banner: working-set name, Local or Document space, Commit, Leave.
- Local space rebases the working set to the origin and the plan elevation to the local floor.
- Commit writes by entity id into the parent document. Leave without commit asks when the working set is dirty.
- The object tree inside a working set shows that working set's hierarchy.

## 10. Feedback, undo, and safety

- One user gesture is one undo step.
- Status text reports what happened. Errors say what to do next.
- Disable Save-destructive actions until they are valid. Confirm overwrite and discard.
- Opening a document fits the view, binds the hierarchy, and selects nothing until the user picks.
- Agent commands and UI commands share one Execute path, so the UI always reflects agent edits.

## 11. Language

- Use designer words in the UI: Objects, Attributes, Plan, Isolate, Commit, Level, Space.
- Keep internal ids and GUIDs out of the primary labels.
- Tooltips are one sentence that says what the command does.
- Mode names stay stable: Plan, Draft 3D, Model, Stage.
- The default CAD chrome stays domain-neutral.

## 12. Review checklist

Before calling a CAD UI change done:

1. Open a CAD document. The plan is fitted and the object tree shows hierarchy.
2. Select in the tree, then in the viewport. Attributes, tree, and viewport agree.
3. Switch Plan / Draft 3D. Tools and Attributes follow the mode. Selection remains. Draft 3D opens as a shaded view.
4. Isolate a named space in local space. The banner appears, a member is selectable, Commit returns to the document.
5. Unavailable commands are disabled with a reason.
6. Esc cancels the active tool step.
7. The viewport still owns most of the window at 1480×920 and at the minimum size.

## Current Studio gaps this rulebook still targets

First chrome pass: menu + mode bar, Plan vs Draft 3D tools, Objects / Attributes titles, working-set banner, tool-hint command line. Objects shows the ownership hierarchy; space, layer, and tag are independent filters.

This pass added visibility dots, object context menus, hover pre-highlight, rename and classification editors in Attributes, multi-selection, Leave on the working-set banner, dirty-document confirmation, Frame selection, tool highlight, and Draft 3D overflow.

The commercial pass added typed lengths and coordinates while a draw tool is active, one-click and keyed standard 3D views, and Isolate pick-state when Isolate is chosen with nothing selected.

The market pass added shaded Draft 3D display modes, industry import/export (DXF, STL, OBJ, STEP), measure, boolean/mirror/array, prompted feature sizes, and a Render menu for plan, model, shaded stills, SVG, contact sheet, view tour, and Cycles stills. Draft 3D shows the full model; Isolate level applies to Plan.

Render… stills the current selection or the whole document. Engines are Software, Novolis Silk, Cycles, Raylib, Scene OpenGL, CPU, and Vulkan. Stage presenter switches the Scene viewport among those Scene backends.

The materials pass added a Materials menu, catalog presets, and PBR finish fields. Attributes now leads with size, placement, and material. Objects labels include kind, and consumed operands stay visible as quieter rows. Draft 3D hides Plan-only level and isolate-level controls.

Stage keeps cameras, walkthrough keys, and lighting. Rendering is the live look-through view: cameras, Render current view, and save. Cycles, Raylib, path traces, movies, sheets, and selection engines stay on the Render menu. Material pickers show prerendered spheres. The Objects tree nests physical parents, uses readable names, and can isolate a uniquely matched space from the find box. View can slice the top off for interior views.

This UX pass keeps the Objects tree live after selection, compacting Attributes into size, placement, and classification rows so Layer and Space stay on screen, and quieting Draft 3D HUD and status text. Model fits the bridged scene on entry. Stage uses the lit shaded preview and keeps the CAD document name in the title.
