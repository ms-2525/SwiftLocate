# CURRENT_STATE

**Updated:** 2026-11-13
**Status:** Milestone Audit complete — every module audited, blockers fixed, gate green, BOTH publishes rebuilt and smoke-tested. Nothing outstanding in code.
**Active tasks:** none. Owner click-through below.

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

If anything in that list does not behave as written, the fix is a code change,
not a settings change — say which step and what you saw.
