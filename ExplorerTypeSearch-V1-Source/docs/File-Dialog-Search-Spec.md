# File Dialog Search (Open / Save As) — End-to-End Spec (for AI agents)

> **Status:** Implemented in this tree. `ExplorerContextClassifier` still
> returns `ExplorerContextKind.Dialog` for `#32770` so the Explorer path
> stays fail-closed. Dialog search is a separate Win32 path. Owner placement
> override 2026-09-23: the Open/Save list does not fit inside the picker.
>
> **Authority:** additive to `docs/BRD.md` / `docs/TDD.md` / `docs/TEST-PLAN.md`,
> subordinate to `AI_LEDGER.md` (architecture source of truth) and `AGENTS.md`
> (ONE EXE RULE, x64 build gates, no new UI-automation framework). Where this
> doc and shipped code disagree, shipped code wins until this feature ships;
> then BRD/TDD/Features/ledger must be updated in the same change (the audit
> F-001/F-008 "docs lie" class of problems must not recur).
>
> **Existing dialog support this builds on (do not break):** SwiftLocate already
> steers native Open/Save dialogs to the last Explorer folder (Listary-style
> Quick Switch) via `DialogFolderSyncService` + `DialogFollowCoordinator` +
> `FileDialogNavigator`. This spec adds *type-to-search inside the dialog*; it
> does not replace, alter, or compete with Quick Switch.

---

## 1. Problem Statement

From the user's perspective: I am in an Open or Save As dialog, looking at one
folder. To find the file I want, I must visually scan the list, or leave the
dialog, hunt in File Explorer, and come back (Quick Switch helps only with the
folder, not with finding a file). The type-to-search popup that works in
Explorer does nothing while a file dialog is focused — dialogs are ineligible
by design. So the exact moment I most need to find a file by name is the exact
moment the product stops helping.

Secondary problem: in a Save As dialog I know the file I want to overwrite
exists in the shown folder, but I must type its name manually (or scroll) even
though the search engine already knows it.

## 2. Solution

While the keyboard focus is in the **file list area of a native Open or Save
As dialog**, typing a printable character shows the existing search popup,
anchored to the dialog, searching the **dialog's currently shown folder —
direct children only**, read from that folder the same way as Explorer (Everything is not asked unless the name contains `*` or `?`). Include subfolders does not add deeper rows.
The user refines the query, navigates results, and presses Enter; Enter
**places the choice and, for a file, presses the dialog's button**:

- **Open, file** → the exact file name is written into the file-name box, then
  Open is pressed once.
- **Open, folder** → the dialog navigates into that folder. Open is not pressed.
- **Save As, file** → the exact file name is written into the file-name box,
  then Save is pressed once.
- **Save As, folder** → the dialog navigates into that folder; the filename
  box is not touched. Save is not pressed.

**Enter never launches the file's own application** (no `ShellExecute`).
Folder steering and the address-bar Enter still never send IDOK. Esc,
foreground loss, click-away, and focus leaving the list end the session
exactly as they do in Explorer. Typing in the filename box, the address bar,
the file-type box, or any other dialog control passes through completely
untouched.

In one line: *search the dialog's shown folder with the existing popup; Enter
on a file writes that name and presses Open or Save.*

## 3. User Stories

1. As a user in an Open dialog, I want to type a file name and see matching
   files from the folder the dialog is showing, so that I can pick a file
   without scanning the list.
2. As a user in a Save As dialog, I want to type a file name and see existing
   files that match, so that I can overwrite the right one deliberately.
3. As a user, I want the popup to appear attached to the dialog, so that it
   reads as part of the window I am working in.
4. As a user, I want results to update on every keystroke, so that I can
   narrow the set incrementally.
5. As a user, I want Backspace to edit my query (and never close the popup),
   so that typing mistakes are cheap.
6. As a user, I want Up/Down to move within the result list, and
   Left/Right/Home/End to move the caret in my search text, without the
   dialog's own list fighting my selection, so that navigation is
   predictable.
7. As a user, I want Esc to close the search and leave the dialog exactly as
   it was, so that cancelling search is never destructive.
8. As a user in an Open dialog, I want Enter on a file result to open that
   file, so that I do not have to press Open myself.
9. As a user in an Open dialog, I want Enter on a folder result to make the
   dialog navigate into that folder, so that folder choice is one keystroke.
