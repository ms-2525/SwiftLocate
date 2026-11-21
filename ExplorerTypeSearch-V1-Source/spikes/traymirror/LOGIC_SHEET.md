# Logic Sheet — traymirror (tray on every monitor)

**Status:** APPROVED — owner instruction 21/11/2026: "i want a very very lean
standlone app whose all purpose is to show the tray in all the monitor connected
to the laptop … Build it following @ca-autonomous-builder and in that folder only".

**Owner:** Mayan (non-coder). **Product:** a separate utility, not part of SwiftLocate.

## Purpose (one sentence)

Show a live copy of the primary Windows tray (the notification icons) on every
other connected monitor, with no configuration and no visible window chrome.

## What counts as done for this step (MVP, one step)

1. On a machine with two or more monitors, a strip of the real tray appears on
   every non-primary monitor that has a secondary taskbar, ending exactly where
   that monitor's clock begins.
2. The strip is live: a tray icon that changes on the primary changes on the
   mirror at once (it is DWM's live thumbnail, not a screenshot).
3. Idle CPU is 0.00 % and the process wakes only on display changes and Explorer
   restarts; no timer, no polling.
4. The tray strip boundaries come from Windows itself (UI Automation), not from
   a guessed pixel width or a hardcoded offset.

## Rules frozen for this step

| # | Rule | Where |
|---|---|---|
| R1 | Crop = from the first tray item to the left edge of the clock, in the primary taskbar's own coordinates, clamped to the taskbar. | `app/Geometry.cs` `Crop` |
| R2 | Mirror = right edge at the secondary taskbar's clock left, same top and height as that taskbar, never wider than the room it has. | `app/Geometry.cs` `Destination` |
| R3 | Boundaries come from UI Automation class names (`SystemTray.OmniButtonLeft` = clock, `SystemTray.OmniButtonRight` = notifications, `SystemTray.*` = icons), which are not localized. | `app/TrayBounds.cs` |
| R4 | The mirror is a borderless, topmost, no-activate tool window; the tray pixels are DWM's live thumbnail of `Shell_TrayWnd`, cropped by R1. | `app/MirrorApp.cs` |
| R5 | Rebuild on `WM_DISPLAYCHANGE` and the shell's `TaskbarCreated` message only. No timers. | `app/MirrorApp.cs` `WndProc` |
| R6 | The mirror has no window chrome, so it must have an exit: **right-click the floating strip → Exit**, and its own tray icon (Windows may park that icon in the hidden-icons overflow). | `app/MirrorApp.cs` `ShowMenu` |

## Walkthrough on the measured machine (21/11/2026)

- Primary taskbar `Shell_TrayWnd`: `0,1128 1920x72`.
- First tray item (Show Hidden Icons): x = 1421. Clock (`SystemTray.OmniButtonLeft`): x = 1749.
  So the crop is 328 x 72.
- Expected mirror on a taskbar at `1920,1128 1920x72` with its clock at 3700:
  `3372,1128 328x72` — ends exactly at the clock.
- The `--selftest` run pins these four numbers; the demo window on this
  single-monitor session showed the live strip (chevron, OneDrive, network,
  volume, battery) and used 0.000 s of CPU over 20 s idle.

## Boundaries and known limits (this step)

- **Visible only, not clickable.** Clicking a mirrored icon does nothing yet; a
  real click must be synthesized on the primary strip and its menu moved across.
  That is a separate, later step — not part of this MVP.
- **The expanded tray (hidden-icons flyout) is not mirrored.** It is a separate
  window Windows opens on the primary monitor; showing it on every monitor is a
  later step. Our own tray icon usually lands in that overflow, which is why
  right-clicking the strip is the dependable way to exit.
- **This laptop currently reports one monitor** to Win32, so the per-secondary
  placement is proven by the pure rule and the demo window, not yet by eyes on a
  second screen.
- **Runtime:** .NET 10 (framework-dependent) because the MSVC C++ toolset is not
  installed here. Measured 37 MB working set, 0.00 % idle CPU. A C++ build of the
  same design would be ~5 MB; that needs the VS C++ workload installed first.
- Overflow flyout, volume/network flyouts and hover states are out of scope for
  this step.
