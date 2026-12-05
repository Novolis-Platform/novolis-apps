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
