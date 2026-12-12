# Books Writer Studio

Avalonia desktop authoring host for editing chapters, checking metadata, previewing and saving PDFs, reviewing references, speaking selected text, and pushing manuscript changes.

## Run

```powershell
dotnet run --project d:\novolis\novolis-apps\src\BooksWriterStudio
dotnet run --project d:\novolis\novolis-apps\src\BooksWriterStudio -- "D:\path\to\books-repo"
```

Workspace roots are detected via `manuscript.yaml` (NMP/1) or legacy `content/series` / `content/books`.

The chapter editor shows the full Markdown source, including YAML fences and
comments, the heading, and chapter info boxes. The status line reports metadata
errors as you edit; **Check** lists them all. An unsupported frontmatter key or
info-box tag must be corrected before saving the chapter. Recovery still keeps
unfinished drafts. Reader previews and exports omit author-only metadata.

Use **Preview → PDF → Save PDF** to save the typeset chapter without saving
over the Markdown. The same action in a created packet saves the reader copy.

Right-click a chapter in the chapter list and choose **Add before** or **Add
after**. Enter the new chapter name and confirm to open it. Studio numbers
the book’s main chapters from 1 in the resulting order; the introductory
front matter and appendices keep their filenames.

**Work** lists GitHub issues for the open book when the library remote is a
GitHub repository and you are signed in. Starting an item keeps it active.
**Push changes** links that item in the commit. Check **Close the work item
after a successful push** only when the push should close it. A failed push
leaves the item open. The book’s membership label is `novel:{bookId}`, the
same label Books Mobile uses.

Local multi-repo iteration: open `d:\novolis\Novolis.Platform.slnx` (ProjectReference mode). Released builds restore **nuget.org + GitHub Packages** only.

Speech uses the same `Novolis.Avalonia.Speech` front as Read Aloud (`SpeechFront` + Windows secure store + optional Azure MP3). The studio launches without Azure. Speak / audiobook generation needs a saved Speech connection — the same store Read Aloud uses, or a one-time import from `NOVOLIS_AZURE_SPEECH_ENDPOINT` and `NOVOLIS_AZURE_SPEECH_KEY`.

```powershell
dotnet test d:\novolis\novolis-apps\tests\BooksWriterStudio.Unit\BooksWriterStudio.Unit.csproj -p:NovolisUseProjectReferences=true
```

## Cartography

The **Cartography** workspace is an independent, session-only stellar mapping tool. It does not read, modify, or derive data from books, chapters, or canon. Open it from the library or the left navigation, including when no book repository is loaded. Its initial field is the code-generated `CatalogPacks.HygFull500pc` pack (97,779 systems within 500 pc); the Catalog source control can switch between the generated 150 pc, 250 pc, and 500 pc full-volume packs. “Full volume” means the selected HYG radius without the separate coreward/spinward directional filter, not a complete census of every star. Added waypoints remain session-only.

The galactocentric frame is intentionally explicit:

- Global `+X` points rimward on a fixed galactic reference ray.
- Global `+Y` points spinward.
- Global `+Z` points to galactic north.
- The code-generated Astro pack is Sol-centered with local `+X` coreward; the cartography layer converts it to galactocentric `+X` rimward so sectors can be read directly.
- In local Sol-centered views, `+coreward` is `-X`; distances are light-years.
- The galactocentric-plane display uses a radial display basis: coreward is up and spinward is right. Stored positions remain galactocentric Cartesian coordinates.

Sector codes use zero-based numeric indices: `AZnn-Rnn`. The first number is one of 100 azimuth slices around the galaxy, each 3.6 degrees wide; the second is a 1,000 ly radial band from the core. Thus `AZ00-R00` is the innermost zero-based cell. Sector boundaries are half a slice off the reference ray, and Sol is placed at 7.2 degrees—the centre of the `AZ02` angular slice—inside radial band `R26`, rather than being used as the meridian. Sector codes remain galactocentric even when a map is projected around another local anchor.

The galactocentric-plane view fits the plotted field at local scale so the code-generated stars remain legible; a top-center coreward indicator preserves the galactic orientation without compressing the 500 pc field against the roughly 26,750 ly core–Sol distance. Local-plane and elevation projections also fit the plotted field for route work. The workspace supports adding waypoints, a maximum-hop network, shortest-path route planning, pan/zoom and labels, plus standalone SVG and PNG export.

The **Sol sector** view is the explicit sector check: it filters the full generated galactocentric catalog to `AZ02-R26`, draws the 26,000–27,000 ly / 3.6-degree sector frame, and keeps Sol marked inside the slice. The directional +coreward/+spinward pack remains available as a separate code-generated diagnostic, but it is not the cartography default.

The map viewport supports drag-to-pan and wheel zoom, with visible minus/plus/Fit controls and an **Expand map** toggle that hides the tools column. The Catalog filters panel supports name/id search, sector prefixes or exact sector codes, spectral groups, distance from Sol, galactocentric radial shells, galactic `Z`, luminosity, absolute magnitude, named-only, and Sol-slice filtering. Quick presets cover all systems, near-Sol (100 ly), the Sol slice, and bright systems (at least 1 L☉); filtered SVG export follows the visible selection. The lower-right overview minimap shows the galaxy disc, core, Sol, and the active/reference sector; it uses the same `↑ coreward / → spinward` basis as the main Galactic-plane view. Clicking or dragging it recenters the main map through the galactocentric-to-local projection.

## Composition

| Layer | Role in Studio |
|-------|----------------|
| `Novolis.Avalonia.Markdown` | Shared source editor, Markdown preview and zoom controls |
| `Novolis.Avalonia.Controls` / Studio / GraphicalProfile | Dialogs, window chrome, status feedback and theme |
| `Novolis.Avalonia.Work` | Work list, start field, and the close-after-push choice |
| `Novolis.Work.GitHub` | GitHub issues for the book and commit-message linking |
| `Novolis.Manuscript*` | Catalog, vocabulary validation, chapter resequencing, metrics and print layout |
| App host | DI composition, the current writer session, and UI commands for the active view |

Grain and library-vs-CLI rules:

- `d:\novolis\novolis-governance\docs\avalonia-composition-grain.md`
- `d:\novolis\novolis-governance\docs\library-vs-cli.md`

## Packages

Key consumers: `Novolis.Manuscript`, `Novolis.Manuscript.IO`, `Novolis.Manuscript.Metrics`, `Novolis.Manuscript.Editorial`, `Novolis.Manuscript.Export.*`, `Novolis.Audio.Voice.Manuscript`, `Novolis.Avalonia.Layout` / Studio / Controls / Themes, `Novolis.IO.*`.

## Shortcuts

| Shortcut | Action |
|----------|--------|
| Ctrl+S | Save |
| Ctrl+P | Go to chapter |
| Ctrl+Shift+Space | Speak selection |
| F11 | Focus mode |

## Spellcheck

Optional: place `en_US.aff` / `en_US.dic` under `Assets/Dictionaries` (or LocalAppData `Novolis/BooksWriterStudio/Dictionaries`). Use **Check spelling** in the editor toolbar when loaded.

## Related

| App / dogfood | Role |
|---------------|------|
| `BooksMobile` | Narrow `AuthoringWorkspace` field companion (sync + listen) |
| `novolis-dogfooding/apps/manuscript/ManuscriptSmoke` | Manuscript pipeline smoke |