10. As a user in a Save As dialog, I want Enter on an existing file to press
    Save for that file.
11. As a user in a Save As dialog, I want Enter on a folder result to navigate
    the dialog into that folder without changing my typed file name, so that
    choosing a location never changes what I am saving.
12. As a user, I want Enter on a folder to step into that folder without
    pressing Open or Save, so that choosing a folder does not commit a file.
13. As a user, I want typing while the filename box has focus to stay in the
    filename box, so that naming a file is never hijacked by search.
14. As a user, I want typing in the address bar, file-type box, or on buttons
    to pass through untouched, so that normal dialog interaction is safe.
15. As a user, I want confirmation boxes ("Save changes?", "Replace?") to
    never show the search popup, so that answer boxes stay answer boxes.
16. As a user, I want non-file dialogs (Properties, Print, custom pickers) to
    never show the search popup, so that fail-closed safety is preserved.
17. As a user, I want the search to be limited to the dialog's current folder
    and its direct children, so that scope matches what the dialog is showing
    and matches Explorer behaviour.
18. As a user, I want to navigate inside the dialog (double-click a folder,
    breadcrumb, address bar) while search is closed, and have the next search
    use the new folder, so that folder changes are never searched stale.
19. As a user, I want Alt+Tab away from the dialog to end the search, so that
    attention loss behaves the same as in Explorer.
20. As a user, I want clicking into the filename box while the popup is open
    to dismiss the popup and type normally, so that the two editing surfaces
    never conflict.
21. As a user, I want a dialog that opens with focus already in the filename
    box to behave normally (no popup), so that the common Save As flow is
    never disturbed.
22. As a user with two dialogs open (or a dialog plus Explorer), I want each
    search to belong to the window I typed in, so that results never come from
    the wrong folder.
23. As a user, I want the first keystroke in the dialog's list to pass through
    to the dialog exactly once (same accepted behaviour as Explorer), so that
    native type-ahead is only suppressed once search is clearly active.
24. As a user, I want Delete/Shift+Delete in a dialog session to NOT delete
    files, so that picking a file cannot destroy data.
25. As a user with Everything not running, I want the popup to show the same
    honest engine status it shows in Explorer, so that failure modes are
    identical and diagnosable.
26. As a user, I want all existing Quick Switch behaviour (dialog follows the
    last Explorer folder on return) to keep working unchanged whenever no
    search popup is open, so that neither feature regresses.
27. As a user, I want match mode (AND/OR), max results, and the configured
    popup size to apply in dialogs exactly as configured. The top border
    also drags to a custom height (shared with Explorer search, remembered
    across restarts). The Include-subfolders
    switch does not apply inside a dialog.
28. As a user, I want the search list in an Open or Save window to stay in
    one place: the right of the screen, resting on the top of the taskbar,
    at that screen's DPI. Moving or resizing the file window does not move
    or shrink the list. It shrinks only when it is larger than the screen's
    work area, so it stays on screen. File Explorer search is unchanged and
    still sits inside the Explorer window. The picker's own size is never
    changed. While the folder panel is on, the Open or Save window starts
    5 DIP to the right of that panel the first time that window opens, and
    then stays where you put it until you close it. Another program's file
    window is placed on its own first open. Turning the panel off puts each
    moved window back where it opened.
29. As a user, I want an elevated dialog (running as administrator) to fail
    safely — no popup writes, no half-actions — if Windows blocks messaging,
    so that security boundaries are respected.
30. As an agent/maintainer, I want every dialog interaction to fail closed on
    any doubt (unknown picker, unreadable folder, focus ambiguity), so that
    false interception can never regress typing safety.

## 4. Implementation Decisions

### 4.1 Context eligibility (read side)

Dialog sessions are a **new eligible context**, not an extension of
`FileList`. Add a distinct kind (recommended name `ExplorerContextKind.
FilePicker`; do not overload `Dialog`). The Explorer `FileList` path must stay
byte-identical in behaviour and tests.

Eligibility of the file window requires **all** of the gates below. That window is the foreground root when the root is the dialog. When Alt+Tab has put the owning program in front and the Open or Save window is still its enabled popup, the window is that popup — the same check the folder panel uses (`FileWindowTarget` + `FolderPanelForeground`). A letter in the file-name box still does not start search.

