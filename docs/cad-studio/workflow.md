# CAD Studio GUI workflow

This is the validation walkthrough for in-document editing. The window stays open. The document stays open. No command line is required. Work on a copy of the file. The original vessel document is left unchanged.

The sequence is: open the full model, find the bridge space, isolate that space, render the space, select the command dais and the attached chair assembly, isolate that assembly, render it from more than one angle, slope the stepped dais so it stays circular, render again, turn the chair plinth into a column, render again, save, apply the isolation back to the space, render the space, apply the isolation back to the full model, slice the top, and view the interiors from a high forward angle.

## 1. Open the full model

File > Open, choose the document, then Mode > Draft 3D. Fit the view. The shaded editor shows the whole model. Objects shows the ownership tree: Calypso, then Access and closures, Cargo and logistics, Diagnostics, Engineering systems, and Habitability and interior.

![Full model in Draft 3D](workflow/01-open-full-model.png)

Render > Current view writes a still of the same camera.

![Current-view render of the full model](workflow/01-full-current-view.png)

Opened copy: 7793 objects.

## 2. Find the bridge space

Spaces stay on the Space axis. They are not mixed into the ownership tree. In Objects, type `BRIDGE` in the find box. When exactly one space matches, Isolate space BRIDGE appears under the find box.

![Find BRIDGE and Isolate space BRIDGE](workflow/02-find-bridge.png)

## 3. Isolate the space and render it

Click Isolate space BRIDGE. Studio keeps the document open and enters an isolation for the space volume and the objects inside it. The banner shows the isolation name. Fit the view.

![Isolated BRIDGE space in Draft 3D](workflow/03-isolate-bridge.png)

![Current-view render of the isolated space](workflow/03-bridge-current-view.png)

Isolated space: 654 objects, local space.

## 4. Select the command dais and chair assembly

Type `command dais` in the find box. The tree opens to the dais under the supporting face. Select the dais, the dais top, the chair plinth, and the chair. Frame the selection. The chair sits on the plinth, and the plinth sits on the stepped circular dais.

![Dais and chair framed inside the isolated space](workflow/04-select-dais-chair.png)

## 5. Isolate that assembly and render it from several angles

Isolate > Isolate subgraph, or the isolate pictogram on the toolbar. The isolation nests. Only the dais, plinth, chair, and their children remain. Render iso, front, and right.

![Isolated dais and chair, iso](workflow/05-isolate-dais-iso.png)

![Isolated dais and chair, front](workflow/06-isolate-dais-front.png)

![Isolated dais and chair, right](workflow/07-isolate-dais-right.png)

![Current-view render of the isolated assembly](workflow/05-dais-iso.png)

Isolated assembly: 30 objects. The dais is still two circular steps.

## 6. Slope the dais so it stays circular

Select the dais solids and run Modify > Slope. The two coaxial cylinders become one circular frustum. Attributes show Diameter 2.6 m, Height 0.15 m, Top diameter 1.8 m. Render iso, front, and right.

![Dais after circular slope, iso](workflow/08-dais-sloped-iso.png)

![Dais after circular slope, front](workflow/08-dais-sloped-front.png)

![Dais after circular slope, right](workflow/08-dais-sloped-right.png)

![Current-view render after circular slope](workflow/08-dais-sloped-iso-render.png)

## 7. Turn the chair plinth into a column

Select the plinth and run Modify > Column. The plinth becomes a cylinder under the chair. Attributes show Diameter 0.4 m and Height 0.33 m. Render iso and front.

![Plinth as a column, iso](workflow/09-plinth-column-iso.png)

![Plinth as a column, front](workflow/10-plinth-column-front.png)

![Current-view render of the column](workflow/09-plinth-column-iso-render.png)

## 8. Save

File > Save writes the nested edits into the open document and stays in the current isolation. The window stays open.

![Saved while still isolated](workflow/11-saved.png)

## 9. Reintroduce the space and render it

Apply to model on the isolation banner pops one nest. The space returns with the sloped dais and the column in place. Render the space, then find `command dais` and frame the edited assembly in the room.

![Space restored after commit](workflow/12-bridge-restored.png)

![Current-view render of the restored space](workflow/12-bridge-restored-render.png)

![Edited dais framed inside the restored space](workflow/12-bridge-dais-iso.png)

![Current-view render of the edited dais in the space](workflow/12-bridge-dais-iso-render.png)

![Space front view after the edits](workflow/13-bridge-front.png)

Restored space: 653 objects. The dais top was consumed by the slope.

## 10. Return to the full model, slice the top, and look from a high forward angle

Apply to model again to leave the space. Clear the find box. View > Slice top cuts the model above the current level so the interiors on that level are visible. Orbit to a high forward angle and fit.

![Full model with the top sliced, high forward view](workflow/14-full-sliced-jaunty.png)

![Current-view render of the sliced full model](workflow/14-full-sliced-jaunty-render.png)

Full model after commit: 7792 objects. The original vessel file was not opened or saved.
