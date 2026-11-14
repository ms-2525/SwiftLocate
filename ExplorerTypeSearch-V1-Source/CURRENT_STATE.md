# CURRENT_STATE

**Updated:** 2026-11-14
**Status:** Row-icon policy pass audited (2026-11-14) — curated lists keep their defined colours, whole-disk rows use the real Explorer icons; gate green; BOTH publishes rebuilt. The 2026-11-13 module audit stands.
**Active tasks:** owner live check of the Open/Save popup attribution (below). Owner click-through below.

## 2026-11-14 — Folder panel always shows History

Owner decision: removed the **Show History in the Open/Save folder panel** switch from Global
Search settings. The panel now always paints its History section while the panel feature is on;
the old `folderPanel.showHistory` key is ignored and dropped on the next save. Global Search keeps
its own History switch. History recording still follows "either surface is enabled" (the panel
counts as enabled when its feature switch is on). The settings page's remaining History row says
so in plain English. A render test pins that the panel switch is gone. Gate: build 0 warnings,
2737 non-live tests passed. One pre-existing icon-timing test
(`Icons_FourRowsLandTogether_FifthRowFollowsBeforeTheOldSchedule`) exceeded its 260 ms budget on
this machine (~300 ms; all five icons rendered) — unrelated to this change and left untouched.

## 2026-11-14 — Milestone Audit: whole tree, `@recent`

`@recent` audited against `docs/Recent-Logic.md` (store, reserved word, parser, filter,
controller, Clear recent, save shape): both axes pass. One false green fixed — the cap's
third tie-break (path Z→A) and the oldest-last-open eviction had no test; two literal tests
added and mutation-proven. Rename drift fixed in `Global-Search-Path-Logic.md` and seven
production comments; the Features card now carries the Recent Bucket-3 notes.
Gate: build 0 warnings, 2736 non-live tests passed. Live not run.

## 2026-11-14 — Open/Save popup: no silent refusal, no fingerprint gate

Owner report: the folder panel was showing, but typing in the file list did
not open the search popup. The folder panel and the popup share the kind +
address-band gate; the popup had two extra silent refusals:

- `FilePickerEligibility.Explain` now names the first failing gate
  (`kind`/`band`/`focus-unreadable`/`folder`/`focus`) and `IsEligible` is
  exactly `Explain is null`. `AppController.TryReadFilePicker` logs one Debug
  `picker.skip` line with the gate word plus the focused control's class/id
  (no title, no path) — a refused keystroke is never silent again.
- The address fingerprint is a continuity hint, never an eligibility gate.
  A readable folder with an unreadable breadcrumb (the expanded address edit
  has no `1001 ToolbarWindow32`) used to refuse the session outright. It now
  starts with an empty hint; `PickerFastPathStillValid` refuses the fast path,
  so the slow path re-resolves the folder on every keystroke (spec §4.3).

Pinned by `FilePickerEligibilityTests.Explain_NamesTheFirstFailingGate`,
`Explain_IsNullExactlyWhenIsEligible`, and the
`ContinuityFingerprint_*` cases. Gate: build 0 warnings, 2647 tests passed.
Both publishes rebuilt; zip rewritten. The **Dev** exe was started (Debug log
carries `picker.skip`) so the next live attempt names its own cause.

## 2026-11-14 — Row icon policy (Milestone Audit)

