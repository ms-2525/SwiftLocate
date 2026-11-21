# traymirror (spike)

A stand-alone, very lean Windows utility whose only job is to show the primary
tray (notification icons) on **every other connected monitor**, live.

This folder is a spike inside the SwiftLocate repository. It is not part of
SwiftLocate and nothing outside `spikes/traymirror/` is touched by it.

## How it works

`DwmRegisterThumbnail` is handed the primary taskbar window and a crop rectangle
covering the tray icons (from the first icon to the left edge of the clock). DWM
then composites a live copy into a borderless, topmost, no-activate window on
each secondary monitor, right-aligned to that monitor's clock.

- The app draws nothing, captures nothing and polls nothing.
- Boundaries come from UI Automation class names, which are not localized.
- The process wakes only on `WM_DISPLAYCHANGE` and Explorer's `TaskbarCreated`.
- Measured: **0.000 s CPU over 20 s idle**, 37 MB working set (see limits).

## Run

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1          # build + self-test
app\bin\Release\net10.0-windows\traymirror.exe              # normal: one mirror per secondary monitor
app\bin\Release\net10.0-windows\traymirror.exe --demo       # mirror at the primary centre (no 2nd monitor needed)
app\bin\Release\net10.0-windows\traymirror.exe --probe      # dump taskbar + UIA tree
app\bin\Release\net10.0-windows\traymirror.exe --selftest   # pure-rule checks
```

## Limits of this step

- Visible only, not clickable: clicking a mirrored icon does nothing yet.
- The **expanded tray (hidden-icons flyout)** is not mirrored: it is a separate
  window Windows opens on the primary monitor.
- **To stop it:** right-click the floating strip → **Exit**. It also adds a tray
  icon, but Windows usually parks a new icon in the hidden-icons overflow, so the
  strip menu is the dependable way.
- Requires .NET 10 (framework-dependent build). The leanest possible build is the
  same design in C++ (~5 MB); this machine has no MSVC C++ toolset, so the .NET
  host is used for the spike.
- Single-monitor sessions show the demo mirror; per-secondary placement is
  proven by the pure rule until a second monitor is connected.

See `LOGIC_SHEET.md` for the frozen rules, `EVALUATION.md` for why the upstream
traymirror repository is only a design (no code), and `CURRENT_STATE.md` for the
current state.
