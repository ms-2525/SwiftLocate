# ExplorerTypeSearch

## Install and run (users)

Unzip the whole `SwiftLocate-Release-v<version>-win-x64.zip` folder anywhere and run `SwiftLocate_Release.exe` from inside it. The plain-English guide is [docs/USER_GUIDE.md](docs/USER_GUIDE.md); it is also shipped inside the zip as `USER_GUIDE.md`. The sections below are for developers.

A small Windows utility that adds a Listary-style type-to-search interaction to File Explorer.

## Product boundary

- Windows 10/11 x64.
- A normal name in the open folder is read from that folder. Everything is required for matches inside subfolders and for a name containing `*` or `?`.
- Typing starts a search in a File Explorer file list, and in the file list of an Open, Save, or Select Folder window.
- Typing a printable character starts a search session.
- Include subfolders is off until it is turned on. Off lists only the open folder. On adds matches inside subfolders.
- Results are shown in a borderless WPF popup attached to the Explorer window.
- Esc cancels. Backspace edits. Up/Down changes selection. Enter opens/selects.
- The popup never becomes the normal application main window.

This repository is a development starter, not a signed production installer.

## Prerequisites

1. Windows 10/11 x64.
2. .NET 10 SDK.
3. Everything x64 running in the background (verified against 1.4.1; a newer x64 build is fine — no version gate in code).
4. Everything SDK `Everything64.dll` copied to `src/ExplorerTypeSearch/Native/Everything64.dll`.

Run `scripts/Get-EverythingSdk.ps1` on Windows to download the official SDK and copy the x64 DLL.

## Build

```powershell
dotnet build -p:Platform=x64 -warnaserror
dotnet test -p:Platform=x64 --filter Category!=Live
```

The program to run is the Release publish `src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Release.exe`, produced by `scripts\Build-Release.ps1`. Do not use `PublishSingleFile`.

## Publish

Two publishes of the same program (owner split 2026-10-11):

- **Release** — the exe you run, self-contained **folder**, Information-only logging: `scripts/Build-Release.ps1`.
- **Dev** — the diagnostics copy, a Debug build that logs Debug: `scripts/Build-Dev.ps1`.

`scripts/Rebuild-SwiftLocate.ps1` runs the non-live test gate, publishes both, keeps exactly those two publish folders, deletes every other exe under the project folder (stale `SwiftLocate*.exe` copies, plus the build-only `apphost.exe` / `createdump.exe` / `testhost.exe`), writes both repo-root zips (`SwiftLocate-Release-v<version>-win-x64.zip` and `SwiftLocate-Dev-v<version>-win-x64.zip`, version read from the csproj, `*.pdb` and any `log.md` / `settings.json` left out), then starts the Release program.

Single-file publish is banned: Release crashes at startup inside WPF HwndSubclass (`DllNotFoundException` in `SetWindowLongPtrWndProc`, proven 2026-09-10). `PublishSingleFile` is `false` in the csproj; do not pass `-p:PublishSingleFile=true`.

```powershell
powershell -ExecutionPolicy Bypass -File scripts\Build-Release.ps1
powershell -ExecutionPolicy Bypass -File scripts\Build-Dev.ps1
```

## Important

The global keyboard hook is deliberately minimal. The callback must never perform search, COM calls, disk I/O, WPF work, or logging synchronously. It only identifies relevant keystrokes and posts work to the application's dispatcher.

Before production use, run the complete manual/UI test matrix in `docs/TEST-PLAN.md`.
