# AGENTS.md — traymirror spike (stand-alone, inside spikes/traymirror only)

Read `CURRENT_STATE.md` first; it says where the last agent stopped.
Never edit outside `spikes/traymirror/` — this folder is not part of SwiftLocate
and must not change SwiftLocate's build, scripts or docs.

**Project layout:** one C# project in `app/` (`traymirror.csproj`, `net10.0-windows`,
no WPF window, no WinForms).
- `app/Geometry.cs` — pure rules (Rect, Crop, Destination). No Win32, no UIA; keep it that way.
- `app/GeometryTests.cs` — literal checks, run by `--selftest`; add a case with every rule change.
- `app/Native.cs`, `app/Native.Extensions.cs` — every P/Invoke, one home.
- `app/TrayBounds.cs` — UI Automation boundary probe (class names, never visible names).
- `app/MirrorApp.cs` — windows, DWM thumbnails, message-driven rebuild.
- `app/Probe.cs`, `app/UiaProbe.cs` — diagnostics behind `--probe`.
- `docs/specs/` — the upstream traymirror design (MIT) kept for reference.

**Commands**
- Build + self-test: `powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1`
  (must print `geometry: N passed`; non-zero exit is a failure).
- Diagnostics: `app\bin\Release\net10.0-windows\traymirror.exe --probe`.
- Proof mode (exits 0): `...\traymirror.exe --check` — prints the measured crop and the mirror count.
- Demo (no second monitor needed): `...\traymirror.exe --demo`.
- Gate: `node scripts/ca/checkpoint.mjs` then `node scripts/ca/gate.mjs` from this folder.
  Hand-over: `node scripts/ca/handover.mjs`.

**Rules for this project**
- No timers and no polling; every rebuild is a Windows message.
- The app draws nothing: the tray pixels are DWM's thumbnail. Do not add a
  screenshot loop or per-icon rendering.
- Visible names are localized; match UIA `ClassName`, never `Name`.
- One binary, one process; do not add frameworks, packages or services.
