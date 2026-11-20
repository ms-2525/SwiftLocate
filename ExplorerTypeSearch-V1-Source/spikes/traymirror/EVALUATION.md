# traymirror — evaluation (2026-11-20)

Source: https://github.com/latticelabs-au/traymirror (MIT, `LICENSE` beside this file).
This folder is a stand-alone reference. Nothing here is referenced by, or built with,
`src/ExplorerTypeSearch`.

## Verdict: there is no code to copy

The repository is a **scaffold**, not an application.

| Fact | Evidence |
|---|---|
| 18 files total, **zero source files** | full `main` tree: `.editorconfig`, `.gitattributes`, `.gitignore`, `CHANGELOG.md`, `CLAUDE.md`, `CONTRIBUTING.md`, `Directory.Build.props`, `global.json`, `LICENSE`, `README.md`, issue/PR templates, `ci.yml`, `release.yml`, one design doc |
| Never had any source, on any branch or in history | `git log --all --diff-filter=A --name-only` lists the same 18 files; only branch is `main` |
| No releases, no tags | GitHub releases API is empty |
| The repo says so itself | `CHANGELOG.md`: "The solution layout (`traymirror.sln` and the three project directories) is documented as intent but is **not yet present on disk**." |
| 6 commits, 5 of them Dependabot bumps; the only real commit is 2026-08-10 "scaffold repository with design spec, ci, and release workflows" | commit list |
| CI cannot have ever passed | `ci.yml`/`release.yml` reference a solution and three projects that do not exist |

So "copy the repo and make it ours" means **writing the whole utility from scratch**. The only
portable asset is the design document (below), and the MIT licence makes reusing it legal with
attribution.

## The one thing worth keeping: the design spec

`docs/specs/2026-08-10-traymirror-design.md` is genuinely good work — better than the repository
deserves:

- **Measured, not assumed.** A concrete baseline on Windows 11 24H2 (build 26100): taskbar rects,
  and a UI Automation table showing exactly which tray items exist on the primary and are absent on
  the secondary.
- **Rejected alternatives with reasons** — DLL injection into `explorer.exe` (rejected permanently,
  for EDR/corporate safety), `ReadProcessMemory` of `ToolbarWindow32` (measured as gone on 24H2),
  and per-icon capture/redraw (rejected for cost and fidelity).
- **A chosen approach that was proven before writing the spec**: `DwmRegisterThumbnail` +
  `DwmUpdateThumbnailProperties` with a crop rectangle over the primary taskbar's tray strip. The
  spec reports both calls returning `S_OK` and the thumbnail changing live when the volume icon
  changed. If true, this deletes the capture loop, bitmap cache, invalidation, theme and DPI work.
- **Honest phase split and one declared open risk**: whether XAML island flyouts (Volume/Network
  quick settings) can be relocated like classic `#32768` menus. Phase 4 is explicitly uncosted.
- **Non-goals stated**: no injection, no memory reading, no reimplementation of the tray.

## What it would cost us to build

Phase 1 (visual mirror only: UIA boundary probe, one mirror window per secondary monitor, DWM
thumbnail registration, positioning, monitor/DPI/Explorer-restart resilience) is a real but
bounded job — order of a day or two of careful work, plus a test harness that registers synthetic
tray icons.

Phase 2 (making the mirror clickable) is where it stops being cheap: coordinate translation,
synthesised clicks onto the primary taskbar, and relocating the resulting menus across monitors
with two out-of-process `SetWinEventHook` registrations.

Phase 3 (overflow flyout) and phase 4 (quick-settings flyouts) are unverified. Phase 4 is the one
that can turn into writing our own volume and network panels.

## Recommendation

1. **Do not build this to reach SwiftLocate's own menu.** That need is ~20 lines: open the existing
   tray `ContextMenuStrip` at the mouse pointer on the active monitor. No third-party
   compatibility surface, no Explorer coupling.
2. **Do not build this as a tray clone either** unless it is wanted as its own product. Free
   Windhawk "Taskbar multi-tray", or paid DisplayFusion Pro, already solve the general case; both
   are cheaper than owning a DWM/UIA/hook utility that must be re-verified against every Windows
   build.
3. **If it is built anyway**, start here in `spikes/`, phase 1 only, and prove two things on this
   machine before any product work: (a) the UIA boundary probe still returns the documented
   boundaries on the installed Windows build, and (b) a DWM thumbnail of the tray strip renders
   and moves correctly with DPI changes and taskbar auto-hide. A copy of the scaffold's
   `Directory.Build.props`, `global.json`, `.editorconfig` or `.github/` must **never** be dropped
   at this repo's root — it would change the SwiftLocate build and publish workflows.

## What was done here

- Cloned the repository read-only into `%TEMP%\traymirror-eval` and inspected the full tree,
  all history, branches and releases.
- Copied only the licence, the design spec and the upstream README into this folder
  (`upstream-README.md`, renamed so nobody mistakes it for a working tool).
- Deliberately **not** copied: `.github/workflows` (would run in this repo), root-level
  `Directory.Build.props` / `global.json` / `.editorconfig` (would alter the SwiftLocate build),
  `CLAUDE.md` (agent instructions from another project).
