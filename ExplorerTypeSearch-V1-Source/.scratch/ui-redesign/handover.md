# UI redesign — hand-over (complete)

**Date:** 2026-11-18
**Status:** all ten tickets built; Release + Dev published; **waiting for the owner's screen check.**
**Undo point:** `27a5c14` (the whole pre-redesign tree, plan and tickets included). Reverting ticket 02 onward keeps the design system from `6a1cf90`.
**Plan:** `docs/UI-Redesign-Plan.md` · **Contract:** `docs/DESIGN-SYSTEM.md` · **Tickets:** `.scratch/ui-redesign/issues/`

## Commits

| Commit | Ticket | What |
|---|---|---|
| `6a1cf90` | 01 | Design values moved to `UI/Design/{Tokens,Base,Controls,Surfaces}.xaml`; `App.xaml` is a merge list; generated token contract + `DesignSystemDocTests`; `UiDesignConventionTests` |
| `f6d4195` | 02 | Inter bundled (OFL); flat graphite; 4/6/9/12 radii; six badge pairs; upright paths; query 19px |
| `91b0ee7` | 03+04 | `Motion`, `PanelDepth`, `RowChrome`, `SkeletonRow` + tests; five button variants, tooltip, key chip, empty state, focus ring; fixed a real `TestApplication` startup race |
| `72254c6` | 05 | Popup: shared motion, real-shaped skeleton, 2px bar, depth |
| `da1108c` | 06/07/08 | Global Search, folder panel, Snippets, Features on the shared system |
| `d760d86` | 09 | 135 literals swept; guard widened to all `UI/**` with an empty allow-list |
| ticket 10 commit | 10 | `DESIGN-SYSTEM.md` §3–§6, `CURRENT_STATE.md`, `USER_GUIDE.md`, tickets, publish |

## Final proof

- Build `dotnet build -p:Platform=x64 -warnaserror` → 0 warnings, 0 errors.
- `dotnet test -p:Platform=x64 --filter "Category!=Live"` → **3129 passed, 0 failed, twice in a row**.
- Font: the owner kept the app's previous monospaced face (JetBrains Mono, app-wide); Inter was removed.
- Corners: a header band flush to the panel top now rounds its top corners (`PanelTopCornerRadius`), fixing Global Search and Snippets looking square at the top and rounded at the bottom.
- Shortcut strip: Global Search now uses the popup's vector caps (shared `ChevronUp/DownGeometry`, `KeyCapLabelStyle`, `HintLabelStyle` and `UI/KeyCapLabel.cs`), replacing the 9px text glyphs the owner marked on 18/11.
- Settings: Excluded folders / Folder aliases / My lists section titles carry their live counts; the tiles no longer repeat the section names.
- Guard scans all of `UI/**`; any hex, numeric radius/size, `FromMilliseconds(<n>)` or `DropShadowEffect` outside its owner fails. Allow-list empty.
- `scripts\Rebuild-SwiftLocate.ps1`: gate green, Release + Dev published, Start-on-login retargeted, 15 stale build files removed, both v13.0.0 zips written, **nothing started**.

## Owner click-through

Release: `src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Release.exe`
Dev: `src\ExplorerTypeSearch\bin\Debug\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Dev.exe`

1. Open a folder in Explorer and type `vsr`: panel fades in, upright names/paths, chosen row = soft wash + 2px left bar, 19px query.
2. Type `pdf` (red badge) then a long-tail kind such as `.log` (neutral grey badge).
3. `Ctrl` twice, type `vsr papa office`: window fades/rises, first rows settle in order, right-click pops the menu, still 1352×858 in the same place.
4. Open/Save dialog → folder panel: same look; selected row tinted **only** while the panel holds the keyboard.
5. Snippets and the Features card: same edge/shadow; empty lists are one muted line with no card.
6. Optional: Windows animation effects off → no fade/rise, everything already in place.

## Known limits (also in `CURRENT_STATE.md`)

- Settings/management actions in Global Search and the Snippets/Features buttons are still hand-built `Border`s; the five variants exist and are tested but are not adopted there yet.
- `TypeBadge.cs` deliberately not created (tokens + popup triggers own the mapping).
- No screenshot diff for tickets 01/09; structural proof + guard + render suites instead. The sweep intentionally moves near-miss values onto the scale.
- Release stays **13.0.0** unless the owner asks for 14.0.0.
- Nothing is pushed.
