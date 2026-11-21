# CURRENT_STATE — traymirror spike

LANE: feature
LOGIC_SHEET: LOGIC_SHEET.md

## Where this stopped (2026-11-21)

Step 1 (MVP: visible mirror) is **built and measured**, waiting for the owner's
eyes on a second monitor.

- `app/` — .NET 10 console/Win32 host, no WPF window, no WinForms.
  - `Geometry.cs` — pure rules R1/R2 (no Win32, no UIA).
  - `GeometryTests.cs` — 4 literal checks from the measured taskbar; run with `--selftest`.
  - `TrayBounds.cs` — UIA class-name boundary probe (R3).
  - `MirrorApp.cs` — windows + DWM thumbnails + rebuild messages (R4/R5).
  - `Probe.cs` / `UiaProbe.cs` — diagnostics behind `--probe` (window tree, UIA tree).
- Commands: `powershell -ExecutionPolicy Bypass -File build.ps1` (build + selftest);
  `traymirror.exe --probe`; `traymirror.exe --demo` (mirror at the primary centre —
  how it was checked on this single-monitor session).

## Proven

- `--selftest`: `geometry: 4 passed`.
- `--probe` on this machine: taskbar `0,1128 1920x72`; first tray item x=1421;
  clock (`SystemTray.OmniButtonLeft`) x=1749; notifications x=1860; show desktop x=1902.
- `--demo`: the live strip rendered in a borderless window (chevron, OneDrive,
  notification, network, volume, battery 31 %) — DWM thumbnail confirmed, no
  capture loop.
- `--check`: `crop 328x72 at 1421,0; mirrors 1`, exit 0 — mirror window created and
  its DWM thumbnail registered.
- Owner saw the strip on screen (21/11/2026).
- Idle: **0.000 s CPU over 20 s**, 37 MB working set, 13 threads, 312 handles.

## Exit

Right-click the floating strip → **Exit**. Its own tray icon is added too, but
Windows parks a new icon in the hidden-icons overflow (chevron), so the strip
menu is the dependable way. `Shell_NotifyIcon(NIM_ADD)` returns true; the app
prints it.

## Not done / open

- **The expanded tray (hidden-icons flyout) is not mirrored.** It is a separate
  window Windows opens on the primary monitor; mirroring it is a later step.
- No second monitor is currently reported by Win32 on this laptop, so the
  placement beside a secondary clock has not been seen on screen yet. The rule is
  pinned by `--selftest`; the demo proves the rendering.
- Not clickable (by design for this step).
- No autostart, no settings yet.
- Gate gaps: `layers` is `[]` because this is one C# project with no import
  system; the pure seam is enforced by review plus `--selftest`. `reuse`/`parity`
  run against `AI_LEDGER.md` (this folder's own).

## Next (only after the owner's check)

1. Owner connects the second monitor and runs `--demo`, then the normal mode;
   confirm the strip sits beside that monitor's clock.
2. If approved: click routing (synthesized click on the primary strip + menu
   relocation), autostart, and its own tray icon.
