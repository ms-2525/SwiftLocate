# Folder Panel (Open/Save windows) — Spec

> Status: ready-for-agent. Captured 2026-09-26 from the owner conversation and the owner-approved HTML
> prototype. This spec is the contract for the new folder panel only; `docs/BRD.md` / `docs/TDD.md` /
> `docs/TEST-PLAN.md` (+ owner deltas) stay authoritative for the existing product.
>
> Build status 2026-09-26: tickets 01–04 implemented with devil's-advocate verdict Clear each (reviews in
> `.scratch/folder-panel/reviews/`). Ticket 05 (live proving on a real Open/Save window) is still open:
> the machine session was locked, so no live dialog could be shown and the feature is NOT finished.
> The panel starts OFF; with it off the app is today's app.
>
> Shipped (panel ON by owner choice, live-proven on real Open/Save windows since — the folder-panel
> always shows History while ON, owner decision 2026-11-14). The `.scratch/folder-panel/` work-order
> paths above are history (folder deleted 2026-11-13).
>
> Audit follow-up 2026-09-27 (offline; ticket 05 still open): OFF is now fully inert — history records
> only while the switch is ON and OFF writes nothing to settings.json; the `PanelShown` log fires on
> the show transition; composition-root wires (toggle, foreground, scale, visit) and the previously
> vacuous disabled-path tests now have automated coverage; ledger/doc hygiene fixed.
>
> Fix 2026-09-27: the show rule now requires the picker's common-item address band through the shared
> `FilePickerEligibility.KindAllows` gate, so an unknown `#32770` box without a band — Excel's
> "Refresh Report" — no longer shows the panel (owner story 2). Live probe tests added:
> `FolderPanelProbeLiveTests`.
>
> Owner override 2026-09-27: the panel footer shows only the count line and the product pill — the
> ↑↓ move / ⏎ jump / Esc back hint keycaps are removed (`PanelFooter_CarriesNoHintKeycaps` pins it).
>
> Caveat closed 2026-09-27: a work area smaller than the panel now reflows the panel's content
> (`PopupPlacement.FitDip`) and the physical rect is pinned while visible (`UI/WindowPlacementPin`,
> shared with the search popup; `IFolderPanelView.ShowAt` carries the picker monitor's DPI scale).
> Render test `ShowAt_ClampedRect_FitsContent_AndHoldsThePinnedPhysicalRect` proves both, and was
> red-checked with the pin disabled.
>
> Fix 2026-10-11 (owner decision): a file window found back at its exact pre-park rect is parked
> beside the panel again by any later look — the ~2 s settle limit is removed (live: the ChatGPT
> picker returned to its opening spot 12 s after the park and sat under the panel). Guards are
> unchanged: the pre-park rect must match in position AND size within 2 px, and a held mouse button
> is never fought — so a user drag always wins.
>
> Work order and devil's-advocate gates: `.scratch/folder-panel/IMPLEMENT-PROMPT.md`.
> Tickets: `.scratch/folder-panel/issues/`. Prototype (agreed look): `.scratch/folder-panel/folder-panel-prototype.html`.

## Problem Statement

Inside a native Open or Save window the app already jumps to the last folder visited in Explorer
("Quick Switch"), but the owner cannot choose among the folders that are open right now, has no way to
keep favourite folders for picker work, and has no recent-folder history. Reaching any other folder
means leaving the dialog and browsing by hand.

## Solution

A folder panel at the bottom-left of Open/Save windows, always visible while the dialog is in front.
When the panel is on, the Open or Save window starts 5 DIP to the right of the panel the first time that window opens, and then stays where you put it until you close it. Another program's file window is placed the first time that window opens. The search
list stays at the bottom-right. Three sections:

1. **Open** — folders open in Explorer right now (yellow folder icon)
2. **Favourites** — user-defined, add / remove / reorder (pink folder icon)
3. **History** — recently visited folders (grey folder icon)

A History folder that no longer exists is not shown at all (owner decision 2026-11-14). A dead
Favourite still shows, flagged `Folder not found`, so it can be managed.

One search bar at the top of the panel filters all three sections. Selecting a row (click or Enter)
makes the Open/Save window jump to that folder using the same steering the app already uses. The
feature is switched on/off from the lens ("search icon") menu, starts **OFF**, and is modular: with
it off, the app is today's app.

## User Stories

1. As a user in a Save As window, I want a folder panel that stays visible while the window is open, so that I can switch folders without leaving the dialog.
2. As a user, I want the panel to appear only for Open/Save windows (never for "Save changes?" confirmation boxes or other dialogs), so that it never surprises me.
3. As a user, I want to turn the panel on and off from the search-icon menu, so that I stay in control of my screen space.
4. As a user, I want the on/off choice to be remembered between restarts, so that I set it once.
5. As a user, I want the feature to start off on a fresh install/upgrade, so that the app I already use behaves exactly as before until I ask for the panel.
6. As a user, I want the app with the panel off to behave exactly like today (Explorer search, subfolders, Quick Switch, picker search), so that nothing I rely on changes.
7. As a user, I want the panel to show three sections in a fixed order — Open, then Favourites, then History — so that the layout is predictable.
8. As a user, I want Open to list the folders that are open in Explorer right now, so that I can jump to any of my working folders.
9. As a user, I want yellow folder icons for Open, pink for Favourites and grey for History, so that I can tell at a glance where a folder comes from. The curated lists keep their defined colour; only whole-disk search rows show the real Windows folder/file icon (owner decision 2026-11-14).
10. As a user, I want every row to show the folder's full path, so that two folders with the same name are never confused.
11. As a user, I want one search bar in the panel that filters all three sections together, so that one query is enough.
12. As a user, I want the panel's search to match anywhere in the full path (case-insensitive), so that typing part of a path finds it.
13. As a user, I want a section with nothing to show (or nothing matching) to disappear, so that the panel stays clean. (Exception: an empty Favourites section keeps its header while the box is unfiltered, so the manage button stays reachable; it hides while filtering.)
14. As a user, I want section headers to show a count, and "N of M" while I am filtering, so that I know how much is hidden.
15. As a user, I want a folder that qualifies for more than one section to appear in each of them, so that the sections stay predictable.
16. As a user, I want to click into the panel's search bar with the mouse and type there, so that normal typing in the dialog keeps doing what it does today.
17. As a user, I want Up/Down to move through the panel's rows and Enter to jump to the highlighted folder, so that I can work without the mouse.
18. As a user, I want Esc to clear my typed text first and then hand the keyboard back to the dialog, so that nothing gets stuck.
19. As a user, I want clicking a row to jump the dialog to that folder, so that the simple path works too.
20. As a user, I want the jump to use the same navigation the app already uses for Quick Switch, so that behaviour and safety are identical.
21. As a user, I want the dialog to actually show the chosen folder after a jump, so that I can see it worked.
22. As a user, I want the panel to stay visible after a jump and the keyboard to return to the dialog, so that I can keep working or search the new folder's files immediately.
23. As a user, I want the app to never press Open or Save and never launch a file from the panel, so that the panel can never submit anything by accident.
24. As a user, I want folders I jump to from the panel to be added to History, so that my recent list reflects what I actually used.
25. As a user, I want History to also record the folders I visit in Explorer, so that it covers my normal browsing.
26. As a user, I want History capped at 20 entries, newest first, and revisiting a folder to move it to the top instead of repeating, so that the list stays short and useful.
27. As a user, I want a star button in the Favourites header that asks me for a path (type or paste), so that adding a favourite is explicit and simple.
28. As a user, I want only existing folders to be accepted as favourites, with a plain message when a path is wrong, so that the list never contains dead entries.
29. As a user, I want duplicates ignored and pasted paths with forward slashes accepted, so that adding is forgiving.
30. As a user, I want Esc to cancel the add-favourite prompt, so that I can back out.
31. As a user, I want each favourite to have Up/Down buttons to reorder it and an × to remove it, so that I can manage the list without a settings file.
32. As a user, I want favourites and history remembered between restarts, so that they are always there.
33. As a user, I want the panel at the bottom-left of the screen, resting on the taskbar, and the Open or Save window 5 DIP to its right the first time that window opens, so that the panel never covers the dialog. If I move that window, it stays there until I close it.
34. As a user, I want the panel to be 448×473 (100%) with a compact 34-pixel search bar, so that it does not eat my screen.
35. As a user, I want the panel to follow the existing size slider (65–100%), so that both lists scale together with one setting.
36. As a user, I want the panel placed correctly on multi-monitor and high-DPI setups, and to shrink on small screens, so that it is always fully visible.
37. As a user, I want typing in the file-name box and address bar to keep working exactly as today, so that the panel never interferes.
38. As a user, I want the right-hand file search list to keep working, including showing together with the panel, so that I lose nothing. The Open or Save window starts 5 DIP to the panel's right the first time it opens, and stays where I put it until I close it.
39. As a user, I want the panel to read the folders Explorer reports honestly (on Windows 11 with tabs, the first tab of each window is what Explorer reliably provides), so that it never guesses wrongly.
40. As a user, I want the panel to fail soft — if anything cannot be read, the row is simply absent and the dialog keeps working, so that the panel can never break the dialog.
41. As a user, I want the panel to appear/hide with the dialog and when I switch it off, so that it never floats over unrelated windows.
42. As a user, I want a short on-panel sentence after a jump/add/remove/reorder, so that I know what happened without a pop-up.
43. As a user with an old settings file, I want everything to keep working and my new choices to save next to the old ones, so that no data or preferences are lost.
44. As a user, I want no folder paths written to the app log, so that my folder names stay private.
45. As a user, I want the panel's controls to have stable names for tests, so that regressions are caught before I see them.

## Implementation Decisions

**New modules (one concept = one owner):**
- **Folder panel controller** — single lifecycle owner for the panel: show/hide with the picker window, data refresh, keyboard ownership, selection, jump execution, transient footer sentence. Tested through this one new seam (fake probe + fake view), same pattern as the existing dialog-follow coordinator.
- **Explorer folder source** — reads the folders open in Explorer right now (Shell enumeration, off the UI thread, fail-soft; only what Explorer reports — the Windows 11 tab limitation is accepted and documented, not worked around here).
- **Favourites store** — ordered list, add/remove/reorder/validation (existing folder required; slash normalisation; duplicates ignored), persisted.
- **Visit history** — cap 20, newest first, dedupe move-to-front; records Explorer visits and panel jumps.
- **Panel filter (pure)** — query → visible sections, counts ("N" / "N of M"), highlight/selection order. Reuses the existing name matcher for contains-matching; no second matching rule.
- **Panel key policy (pure)** — what the panel consumes while it owns the keyboard (chars, Up/Down, Enter, Esc) and what it releases; existing key rules untouched.
- **Panel settings (pure read/merge)** — owns this feature's persisted shape inside the existing settings file, mirroring the existing subfolder-settings pattern (old files load; unknown keys ignored; corrupt values fall back to defaults).
- **Panel window (new WPF surface)** — dark chrome from the existing theme tokens, NOACTIVATE/topmost like the search popup, stable AutomationIds; renders state and dispatches intents only (no rules in the view).

**Additive touch-points in existing files (nothing else changes):**
- Lens menu: one new "Folder panel" row (ON/OFF pill, stays open on click) mirroring the existing "Include subfolders" row; placed after it.
- Chrome interface: one new toggle event + one paint method (enabled state), same shape as the existing subfolder pair.
- Settings: new keys for enabled/favourites/history; writing must not disturb existing keys.
- App controller: composition + toggle handler (same shape as the existing subfolder toggle) + forwards to the panel controller only while the feature is enabled.
- Placement: the panel uses the pure bottom-left method (same DPI/shrink rules, no inset). The first time an Open or Save window is shown with that panel on, the window is moved 5 DIP past the panel (`AlignDialogBesidePanel`). A later show of the same open window leaves it where it is, including after a drag or after switching away and back — except the app jumping it straight back to where it opened, which is parked again by whichever look finds it, however late (owner decision 2026-10-11: no time limit; the ChatGPT picker came back 12 s after the park and the old 2 s bound let it sit under the panel). A different file window is moved on its own first show. The search list keeps the bottom-right corner. Turning the panel off puts each moved window back where it was before that first move.
- Theme tokens: additive folder-colour tokens + panel-geometry tokens. The panel's rows draw a section-coloured folder glyph (`FolderOpenForeground` yellow / `FolderFavouriteForeground` pink / `FolderHistoryForeground` grey) through `UI/FileIconView.CreateGlyphSlot`, the same slot Global Search uses (owner 2026-11-14).
- The existing visit owner gains one additive visit notification so history reuses the single visit rule instead of duplicating it.

**Key decisions:**
- Toggle: from the lens menu, immediate, persisted; **default OFF**. OFF is inert: no window created/shown, no Explorer reading, no timers, no keyboard changes, no history recording, no settings writes.
- Show rule: panel visible while the enabled feature is on and a native Open/Save window is on screen — the file window itself is in front, or Alt+Tab has returned to the program that owns it while that file window is still its enabled popup (the picker's common-item address band is required — an unrecognized dialog without it never counts). Every look uses the window actually in front. A late Alt+Tab notice that names the task switcher does not hide the panel, and does not rebuild it, while that file window is already the one on screen. A file window that appears before its address band exists is looked at again for about a second the same way, so every application's Open and Save is caught once that window is the one on screen. There is no list of programs. A box that never grows the band stays hidden. The app's own file picker (Browse on a Global Search settings or list page) is followed the same way even though it belongs to this process: the panel draws above the Global Search window and the picker above the panel, and the panel hides when that picker closes and Global Search comes back. No other window of this app ever starts or hides a panel. Hides when a different program is in front, when the toggle goes off, on exit. Not for "?" confirmation boxes.
- Geometry: 448×473 at 100%, search bar 34 px; scales with the existing Popup-size setting; bottom-left of the picker's monitor work area, resting on the taskbar, at that monitor's DPI; shrinks when larger than the work area. The top border drags like any window edge (SizeNS cursor, bottom edge fixed) to a custom height 240–800 DIPs; the custom height persists in `settings.json` (`folderPanel.panelHeight`; absent or null both mean 473 — it may be written as null) and survives restarts. The Open or Save window, when this panel is on, starts 5 DIP to the right of that rect the first time that window opens, and then stays where it is put until it closes. The 5 DIP gap follows monitor DPI only, not the size slider.
- Jump: exactly the existing dialog navigation used by Quick Switch (address bar), same guards; never presses Open/Save; never launches anything; after a jump the query clears, the keyboard returns to the dialog and the panel stays.
- Keyboard: only a mouse click into the panel's search bar gives the panel the keyboard; Esc clears text first, then releases; any click outside or foreground change releases; everything else routes exactly as today.
- Search: case-insensitive contains over the full path; empty sections hide; header counts "N" / "N of M".
- History: Explorer visits recorded only while the feature is on (single existing visit rule; OFF records nothing) + panel jumps; cap 20; newest first; revisit moves to top; no clear button in this scope.
- Favourites: the sliders **Manage favourites** button in the header opens the Favourites page (owner change 2026-11-12; replaces the old ★/inline prompt and per-row ▲▼/×). The page adds a path (Enter/Add; existing folder only, trim, "/"→"\", duplicates ignored with a message), Esc clears then goes back, ▲/▼ reorder, × removes, and every entry carries its own **PANEL** and **SEARCH** ON/OFF switches. Immediate fail-soft persistence; normal rows only open the folder. The old section-level `folderPanel.showFavourites` is read once to seed those entry switches, then never written. The panel always shows History while the feature is ON; the old `folderPanel.showHistory` key is ignored and dropped on the next save (owner decision 2026-11-14).
- Feedback: a transient sentence in the panel's own footer (precedent: the existing engine status sentences); no new toast/dialog chrome.
- Privacy/logs: the closed-vocabulary logger gets counts only — never folder paths.
- Prototype: the owner-approved HTML prototype (see Further Notes) defines the look; the real view uses App.xaml tokens, not the prototype's CSS.

## Testing Decisions

- A good test proves **external behaviour** through the module's public surface, not internals: e.g. "with the feature off, the controller never shows/hides anything and existing flows are unchanged" and "a jump calls the one existing navigation entry point with the chosen folder".
- Pure modules get direct unit tests: bottom-left placement (mirror of the existing bottom-right tests), filter/counts, key policy, settings read/merge + backward compatibility, history rules, favourites validation/reorder.
- The controller gets fake-based tests (prior art: the dialog-follow coordinator tests and the app-controller tests) covering show/hide policy, keyboard ownership, jump flow, and the off-mode contract.
- The panel window gets render tests (prior art: the search popup render tests) that pin geometry, token types (a mistyped token is a first-render crash — existing precedent) and that every row draws the section-coloured folder glyph through the shared `FileIconView.CreateGlyphSlot` (owner 2026-11-14).
- Off-mode inertness is tested at the controller boundary and at the composition root (a disabled visit records nothing and persists nothing); the existing suite passes untouched: no panel call or write is possible while disabled.
- Saved-settings and visible-control categories follow the project's test-coverage expectations (corrupt file → defaults, old file → loads, round-trip → stable), including "no existing test deleted, weakened, or skipped".
- End-to-end: a real Open and a real Save window run with a numbered click script for the owner; a live run that could not be performed must be reported as NOT checked.

## Out of Scope

- The panel inside normal Explorer windows (dialogs only — owner choice).
- Directory Opus integration, clipboard-path row, "open current folder in Explorer" row (from the reference tool).
- Fixing the Windows 11 tab enumeration limitation (separate known issue; the panel shows what Explorer reports).
- Any change to the right-side file search, Quick Switch rules, Everything engine, or the popup view-refactor debt.
- Drag-and-drop reordering (buttons chosen), per-row stars, a clear-history button (may come later).
- New localisation work beyond what the existing dialogs already do.

## Further Notes

- Prototype (throwaway, agreed look): `.scratch/folder-panel/folder-panel-prototype.html` — 448×315 panel (prototype size; the shipped panel is 448×473), 34 px search bar, yellow/pink/grey folders, all interactions demonstrated. Keep it as the visual reference; do not ship it.
- The lens row wordings ("Folder panel", "ON"/"OFF · Click to turn it on") follow the existing subfolder-row voice.
- The owner is non-technical (`AGENTS.md`): the implementing agent owns every build/test/diagnose loop and reports in plain language with click steps.
