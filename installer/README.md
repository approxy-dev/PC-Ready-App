# PCReady Installer

This folder contains the Windows installer definition for PCReady.

## Prerequisites

* .NET 8 SDK
* Inno Setup 6 — download from https://jrsoftware.org/isdl.php
  * Default install path `C:\Program Files (x86)\Inno Setup 6\ISCC.exe` is auto-detected by `build.ps1`.

## Build

From repo root:

```powershell
# 1. Build portable publishes + zips, then compile installer (if ISCC found)
.\build.ps1

# 2. Or compile installer only (after publish already done)
& "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer\PCReady.iss

# Output: dist\PCReady-Setup-v1.10.0-win-x64.exe
```

If Inno Setup is not installed, `build.ps1` will still produce the portable zips in `dist\` which are ready for sharing (`dist\PCReady-v1.10.0-win-x64-portable-selfcontained.zip`).

## What the installer does

* Installs to `{ProgramFiles}\PCReady\PCReady.exe` (or user-chosen folder)
* Creates Start Menu shortcut + optional Desktop shortcut
* Registers Add/Remove Programs entry with uninstaller
* Bundles self-contained `PCReady.exe` — no .NET runtime prerequisite
* Preserves `%LOCALAPPDATA%\PCReady\profiles` and `settings.json` on uninstall; only clears `logs` cache via `UninstallDelete`.

## Customization

Edit `installer/PCReady.iss`:

* `AppVersion` — bump when releasing
* `DefaultDirName` — change install location
* `Compression` — `lzma2/ultra64` gives smallest installer
* `PrivilegesRequired` — `lowest` allows per-user install prompt; change to `admin` to force elevation
* Signing: uncomment `SignTool` line and configure `signtool.exe` with your certificate.