1. **Picker gate** — reuse `FileDialogPickerKind.Classify(title, IDOK caption)`.
   `NotPicker` (including any title containing `?`) is never eligible. Open,
   Save, and Folder pick (IDOK `Select Folder`) are pickers. `Unknown` may be
   eligible only with the same address-band presence gate the navigator
   already uses (`1001 ToolbarWindow32` or a `41477` Edit child); this is the
   same gate that rejects a console window pumping `WM_NULL` and a
   "Save changes?" box.
2. **Focus gate (Win32 only)** — read the dialog thread's focus via
   `GetGUIThreadInfo` and identify the control with `GetDlgCtrlID` + class.
   Eligible only when focus is inside the dialog's shell **items view**
   (`DirectUIHWND`/`SysListView32` under the dialog's shell view host). Never
   eligible: filename edit (`1148`, or `1001` Edit on modern Save dialogs),
   file-type combo, address band (`41477`), any Button, any ToolbarWindow32.
   **Do not use UIA for this decision** — UIA is documented blind to the
   dialog's bottom pane (see `docs/Win11-Explorer-Tabs-Known-Issue.md` §5).
   Any unreadable focus reads as not eligible.
3. **Folder gate** — a real folder resolves (see 4.2) and `Directory.Exists`
   passes after normalization.

This decision must be a **pure policy over already-gathered facts** (kind,
focus class/id, folder presence) so it is unit-testable without a live
dialog, mirroring how `ExplorerContextClassifier` is a pure function over
`ExplorerFocusSnapshot`. The OS reads live in a thin probe/service. Fail
closed on every unknown.

### 4.2 Reading the dialog's current folder

Primary candidate (must be proven by the Phase 0 spike): obtain the dialog's
shell browser from its shell-view child via `WM_GETISHELLBROWSER`, then walk
`IShellBrowser::QueryActiveShellView` → `IShellView` → `IFolderView::GetFolder
(IPersistFolder2)` → `GetCurFolder` PIDL → `SHGetPathFromIDListW`. This is the
same vtable chain `ShellWindowLocator.TryFolderFromActiveView` already
implements for Explorer; extract/reuse that interop rather than writing a
second copy.

Fallback: the dialog's address band breadcrumb text (the `1001`
`ToolbarWindow32` that `FileDialogNavigator.ReadAddressFingerprint` already
reads). Display text may be localized/breadcrumb segments; use only when it
resolves to an existing path. The address edit (`41477`) is only a fallback
when that breadcrumb names no folder. After a search steps into a folder,
that edit can still show the old path once the user goes up; the breadcrumb
is the folder on screen and wins. Shell and that address result still have
to agree, or the read is empty.

Until a route is proven live, dialogs stay fail-closed. The resolved folder
must be normalized exactly like Explorer folders (full path, trailing slash
rules) and existence-gated.

### 4.3 Session model

`SearchOrchestrator` gains a **session kind** (`Explorer` | `FilePicker`),
captured at session start from the classified context. Everything else is
reused unchanged: query authority, request tracker, per-request CTS, both
stale guards, optimistic paint, ranking, settings reads. The show call is
`ShowForFilePicker`, not Explorer `ShowFor`.

- A dialog session binds one dialog HWND + one folder snapshot, exactly like
  an Explorer session.
- The popup uses that HWND only to choose the monitor (work area and DPI).
  `PopupPlacement.ComputeTaskbarCorner` places the bottom-right on that
  work area's bottom-right. The file window's rectangle is not read.
  Moving or resizing the picker does not move the list. There is no 1px
  inset. Shrink only when the scaled list is larger than the work area.
  While the folder panel is on, `DialogBesidePanel` moves an Open or
  Save window so its visible left edge is 5 DIP past the panel
  (`PopupPlacement.AlignDialogBesidePanel`) the first time that window
  is shown. A later show of the same open window, including after a drag
  or after switching away and back, leaves it where it is — the only
  exception is the app jumping it straight back to where it opened, which
  is parked again by whichever later look finds it, with no time limit
  (owner decision 11/10/2026). A different
  file window is moved on its own first show. A window that does not fit
  beside the panel is shrunk to the work area. Turning the panel off puts
  each moved window back where it was before that first move (its original
  size too).
- Explorer `Compute` / `ComputePhysical` / `PositionNearExplorer` stay the
  File Explorer fit. Do not send a picker session through that fit, and do
  not change those Explorer results to make a dialog pass.
- A broken monitor read stays fail-closed the way Explorer placement
  already does. The picker's own size is never changed.
