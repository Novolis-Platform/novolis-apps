# Merglyph

Thin MAUI host for offline Markdown viewing via `Novolis.Maui.Markdown`. Product home is **novolis-apps** (`src/Merglyph`). Create new notes under the OS documents folder (My Documents / Personal), falling back to app storage when that folder is not writable.

- **Ship:** Windows Inno (`windows-inno`), Linux installer (`linux-tar`), and Android APK (`android-apk`) via the **Release** workflow (`Merglyph`)
- **Local:** Windows MAUI, Linux Avalonia desktop, and Android
- **Branding:** Novolis mark (`MauiIcon` / splash PNG rasters; SVG gradients are not used as Android launcher source)
- **Solution:** `src/Merglyph/Merglyph.slnx`
- **Privacy:** [PRIVACY.md](PRIVACY.md)

```powershell
pwsh -File d:\novolis\novolis-apps\scripts\run-merglyph-desktop.ps1
```

```powershell
dotnet build d:\novolis\novolis-apps\src\Merglyph\Merglyph\Merglyph.csproj -f net11.0-android -p:NovolisMauiTargetFrameworks=net11.0-android
```

See [docs/getting-started.md](../../docs/getting-started.md) and [docs/release.md](../../docs/release.md).
