# AI_LEDGER — traymirror spike (this folder only)

Architecture source of truth for the stand-alone app in `spikes/traymirror/`.
It is not part of SwiftLocate.

## Modules (one line each)

- `app/Geometry.cs` — `Rect`, `Geometry.Crop` (R1), `Geometry.Destination` (R2). Pure.
- `app/GeometryTests.cs` — literal proofs of R1/R2 from the measured taskbar.
- `app/Native.cs`, `app/Native.Extensions.cs` — all P/Invoke (user32, dwmapi, ole32, shcore).
- `app/TrayBounds.cs` — UIA boundary read + taskbar enumeration (R3).
- `app/MirrorApp.cs` — mirror windows, DWM thumbnail registration, message rebuild (R4/R5), exit menu (R6), `--check` proof mode.
- `app/Probe.cs` — window-tree dump (`--probe`).
- `app/UiaProbe.cs` — UIA tree dump (`--probe`).
- `app/Program.cs` — argument dispatch: `--probe`, `--selftest`, normal, `--demo`.

## Decisions

- Renderer: DWM thumbnail of `Shell_TrayWnd`. No capture, no per-icon drawing.
- Boundaries: UI Automation class names (`SystemTray.OmniButtonLeft` = clock,
  `SystemTray.OmniButtonRight` = notifications, `SystemTray.*` = icons). Names are
  localized, class names are not.
- Runtime: .NET 10 framework-dependent (MSVC C++ toolset not installed on this
  machine). Same design in C++ would be ~5 MB instead of ~37 MB.
- No timers; `WM_DISPLAYCHANGE` and `TaskbarCreated` drive rebuilds.

## Measured

- 2026-11-21: taskbar 0,1128 1920x72; icons start 1421; clock 1749; crop 328x72.
- Idle 0.000 s CPU / 20 s; 37 MB working set; 13 threads.
