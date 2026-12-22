<!-- novolis-marketing:start -->
<p align="center">
  <a href="https://github.com/Novolis-Platform">
    <img src="https://raw.githubusercontent.com/Novolis-Platform/.github/main/brand/logo-brand-transparent.svg" width="360" alt="Novolis"/>
  </a>
</p>

<p align="center">
  <img src="https://raw.githubusercontent.com/Novolis-Platform/.github/main/brand/banners/novolis-apps.svg" width="100%" alt="novolis-apps"/>
</p>

<p align="center">
  <strong>Production products on NuGet only</strong><br/>
  Production Avalonia apps, Android bundles, and installers composed entirely from Novolis packages.
</p>

<p align="center">
  <a href="https://novolis-platform.github.io/.github/novolis-apps/"><img src="https://img.shields.io/badge/docs-portfolio-0a7ea3" alt="docs"/></a>
  <a href="https://github.com/Novolis-Platform/novolis-apps/actions"><img src="https://img.shields.io/github/actions/workflow/status/Novolis-Platform/novolis-apps/merge.yml?branch=main&label=merge&logo=github" alt="merge"/></a>
  <a href="https://github.com/orgs/Novolis-Platform/packages?repo_name=novolis-apps"><img src="https://img.shields.io/badge/packages-GitHub%20Packages-0a7ea3?logo=nuget" alt="packages"/></a>
  <a href="https://github.com/Novolis-Platform"><img src="https://img.shields.io/badge/org-Novolis--Platform-111827" alt="org"/></a>
</p>

<p align="center">
  <a href="https://novolis-platform.github.io/.github/novolis-apps/">Docs</a>
  ·
  <a href="https://nuget.pkg.github.com/Novolis-Platform/index.json"><code>https://nuget.pkg.github.com/Novolis-Platform/index.json</code></a>
  ·
  <a href="https://github.com/Novolis-Platform/.github/blob/main/profile/README.md">Org landing</a>
  ·
  <a href="https://github.com/Novolis-Platform/novolis-governance">Governance</a>
</p>

---
<!-- novolis-marketing:end -->
# novolis-apps

Production applications built exclusively from **NuGet packages** (`PackageReference` to `Novolis.*` on GitHub Packages). Authoritative catalog: [`build/apps.json`](build/apps.json). Every `src/` tree declares at least one **Ship** channel — there is no empty-Ship / “internal only” holding state.

## Quick start (one app)

```powershell
pwsh -File d:\novolis\novolis-governance\scripts\configure-gpr-user-nuget.ps1
dotnet restore d:\novolis\novolis-apps\src\CadStudio\CadStudio.slnx
dotnet build d:\novolis\novolis-apps\src\CadStudio\CadStudio.slnx --no-restore
dotnet run --project d:\novolis\novolis-apps\src\CadStudio\CadStudio.csproj
```

Regenerate solutions after editing the manifest:

```powershell
dotnet run --project d:\novolis\novolis-apps\tools\AppsManifest\AppsManifest.csproj -- generate-solutions --repo d:\novolis\novolis-apps
```

`Novolis.Apps.slnx` is a Linux-safe aggregate for local discovery only — not the default CI/release graph.

## Local versus Ship

| | Meaning |
|---|---|
| **Local** | Platforms you can restore/build/debug (may include Linux or Windows MAUI without shipping them) |
| **Ship** | GitHub Release channels that produce artifacts (`windows-inno`, `linux-tar`, `android-apk`) |

Linux desktop apps that already run on Linux ship `linux-tar`: a per-user installer and a portable tarball. Windows-only hosts stay on `windows-inno`.

## Releases

PR/merge CI validates **changed apps only** (scoped solutions + tests; Android compile when declared). The manual **Release** workflow attempts every declared `ship` channel and publishes complete downloads even when another build fails. See [release and recovery](docs/release.md).

| Channel | Artifacts |
|---------|-----------|
| `windows-inno` | Per-user Inno under `%LocalAppData%\Programs\Novolis\…` + one installer `.exe` per app + SHA-256 |
| `android-apk` | Installable APK + SHA-256 |
| `linux-tar` | Per-user `.run` installer under `~/.local/share/novolis/programs/…` plus a self-contained `linux-x64` tarball |

Version format: `YEAR.MAJOR.MINOR.BUILD` from `build/version.json` plus workflow run number.

Google Play delivery is intentionally separate from these GitHub Release
channels. Apps opt in with `release.googlePlay.enabled` in
[`build/apps.json`](build/apps.json). Run
`.github/workflows/play-store.yml` with an existing release tag to build and
upload the matching signed AAB to an internal, closed, open, or production
track. Play delivery requires persistent upload-key secrets and the
`GOOGLE_PLAY_SERVICE_ACCOUNT_JSON` GitHub Environment secret; it never uses the
adhoc APK fallback.

Apps using the direct-release updater publish a validated `Novolis.Update.json`
beside every release's artifacts. The updater notifies, links, downloads, and
hands off to the host or platform; it does not silently replace a running
application. Store-managed builds are excluded. See
[docs/updates.md](docs/updates.md).

```powershell
pwsh -File d:\novolis\novolis-apps\scripts\build-installer.ps1 -App CadStudio
```

## Apps (from manifest)

| App | Stack | Ship | Local |
|-----|-------|------|-------|
| Books Writer Studio | avalonia-desktop | windows-inno, linux-tar | windows, linux |
| Novolis CAD Studio | avalonia-desktop | windows-inno, linux-tar | windows, linux |
| Sketch Studio | avalonia-mobile | windows-inno, linux-tar, android-apk | windows, linux, android |
| Sins of a Capitalism Tycoon | avalonia-mobile | windows-inno, linux-tar, android-apk | windows, linux, android |
| Live Studio | avalonia-desktop | windows-inno | windows, linux |
| Books Mobile | avalonia-mobile | windows-inno, android-apk | windows, linux, android |
| Read Aloud | avalonia-mobile | windows-inno, android-apk | windows, linux, android |
| Presence Ledger | avalonia-mobile | windows-inno, android-apk | windows, linux, android |
| Novolis Maps | avalonia-mobile | windows-inno, android-apk | windows, linux, android |
| Merglyph | maui | windows-inno, linux-tar, android-apk | windows, linux, android |
| Novolis PDF Reader | maui | windows-inno, linux-tar, android-apk | windows, linux, android |
| Novolis Quiet Video | android | android-apk | android |

List programmatically: `dotnet run --project d:\novolis\novolis-apps\tools\AppsManifest\AppsManifest.csproj -- list`

## Related

- [docs/design.md](docs/design.md)
- [docs/release.md](docs/release.md)
- [docs/updates.md](docs/updates.md)
- [docs/getting-started.md](docs/getting-started.md)
- [installer-data-lifecycle](https://github.com/Novolis-Platform/novolis-governance/blob/main/docs/installer-data-lifecycle.md)
- [nuget-only-policy](https://github.com/Novolis-Platform/novolis-governance/blob/main/docs/nuget-only-policy.md)
