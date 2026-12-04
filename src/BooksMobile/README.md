# Books Mobile

Avalonia **Android + Windows desktop** companion for [frankhaugen/books](https://github.com/frankhaugen/books): **Sign in with GitHub** (passkey / GitHub app), sparse `src/` (NMP/1) mirror, markdown editing, chapter TTS, **Pull** and **Save/Commit/Push**.

Composes a Narrow `AuthoringWorkspace` (`Novolis.Avalonia.Layout`) — stacked nav / primary / context — with the same region vocabulary as BooksWriterStudio Wide. Domain ops stay in `Novolis.Manuscript*` libraries; this host owns sync, light edit, and full-chapter listen (no publish).

**Windows** ships on [GitHub Releases](https://github.com/Novolis-Platform/novolis-apps/releases) as a per-user Inno installer and portable zip. **Android APK** is local deploy only (not CI-released).

## Projects

| Project | Path | Role |
|---------|------|------|
| `BooksMobile` | `BooksMobile/` | Shared UI, GitHub session, markdown editor, voice services |
| `BooksMobile.Desktop` | `BooksMobile.Desktop/` | Windows desktop head (`WinExe`) — release catalog |
| `BooksMobile.Android` | `BooksMobile.Android/` | Android APK (`net11.0-android`, API 23+) — local only |

## Platforms

| Target | SDK / RID | Notes |
|--------|-----------|-------|
| Windows desktop | Avalonia Desktop | Installer + portable zip on merge to `main` |
| Android | `net11.0-android` | Deploy via `adb`; APK not CI-released |

## Composition

| Layer | Role in Mobile |
|-------|----------------|
| `Novolis.Avalonia.Layout` | Narrow `AuthoringWorkspace` (nav / primary / context) |
| `Novolis.Avalonia.Markdown` | Editor + preview |
| `Novolis.Manuscript` | NMP/1 / catalog workspace façade |
| App host | GitHub session, sync, listen — thin composition only |

Grain and library-vs-CLI rules:

- `d:\novolis\novolis-governance\docs\avalonia-composition-grain.md`
- `d:\novolis\novolis-governance\docs\library-vs-cli.md`

## Releases (Windows)

Published on merge to `main` as `BooksMobileSetup-{version}-win-x64.exe` and `BooksMobile-{version}-win-x64.zip`. Per-user install under `%LOCALAPPDATA%\Programs\Novolis\Books Mobile`. See [novolis-apps release catalog](../../README.md#releases).

```powershell
pwsh -File d:\novolis\novolis-apps\scripts\build-installer.ps1 -App BooksMobile
```

## Run (Desktop)

```powershell
pwsh -File d:\novolis\novolis-apps\scripts\run-booksmobile-desktop.ps1
```

Local workspace (no GitHub sign-in):

```powershell
pwsh -File d:\novolis\novolis-apps\scripts\run-booksmobile-desktop.ps1 -LocalReview
pwsh -File d:\novolis\novolis-apps\scripts\run-booksmobile-desktop.ps1 -LocalWorkspace "D:\path\to\repo"
```

Or directly:

```powershell
dotnet run --project d:\novolis\novolis-apps\src\BooksMobile\BooksMobile.Desktop
```

## Deploy (Android)

```powershell
pwsh -File d:\novolis\novolis-apps\scripts\deploy-booksmobile-android.ps1 -Serial <device-serial>
```

Requires Android SDK / workload and a connected device or emulator. APK is never uploaded to GitHub Releases.

## Sign-in (passkey)

Login uses GitHub OAuth **Device Flow**: the app opens GitHub in the browser/Custom Tabs; you approve with a passkey, GitHub app, or password. You never paste a PAT.

GitHub requires a public **OAuth App Client ID** (not a secret):

1. [New OAuth App](https://github.com/settings/applications/new) — name `Novolis BooksMobile`, enable **Device Flow**
2. Copy the **Client ID** into `BooksMobileOptions.DefaultGitHubClientId` or set `BOOKSMOBILE_GITHUB_CLIENT_ID`

After that, the app only shows **Sign in with GitHub**.

### OAuth scopes

Device Flow requests the **`repo`** scope so the sparse mirror and work-issue stores can read/write the private [`frankhaugen/books`](https://github.com/frankhaugen/books) repository (content tree, labels, Issues, and `.github/ISSUE_TEMPLATE`).

### Work pane

On a book screen (not Review mode), Books Mobile maps each novel id to a work project with membership label `novel:{id}` and lists/creates/closes GitHub Issues via `Novolis.Work.GitHub` using the same stored device token. Manuscript packages stay free of Issues types.

## Packages

Consumes GitHub Packages `2027.0.*`:

| Package | Role |
|---------|------|
| `Novolis.Avalonia.Mobile` / `.Desktop` / `.Android` | Cross-platform shell |
| `Novolis.Avalonia.Layout` | Narrow `AuthoringWorkspace` (nav / primary / context) |
| `Novolis.Avalonia.Markdown` | Editor + preview |
| `Novolis.IO.GitHub` | Device-flow auth, sparse clone, commit/push |
| `Novolis.Work.Abstractions` / `Novolis.Work.GitHub` | Provider-free work contracts + GitHub Issues adapter |
| `Novolis.Manuscript` | NMP/1 / catalog workspace façade |
| `Novolis.Avalonia.Speech` | Device voice and optional user-owned Azure Speech |
| `Novolis.Audio.Voice.Platform.Android` / `.Windows` | Local device voice playback |

## Local development (ProjectReference mode)

For sibling Mobile/Markdown/IO packages, open **`d:\novolis\Novolis.Platform.slnx`** or:

```powershell
dotnet build d:\novolis\novolis-apps\src\BooksMobile\BooksMobile.Desktop -p:NovolisUseProjectReferences=true
```

Committed builds use **NuGet-only** (GitHub Packages + nuget.org). No local folder feeds.