- **Folder identity in the fast path:** dialog titles do not change on folder
  navigation, so the Explorer continuity triple (HWND + title + focus class)
  is insufficient. For dialog sessions, the continuity check must include the
  folder identity — recommended: compare the address fingerprint
  (`IFileDialogNavigator.ReadAddressFingerprint`) per keystroke or on a short
  TTL; acceptable phase-1 alternative: re-resolve the folder on every
  keystroke's slow path. **The fingerprint is never an eligibility gate:** an
  address band that cannot be fingerprinted (the expanded `41477` edit, or an
  unreadable breadcrumb) still starts the session, and the empty hint makes
  the fast path fall through to the slow path, which re-resolves the folder
  (owner report 2026-11-14: the folder panel showed while typing in the file
  list did nothing). A mismatch ends the session (rebind on the next
  printable); never keep searching the old folder silently.
- Session kind must be readable from the hook thread (volatile, like
  `IsSessionActive`) only if 4.6's Delete decision requires it.

### 4.4 Activation (Enter / double-click)

Dialog sessions must **never** call `ExplorerSelectionService.OpenPath` /
`ShellExecute` (that launches the file's app and bypasses the dialog).
A file Enter writes the exact name, then posts one click on IDOK. A folder
Enter still never presses IDOK.

- Extend the pure `ActivationPolicy` to take the session kind and return a new
  action (`PlaceInDialog`). Pure, unit-tested, no OS.
- Execution: extend `IFileDialogNavigator` with placement operations. The
  navigator already owns every dialog write and its safety gates (picker
  re-check, dialog alive, foreground check, per-HWND in-flight lock, IDOK /
  filename denylist, default-button parking). A second owner for the same
  Win32 surface is prohibited; grow this one, or extract one shared dialog
  interop owner if the file becomes unwieldy.
- Behaviour by kind (owner override: a file Enter presses the button):
  - **Open or Save + file:** write the exact file name into the file-name box
    (`1148` Edit or combo, or the Save `1001` Edit). Read it back. Only then
    post one `BM_CLICK` on IDOK. The name is text, not keystrokes, so a
    character that needs Shift is not lost. End the session.
  - **Open or Save + folder:** navigate via the address-bar steer (default
    button parked on Cancel for that Enter). Never press Open or Save.
  - **Folder pick + folder:** same address-bar steer; never presses the
    button. The step lands on the folder that was chosen.
  - **Folder pick + file:** refuses. That window has no file-name box, so a
    file choice cannot be committed; `DialogPlacePolicy` never returns
    `CommitFile` for a folder pick. The search does not offer files in that
    window anyway (see §4.6).
- Every write repeats the gates at the last instant; any doubt fails closed
  and ends the session without writing. Session always ends on activation.
- **Option B (fallback):** if the owner rejects the Save filename write, Save
  activation degrades to select-in-list only. Document the UX reduction.
- Localized hosts and non-standard pickers never reach this path (picker gate).

### 4.5 Write safety gates (hard, ordered)

1. Dialog HWND still alive; picker kind re-classified at the last instant.
2. Dialog is still the session's window and still foreground (or the write is
   abandoned — Quick Switch learned this: a blind Enter lands in the wrong
   place).
3. One in-flight write per HWND (the existing static in-flight lock pattern).
4. IDOK is posted once, only after a file name was written and read back as
   that same name. Folder steering and the address-bar Enter never send it.
   During those Enters the default button stays parked on Cancel.
5. The filename box is written only for a file Enter, after gates 1–3, and
   never by folder steering.
6. Any failure logs once, fails closed, and ends the session; no retries.

### 4.6 Keyboard behaviour

- Reuse `KeyOwnershipPolicy` / `KeyDispatchPolicy` unchanged in phase 1:
  typing, Backspace, Enter, arrows, Home/End keep their current semantics in
  dialog sessions.
- **Delete / Shift+Delete edit the search text (owner decision 2026-09-28).**
  The user is choosing a file, not managing files; a destructive action inside
  a picker is unacceptable risk. With a query shown, Delete removes the
  character after the caret (or the selection) like a text box; it never
  deletes a file. The hook still swallows Delete while the dialog's items view
  has focus (kind-aware, like it reads `IsSessionActive`), so the dialog's own
  list can never delete the file; focus in the file-name box still passes
  Delete through natively. Ctrl+Delete remains a native no-op. Explorer
  parity (file delete) stays deferred to a §6 decision.
