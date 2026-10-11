# ExplorerTypeSearch

A small Windows utility that adds a Listary-style type-to-search interaction to File Explorer.

## Product boundary

- Windows 10/11 x64.
- Everything is mandatory and is the search/indexing engine.
- The utility only activates while a File Explorer window is foreground.
- Typing a printable character starts a search session.
- Search is restricted recursively to the current Explorer folder.
- Results are shown in a borderless WPF popup attached to the Explorer window.
- Esc cancels. Backspace edits. Up/Down changes selection. Enter opens/selects.
- The popup never becomes the normal application main window.

This repository is a development starter, not a signed production installer.

## Prerequisites

1. Windows 10/11 x64.
2. .NET 10 SDK.
3. Everything 1.5+ running in the background.
4. Everything SDK `Everything64.dll` copied to `src/ExplorerTypeSearch/Native/Everything64.dll`.

Run `scripts/Get-EverythingSdk.ps1` on Windows to download the official SDK and copy the x64 DLL.

## Build

```powershell
dotnet restore
dotnet build -c Debug
dotnet run --project src/ExplorerTypeSearch
```

## Publish

Two publishes of the same program (owner split 2026-10-11):

- **Release** — the exe you run, self-contained **folder**, Information-only logging: `scripts/Build-Release.ps1`.
- **Dev** — the diagnostics copy, a Debug build that logs Debug: `scripts/Build-Dev.ps1`.

`scripts/Rebuild-SwiftLocate.ps1` publishes both, keeps exactly those two copies, and starts nothing.

Single-file publish is banned: Release crashes at startup inside WPF HwndSubclass (`DllNotFoundException` in `SetWindowLongPtrWndProc`, proven 2026-09-10). `PublishSingleFile` is `false` in the csproj; do not pass `-p:PublishSingleFile=true`.

```powershell
powershell -ExecutionPolicy Bypass -File scripts\Build-Release.ps1
powershell -ExecutionPolicy Bypass -File scripts\Build-Dev.ps1
```

## Important

The global keyboard hook is deliberately minimal. The callback must never perform search, COM calls, disk I/O, WPF work, or logging synchronously. It only identifies relevant keystrokes and posts work to the application's dispatcher.

Before production use, run the complete manual/UI test matrix in `docs/TEST-PLAN.md`.
