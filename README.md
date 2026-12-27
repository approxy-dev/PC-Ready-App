# PCReady

PCReady is a Windows desktop app for setting up a fresh PC faster.

Instead of opening many websites one by one, you can pick apps (or a ready-made profile), then let PCReady queue downloads and installs for you.

> Former internal name: `AllInOne` (kept in code namespace for compatibility). User-facing name is **PCReady**.

## What it does

- Shows a curated app catalog (plus Winget search) for common Windows software.
- Lets you install apps one by one or as a profile (for example: Developer, Technician).
- Detects what is already installed.
- Downloads installers, verifies files (when a hash is provided), and runs installs.
- Shows progress, logs, and retry/cancel controls.

## What it changes on your computer

When you use PCReady, it may:

- Download installer files to your chosen download folder (default: your Downloads folder, under `PCReadyDownloads`).
- Install software you selected (using Winget, EXE, or MSI installers).
- Run some installers with administrator permission (UAC prompt) when required.
- Save app settings and custom profiles in:
  - `%LOCALAPPDATA%\PCReady\settings.json`
  - `%LOCALAPPDATA%\PCReady\profiles\`
- Write local logs in:
  - `%LOCALAPPDATA%\PCReady\logs\`
- Read installed-app information from Windows (registry / Winget) to show install status.

PCReady does **not** need a cloud account. It works locally on Windows.

## Requirements

- Windows 10/11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download) (to build)
- [Windows Package Manager (winget)](https://learn.microsoft.com/windows/package-manager/winget/) recommended
- Inno Setup 6 (only if you want to build the installer EXE)

## Build and run

```powershell
# Restore
dotnet restore src/AllInOne/AllInOne.csproj

# Run from source
dotnet run --project src/AllInOne/AllInOne.csproj -c Release
```

### Build distributable files

```powershell
# Builds Release, publishes self-contained + framework-dependent, creates zips,
# and builds installer if Inno Setup is installed.
.\build.ps1
```

Build outputs go to `dist/` (zips, publish folders, checksums, and optional setup EXE).

## Project structure

- `src/AllInOne/` — WPF desktop app (MVVM)
- `src/AllInOne/app_catalog.json` — app catalog data
- `src/AllInOne/Assets/Icons/` — app icons
- `installer/` — Inno Setup script
- `build.ps1` — local build/publish script

## Safety notes

- Only install software you trust and have the right to use.
- Review installer/source URLs before distributing a modified catalog.
- Do not commit secrets (API keys, tokens, passwords). This repo does not include a `.env` or API keys.
- If a secret is ever committed by accident, revoke/rotate it immediately and rewrite Git history before sharing.

## License and sharing rights

This project is licensed under the MIT License (see `LICENSE`).

Before publishing or sharing your fork, make sure you have rights to share:

- Code you wrote (and any code copied from others).
- App icons/logos/brand assets in `src/AllInOne/Assets/` (brand marks may belong to their owners).
- Any bundled installers, binaries, or third-party tools.
- Any workplace/employer-related code or assets.

If you are not sure about an asset's license, remove it or replace it with one you have permission to use.

## Disclaimer

PCReady is provided as-is. You are responsible for how you use it and for complying with software licenses, Windows licensing terms, and local laws.