- First keystroke in the dialog list still passes through once (same accepted
  native-jump price as Explorer; the popup's selection stays authoritative).
- Keys typed while the filename box has focus pass through untouched — this is
  the primary typing-safety contract and it outranks feature convenience.
- While the search is open, the highlighted row is selected in the dialog's
  file list (the same idea as Explorer's selection mirror). Shell.Windows
  does not contain the dialog, so `FileDialogNavigator` selects that name.
  A row the list has not built yet is realized, then scrolled into view
  once after that row becomes selectable. The list is not paged.
  A tile list that draws the files but does not name the rows is given
  that file's name directly. `DialogRowSelectPlan` is the realize decision.
  One paint runs at a time. When a newer, DIFFERENT choice waits in the
  shared queue, the running paint abandons its remaining work at once
  (`selection.painted … miss=superseded`) instead of finishing its
  confirm/fallback budget, so the newest row is painted one merge window
  later instead of queueing seconds behind an obsolete miss. A re-request
  for the same row is not supersession — identical work is never restarted.
- Esc closes only the search. It is swallowed (`FilePickerKeyGate`) because
  the dialog would otherwise treat Esc as Cancel and close. The keyboard
  returns to the file list, on the file that list was already showing.
- After Enter steps into a folder, the keyboard returns to that folder's
  file list so the next letter can start a search again. The file-name box
  still does not start a search.
- The file-type box filters the list, on Open and on Save. A caption such as
  "PDF files (*.pdf)" or "Excel workbook (*.xlsx)" lists only those files. A
  `*.` token may carry `*`/`?` wildcards (Excel's "All Excel Files" begins
  `*.xl*`); the token is matched as a glob against the file's extension and
  kept in the Everything group. A caption with no pattern, a bare `*`/`*.*`,
  or a token that is not a `*.` pattern lists every file (fail safe — never
  hide a file the dialog would accept). Folders stay in the list so a folder
  can still be opened. Open reads combo 1136. A current Windows Save dialog
  does not use that id; the type box is the combo whose caption contains the
  pattern. The file-name box is not that combo. The same set is part of the
  Everything query (`DialogFileTypeFilter`) as `<ext:…|folder:>` and applied
  again to the rows; the installed Everything 1.4 does not apply `ext:`
  wildcards (a 1.5 feature), so the client-side row filter and the disk
  listing are the authority for a wildcard token. Changing the box while the
  search is open does not close the search; the current query runs again for
  the new type. Explorer search ignores the box.
- A folder-pick window lists folders only. Its IDOK caption is "Select Folder"
  (comdlg32 resource 439, overlayed with the English fallback like the
  Open/Save button tokens), so `FileDialogPickerKind` classifies it as
  `FolderPicker` and `DialogFileType.ReadFilter` answers
  `DialogFileTypeFilter.FoldersOnly`: the Everything query carries the
  `folder:` macro and the rows are filtered again, so a file can never be
  offered in a window that cannot accept one. A typed `file:` word lists
  nothing there (the same "impossible ask" rule as both kind words together).
  The picker stays eligible everywhere an Open/Save picker is (§4.1).
- The full path of the folder being searched is shown in italics above the
  search box, and wraps onto the next line when it does not fit. It changes
  when the next search is for a different folder. Explorer search does not
  show it.

### 4.7 Dismissal, rebind, lifecycle

- Foreground leaves the dialog → existing `ForegroundLost` ends the session.
- Focus moves within the dialog to a non-eligible control (filename box,
  address bar, buttons) → the next keystroke's slow path classifies
  not-eligible → `ContextLost`; the key passes through untouched. Session-owned
  keys must never starve the newly focused control (see F-006 below).
- Dialog closes → window check fails; in-flight results are discarded by the
  existing render guards.
- Folder navigated inside the dialog while a session is active → fingerprint
  mismatch → end + rebind (4.3).
- **FULL-CLAIMS audit F-006 (session×dialog key swallow) — CLOSED
  2026-09-13, before this feature starts:** the hook now swallows a
  session-owned key only while the session window is still the foreground
  root (`SessionDismissalPolicy.IsForegroundOnSession`, fail-open, wired in
  `AppController.ShouldSwallowOnHookThread`), so a window switch passes the
  key through immediately instead of racing the queued dismissal. Pinned by
  pure truth-table tests + a controller wiring test (§7 item 7); the live
  hands-on check stays in the E2E matrix.
- **Quick Switch interaction:** while a dialog session is active on HWND X,
  `DialogFollowCoordinator` must not steer X (one-line guard in the
  coordinator). Foreground loss already ends the session before any on-return
  steer can run, so this is defense-in-depth; Quick Switch behaviour with no
  active session must remain byte-identical.

### 4.8 Latency / priming

- Phase 1 may take the slow verified path (classification + folder resolve on
  the first keystroke). This is acceptable only while the measured
  keystroke→paint stays inside the repo's existing performance rule; measure
  before/after, like every perf-sensitive feature.
- Phase 3 (optional): prime picker dialogs at idle from the foreground watcher
  (kind + folder), mirroring `PrimeFromForeground` / `TryGetPrimedFileList`
  with the same fresh triples-read verification. Never resolve COM folders on
  the hook thread (existing rule).

### 4.9 Diagnostics / logging

- New closed-vocabulary `AppLogger` events for: dialog search session start
  (kind, HWND, folder id hash), session refused (reason), activation
  (action, outcome). Existing `dialog.commit` / `dialog.steer` /
  `dialog.verify` remain the Quick Switch vocabulary — do not reuse the names
  for search.
- Never log file names, query text, or paths — hashes/counts/enums only
  (existing privacy rule). No per-keystroke logging.

### 4.10 Elevation, localization, non-common dialogs

- **Elevated dialogs:** if UIPI blocks our messages (unelevated SwiftLocate,
  elevated dialog), writes fail; fail closed, log once, do not retry. Never
  request elevation.
- **Localization:** control IDs are language-neutral; reuse
  `FileDialogPickerKind.SystemTokens` overlays; never match on localized
  focus names.
- **Custom pickers:** bespoke `#32770` dialogs stay `Unknown`/`NotPicker` and
  ineligible. No heuristics to "make them work".

### 4.11 Settings and docs SSOT

- No new persisted settings for this feature. Match mode, max results, and
  popup scale apply unchanged. A size change keeps the Open/Save list on
  the work-area corner (D8). The Include-subfolders switch is
  ignored for dialog sessions: dialog search is direct children only.
- When shipped: update `docs/BRD.md` (the "Quick-save/open" out-of-scope item
  and FR-002 "Explorer-only activation"), `docs/TDD.md` (context kinds,
  session kind, activation), `FeaturesWindow` copy (truthfully — audit C-053
  pattern), and `AI_LEDGER.md` §4/§5. Do not ship with docs that disagree.

## 5. Hard Safety Invariants (do not violate)

1. Press Open / Save / IDOK only as the one posted click after a file Enter
   has written that exact name. Never on a folder, and never from the address bar.
2. Never `ShellExecute` / `OpenPath` a result from a dialog session.
3. Never program the filename box except that file Enter, gated by 4.5.
4. Never start a dialog session when focus is not in the dialog's items view.
5. Never use UIA for dialog bottom-pane focus decisions.
6. Never let a stale folder drive a dialog search (fingerprint or re-resolve).
7. Never write to a dialog that is not the current foreground session window.
8. Never block the hook thread or the WPF UI thread (bounded waits run on the
   pool; COM/STA on the dispatcher, as existing).
9. Never weaken or delete an existing test to make this feature pass.
10. Any doubt → fail closed, end the session, pass the key through.

## 6. Decision Register (owner sign-off required before coding)

| # | Decision | Recommended | Alternative |
|---|---|---|---|
| D1 | Save As + file result on Enter | Write the name into the filename box (gate 4.5) | Select only (Option B, weaker) |
| D2 | Open + file result on Enter | Select in the dialog list, end session, user presses Open | Do nothing / close session only |
| D3 | Delete / Shift+Delete in dialog sessions | Edit the search text; never delete files from a picker (owner decision 2026-09-28) | Explorer parity (file delete) |
| D4 | Folder result action | Navigate the dialog into the folder, end session | Select the folder (Open then descends) |
| D5 | Eligible focus | Items view only (filename box always passes through) | Anywhere in dialog (rejected: breaks filename typing) |
| D6 | Scope | Direct children of the dialog's shown folder only | Recursive (out of scope; see `docs/Subfolder-Search-Spec.md`) |
| D7 | Dismissal on leaving the list vs staying | End session (existing attention-loss rule) | Keep session while dialog foreground, re-eligibility on return to list |
| D8 | Popup vs the file picker window | Owner override 2026-09-23. `PopupPlacement.ComputeTaskbarCorner` places the Open/Save list at the bottom-right of the monitor work area that contains the picker (right edge, resting on a bottom taskbar), in physical pixels at that monitor's DPI. The picker rectangle is not an input. Shrink only when the list is larger than the work area. Explorer search still uses `Compute` / `PositionNearExplorer`. The first time an Open or Save window is shown with the folder panel on, that window is moved 5 DIP past the panel (`AlignDialogBesidePanel`). It then stays where it is until it closes. Another file window is moved on its own first show. Turning the panel off puts each moved window back. | Fitting or shrinking the list to the file window |

Per `docs/Listary-Behaviour-Matrix.md` rules: do not claim Listary parity for
any of these without live observation; owner decisions in this table outrank
parity claims.

## 7. Testing Decisions

**What a good test is here:** external behaviour through existing seams. Pure
policy gets exhaustive unit tests with no OS; Win32/COM behaviour is proven by
live guarded tests (existing `FileDialogNavigatorTests` are the prior art);
cross-feature interactions are proven at the controller/orchestrator seam with
fakes (existing `AppControllerTests`, `DialogFollowCoordinatorTests`,
`StaleOrderingTests` are the prior art). Nothing tests private methods.

Planned coverage:

1. **Pure policy (new):** dialog context eligibility over
   (kind × focus class/id × folder presence) — every fail-closed combination,
   filename/address/button focus, `?` confirmation, `NotPicker`, `Unknown`
   with/without address band.
2. **Pure `ActivationPolicy` (extended):** session kind × isFolder × existence
   → action matrix; Prove `PlaceInDialog` is returned only for dialog sessions
   and that Explorer decisions are unchanged.
3. **Orchestrator (existing seams):** dialog session start/rebind; folder
   fingerprint mismatch ends the session; stale results still discard; parked
   empty query unchanged.
4. **Controller (fakes):** typing in an eligible dialog starts a dialog-kind
   session; typing in the filename box does not; Quick Switch coordinator is
   skipped while a session is active (defense gate); Delete routing per D3.
5. **Activation wiring (recording fakes):** Enter on a dialog session calls
   only the dialog placement seam — assert `OpenPath`/`ISelectionSync` are
   never called; assert IDOK is never sent (fake-level).
6. **Navigator (live, guarded):** folder read route resolves the dialog's
   shown folder; selection placement; Save filename write (never IDOK); fail
   closed without picker kind/address band; elevated/unresponsive dialog fail
   closed without hangs.
7. **F-006 regression:** session active → dialog takes foreground → type
   immediately; no key is swallowed with no effect; the dialog receives what
   the user typed.
8. **E2E (real Windows, per `docs/TEST-PLAN.md` §9 style):** Notepad Open and
   Save As happy paths; folder navigate; Esc; confirmation-box control run;
   Properties dialog control run; elevated-dialog control run; DPI /
   multi-monitor placement; Everything-down error state.
9. **Gates:** `dotnet build -p:Platform=x64 -warnaserror` and
   `dotnet test -p:Platform=x64` must pass; no new analyzer errors; no
   performance regression beyond the repo's rule; never remove a test.

## 8. Phased Delivery

- **Phase 0 — live spike (no production behaviour change).** Prove: the
  folder read route (`WM_GETISHELLBROWSER` chain), Win32 focus identification
  of the items view vs filename box, initial focus on Open vs Save (does the
  filename box start focused? — usability finding), UIA visibility, elevated
  dialog behaviour, and Office/MMC pickers. Deliverable: probe evidence in
  `docs/` and this spec updated with findings. **No feature code.**
- **Phase 1 — read + search.** Eligibility + folder resolve + dialog session
  with the popup; activation temporarily select-only or session-end-only;
  everything fail-closed. Prove the F-006 race is closed.
- **Phase 2 — activation.** D2/D4 selection and navigation; D1 filename write
  only if approved.
- **Phase 3 — latency + polish.** Optional dialog priming (4.8), docs/Features
  updates, final performance evidence.

## 9. Out of Scope

- Custom / non-native file pickers, browser or Store pickers, app-specific
  browse dialogs.
- Replacing Quick Switch or changing its on-return vs first-open rule (audit
  F-001 remains a separate owner decision).
- Recursive/subfolder search inside dialogs (see `docs/Subfolder-Search-Spec.md`).
- File management (copy/move/rename/delete) inside dialogs.
- Any change to the popup UI, Explorer session behaviour, ranking, or settings
  surface beyond what is listed here.
- Persisting per-dialog state across sessions.
- Requesting elevation to reach elevated dialogs.

## 10. Acceptance Criteria

A future implementer can declare this feature complete only when all hold:

1. Typing in the file list of a live Open dialog (Notepad fixture) shows the
   popup fitted by the existing `PopupPlacement` module to that dialog the
   same way a resized Explorer window is fitted, searching the dialog's shown
   folder, with the same result ordering/highlighting as Explorer.
2. Typing in the filename box of Open and Save dialogs is untouched.
3. Enter never launches the file's app by itself. Enter on a file writes the
   name and presses Open or Save. Enter on a folder steps in and leaves the
   dialog open.
4. Address bar, file-type box, buttons, and `?` confirmation boxes never
   trigger the popup; Properties/custom dialogs never trigger it.
5. Esc, foreground loss, and click-away dismiss exactly as in Explorer; the
   F-006 regression test passes.
6. Quick Switch behaviour with no active session is unchanged (its tests
   unmodified and green).
7. Build, full test suite, and analyzer gates pass on x64; no new UI
   automation framework; no dead-code duplicates (`*New`/`*V2`).
8. Docs SSOT updated in the same change (BRD/TDD/Features/ledger) so no
   user-facing claim disagrees with code.

## 11. Risks

| Risk | Why | Mitigation |
|---|---|---|
| Win internals fragility | `WM_GETISHELLBROWSER`/vtable chain is undocumented-adjacent and can shift across Windows builds | Phase 0 spike; fail closed; reuse the proven `ShellWindowLocator` chain patterns; live tests in suite |
| Accidental Save | Enter/Alt+D inside another app's dialog is high-consequence | Address-bar Enter never sends IDOK and parks the default button on Cancel. A file Enter clicks IDOK only after the file-name box reads back that name. Picker re-check at the last instant; in-flight lock |
| Focus theft / typing hijack | A popup that grabs keys from the filename box is worse than no feature | Items-view-only eligibility; filename box always passes through; F-006 closed first |
| Undiscoverable in Save As | Save dialogs often open with the filename box focused | Phase 0 observation; if so, document "click the list first" and reconsider an owner-approved trigger; never hijack the box |
| Elevated dialogs | UIPI silently blocks messages | Detect failed writes, fail closed, log once, never elevate |
| False interception | Misclassifying a custom dialog | Kind gate + address-band presence + focus gate; fail closed on any doubt |
| Performance regression | First keystroke pays classification + COM folder read | Phased slow-path first with measurement; optional priming later; existing 200ms-budget discipline |
| Doc drift | Features/BRD/TDD already over-claim dialog behaviour (audit F-001/F-008/C-051/C-053) | Acceptance criterion 8; update all SSOT docs in the shipping change |

## 12. Further Notes

- **Reuse inventory (prefer these over new code):** `FileDialogPickerKind`
  (kind), `FileDialogNavigator` + `IFileDialogNavigator` (all dialog writes),
  `DialogFolderSyncService` / `DialogFollowCoordinator` (Quick Switch, leave
  intact), `ExplorerContextClassifier` patterns (pure classification),
  `SearchOrchestrator` (session authority), `ActivationPolicy` (pure
  activation), `PopupPlacement` (Explorer fit and the Open/Save work-area
  corner; do not add a second placement class),
  `AppLogger` (closed vocabulary),
  `NativeMethods` (sole P/Invoke owner, all SendMessage-family calls
  ceilinged).
- **New owner files (recommended, one concept each):** a thin dialog context
  probe/service (Win32 + COM reads) plus a pure dialog context policy. Naming
  should follow the repo rule: one concept = one owner file, no
  `*New`/`*V2` duplicates; extend `ShellWindowLocator`'s interop for the
  shell-browser chain rather than duplicating it.
- **The existing safety comment in `FileDialogNavigator` is the model** for
  how this feature must be documented in code: explicit, load-bearing
  contracts written where the next agent will read them.
- **Do not treat this spec as authority over owner decisions**: §6 rows are
  genuinely open until the owner signs them; a future agent must not assume
  the "Recommended" column was approved.