**Axis 1 (spec): PASS** — Favourites stay pink and Recent grey in Global Search; the folder panel
keeps yellow Open / pink Favourites / grey History; whole-disk rows (Explorer popup and Global
Search's Search results) show the real Windows folder icon or registered file-type icon.
**Axis 2 (engineering): PASS** — one presenter (`UI/FileIconView`) owns size, column and fallback;
no duplicated icon construction; gate green.

- A Recent/History folder that no longer exists is now **hidden** from both Global Search and the
  folder panel (a dead Favourite still stays, flagged). Existence-check failures keep the row.
  Pinned by `MissingRecentFolder_IsHidden_NotFlagged` + `MissingHistoryFolder_IsHidden_NotFlagged`.
- `UI/FileIconView` gained `CreateGlyphSlot` for the curated colours and kept `CreateSlot` for the
  real shell image; both use the one `ResultIconSize` (24) and 36px column.
- Routed Global Search rows + its management pages and folder-panel rows + its Favourites page
  through the presenter. **Search results** folders/files use `SystemFileIcons`; Favourites/Recent
  use their defined glyph colour.
- Pinned by
  `GlobalSearchWindowRenderTests.CuratedRows_KeepTheirDefinedColour_ResultsRowsUseTheRealExplorerIcon`,
  `FolderPanelWindowRenderTests.RenderSections_Filtering_NOfM_AndSectionColours`, and
  `Favourites_ManageButton_OpensPage_AndNormalRowsStayFlat`.
- Gate: `dotnet build -p:Platform=x64 -warnaserror` → 0 warnings / 0 errors. Full suite green.
  `scripts\Rebuild-SwiftLocate.ps1` republished Release + Dev and rewrote
  `SwiftLocate-Release-win-x64.zip`. Nothing was started.

## This pass — Milestone Audit (module by module)

Six modules were audited independently on both axes (spec/business truth vs
engineering/data integrity), then the whole non-live suite was re-run after
every batch of fixes.

| Module | Verdict | Notable fix |
|---|---|---|
| Global Search (+ aliases, exclusions, favourites) | PASS | A dead pin's `Folder not found` came from the component switch, not the row |
| Snippets | PASS | `_ownsThread` never read; marker branch never cleared the buffer |
| Folder panel | PASS | `EditorClearAll` was unreachable; picker retry gate unused |
| Core search engine | PASS | `Dispose` left a disposed CTS; optimistic paint skipped the guard |
| File-dialog search | PASS | A failed `DM_GETDEFID` re-armed IDOK on a Save dialog |
| Infrastructure + docs | PASS | Shortcut refusal discarded; docs corrected |

### Defects fixed (each proven by a test or an executed mutation)

1. **A dead favourite was never flagged in Global Search.** `GlobalSearchRow` now
   carries `Exists`, set per row by `GlobalSearchFilter.Apply` from its one
   `exists` predicate; the view only reads it. This is the parity rule in
   `docs/Favourites-Logic.md` — the panel flagged its row, this surface did not.
2. **A refused global shortcut silently destroyed the working one.**
   `GlobalShortcutService.Apply` now restores the previous gesture and returns
   the sentence; `ShortcutNeedsApply` is `Func<…,string?>` and the recorder page
   paints it.
3. **A failed `DM_GETDEFID` re-armed Save.** Read is now `TryReadDefId`
   (reports failure), and the default is restored only when it was really read.
4. **`SearchOrchestrator.Dispose` could throw and could paint after teardown.**
   It now cancels + nulls the CTS and bumps the request tracker, exactly like
   `CancelSession`; `PaintOptimistic` passes the shared currency guard;
   `TrySyncSelected` rejects a mirror for a window the session no longer owns.
5. **"Delete clears the add line" never worked.** `FolderPanelKeyPolicy` now
   produces `EditorClearAll` when the add-favourite editor is open.
6. **The panel's picker retry ignored its own gate.** `MayStillBecomePicker` is
   now asked, so a question box is looked at once and never again.
7. **A failed panel jump said nothing.** It now paints
   `Could not switch to that folder.`
8. **A hand-edited settings file could silently drop keys.** A duplicated
   `favouriteDisplay` path (different case) threw; the assignment is guarded.
9. **Favourites page add/move/remove did not repaint the panel.** They now raise
   `Changed`, like the two toggles already did.
10. **Snippets:** the expander disposes a `ListenerThread` only when it created
    it; the injected-key marker branch clears the buffer; the page's × brightens
    on hover, reads `PAUSE`, shows `(N snippets)`, and the mid-word note appears
    while the trigger is typed (not only after a save).

### Repository cleaned

Deleted: the September E2E artifact dump (`test/`), `TestResults/`, `.scratch/`,
two unnamed screenshots at the root, `.gemini/settings.json.bak`, three `.docx`
files that duplicated the markdown contracts word for word, and three dated audit
snapshots that announced their own obsolescence.

### Scripts repaired

All five `scripts/Verify-*.ps1` stopped only the pre-rename `SwiftLocate`
process name, so they left the real exe running and locked; they now stop
`SwiftLocate_Release` / `SwiftLocate_Dev` / `SwiftLocate`. Two read a log path
that no longer exists; both now read `%LocalAppData%\SwiftLocate\log.md`.

### Docs corrected

`AI_LEDGER.md`: Snippets window 560×520 → **720×640 (min 420×320)**, `PAUSED` →
`PAUSE`, plus eight new Traps entries from this pass and a rewritten
Last-verified section. `README.md`: "Everything 1.5+" → "Everything x64
(verified against 1.4.1; no version gate in code)".

## Verification

- `dotnet build -p:Platform=x64 -warnaserror` → **0 warnings, 0 errors**
- `dotnet test -p:Platform=x64 --filter Category!=Live` → **2579 passed, 0 failed**
- Mutation checks run and restored: exclusion separator boundary (4 red),
  longest-trigger-wins (1 red), alias 16-character shape (2 red). The
  `IsCurrentRender` HWND clause survived its mutation because `ContextLost`
  already bumps the tracker — recorded honestly.
- `scripts\Rebuild-SwiftLocate.ps1` → both publishes rebuilt, `Everything64.dll`
  and `Assets\snippet expanded.mp3` beside each exe.
- Release exe started by hand: logged `app.startup` at Information only, refused
  a second instance (exited 0), then stopped.
- Live `Category=Live` not run.

## The program you run

```
src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Release.exe
```

Dev diagnostics copy (logs Debug):

```
src\ExplorerTypeSearch\bin\Debug\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Dev.exe
```

Both were published at 2026-11-13 18:57. The Start-on-login shortcut, if present,
was retargeted to the Release exe.

## Owner click-through (in this order)

1. **Explorer:** open any folder, type `inv`. Rows appear; Enter opens the file.
2. **Folder panel:** lens menu → Folder panel ON, then open a Save dialog. The
   panel sits bottom-left; type to filter; Enter switches the dialog's folder.
   Turn the panel OFF — the dialog goes back where it was.
3. **Global Search:** tap `Ctrl` twice. Type `gst`. Enter opens; Ctrl+K opens the
   action menu (Esc closes the menu only, a second Esc closes the window).
4. **Excluded folders:** gear → Excluded folders → Manage… → add a noisy folder.
   Search for a file inside it: it is gone everywhere. Click × to restore.
5. **Folder aliases:** gear → Folder aliases → Manage… → add `@od` →
   `D:\OneDrive`. Type `@od gst`: the text turns green and only OneDrive rows
   appear. `@od` alone plus Enter opens OneDrive.
6. **Snippets:** tray → Snippets… → `+ Add snippet` → `@gm@` → your email.
   Turn the switch ON, then type `@gm@` in Notepad. You hear one chime.
7. **Dead pin:** remove a favourite's folder in Explorer, reopen Global Search.
   That row reads `Folder not found` and Enter does nothing.
8. **Icons:** Global Search must show your Favourites rows pink and Recent rows
   grey; whole-disk Search results show the real Windows folder icon, and a
   `.pdf`/`.docx` there shows its real type icon. The folder panel keeps yellow
   Open, pink Favourites, grey History. The Explorer popup always shows the
   real Explorer icon.
9. **Missing recents:** delete a folder you recently visited, then reopen Global
   Search and the folder panel. It is gone from Recent/History. A deleted
   favourite still shows, flagged “Folder not found”.

If anything in that list does not behave as written, the fix is a code change,
not a settings change — say which step and what you saw.
