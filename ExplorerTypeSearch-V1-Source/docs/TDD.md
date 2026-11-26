# TDD — Explorer Type Search
## Technical Design Document
**Version:** 1.0  
**Status:** Development baseline  
**Platform:** Windows 10/11 x64  
**Framework:** WPF on modern .NET LTS  
**Search backend:** Everything SDK

---

# 1. Purpose

This TDD converts the BRD into an implementation architecture that an AI coding agent can follow without inventing unrelated functionality.

The architecture deliberately separates:
- Windows input observation;
- Explorer context resolution;
- search;
- search-session state;
- popup presentation;
- result activation.

This separation is mandatory because global input and Explorer integration are failure-prone areas. The UI must never be allowed to block the keyboard hook or Explorer.

---

# 2. Architecture

```text
                         Windows Desktop
                               |
                      WH_KEYBOARD_LL hook
                               |
                               v
                    +---------------------+
                    | KeyboardHookService |
                    | VERY SMALL CALLBACK |
                    +----------+----------+
                               |
                         Dispatcher
                               |
                               v
                    +---------------------+
                    |   AppController      |
                    | Search-session FSM   |
                    +----+------------+----+
                         |            |
             Explorer context         | Search
                         |            |
                         v            v
                +----------------+  +----------------------+
                | ExplorerContext|  | EverythingSearch     |
                | Service        |  | Service               |
                +--------+-------+  +----------+-----------+
                         |                     |
                         | COM/Shell           | Everything SDK
                         v                     v
                  Windows Explorer       Everything.exe
                         |
                         v
                +---------------------+
                |    SearchPopup      |
                | Borderless WPF      |
                +----------+----------+
                           |
                           v
                ExplorerSelectionService
```

---

# 3. Project Structure

```text
ExplorerTypeSearch/
  docs/
    BRD.md
    TDD.md
    TEST-PLAN.md
    AGENT-INSTRUCTIONS.md
  src/
    ExplorerTypeSearch/
      App.xaml
      App.xaml.cs
      AppController.cs
      ExplorerTypeSearch.csproj
      app.manifest
      Services/
        KeyboardHookService.cs
        ExplorerContextService.cs
        EverythingSearchService.cs
        ExplorerSelectionService.cs
      UI/
        SearchPopup.xaml
        SearchPopup.xaml.cs
      Native/
        Everything64.dll   (developer-provided, not committed)
  tests/
    ExplorerTypeSearch.Tests/
  scripts/
    Get-EverythingSdk.ps1
```

The final implementation may refactor these files, but responsibilities must remain separated.

---

# 4. Technology Decisions

## 4.1 Language
C#.

## 4.2 UI
WPF.

Reason:
- mature desktop framework;
- excellent overlay/window support;
- direct Windows integration;
- appropriate for a tiny desktop utility.

## 4.3 Runtime
Modern .NET LTS, x64.

## 4.4 Search
Open-folder read, plus the Everything SDK when a search needs it.

A normal name, with Include subfolders off, is read from the open folder
(`DirectFolderListing` through `SearchOrchestrator.CompleteFromFolderAsync`).
Everything is not asked. Include subfolders, and a name containing `*` or
`?`, use the Everything SDK. That SDK is a DLL/IPC interface and requires
Everything to be running. It exposes search configuration, query execution,
result enumeration, sorting and result metadata.

## 4.5 Explorer discovery
Windows Shell COM / `Shell.Application` / `IShellWindows` concepts.

## 4.6 Input
`WH_KEYBOARD_LL` only as the initial implementation mechanism.

The callback must:
- capture virtual key information;
- enqueue/post it;
- immediately call `CallNextHookEx`.

It must not:
- call Everything;
- access COM;
- touch WPF;
- query the filesystem;
- write logs;
- sleep;
- wait on locks.

Microsoft documents that low-level keyboard callbacks have a strict timeout and recommends keeping the callback short.

---

# 5. Application Lifetime

At startup:

```text
Start
 |
 +-- initialize logging
 +-- initialize tray icon
 +-- verify Everything DLL availability
 +-- one-shot start of official-installer Everything x64 (`-startup`) if
 |   installed but IPC is down (background, timeout, fail-soft)
 +-- verify Everything IPC when a search actually asks Everything
 |   (start once more if IPC went down after launch; never per keystroke;
 |   a normal open-folder name does not ask)
 +-- install keyboard hook
 |
 v
Running
 |
 +-- keyboard events
 +-- Explorer context resolution on relevant event
 +-- search sessions
 +-- popup
 |
 v
Exit
 |
 +-- cancel searches
 +-- close popup
 +-- remove keyboard hook
 +-- dispose tray icon
 +-- release resources
```

No normal main window is required.

Optional start-on-login is a single `SwiftLocate.lnk` in the user's
Startup folder (file existence is the source of truth — never a
settings.json key). Target = `Environment.ProcessPath`; working
directory = that exe's folder so `Everything64.dll` is found at login.
Both the tray tick and the lens ON/OFF pill read that file; a failed
write is fail-soft (menus re-read, never lie).

---

# 6. Search Session State Machine

States:

```text
INACTIVE
  |
  | printable key + Explorer file view
  v
ACTIVE
  |
  +-- printable key --> ACTIVE / new query
  +-- Backspace ------> ACTIVE / shortened query
  +-- Up/Down --------> ACTIVE / selection changed
  +-- Enter ----------> INACTIVE after activation
  +-- Esc ------------> INACTIVE
  +-- Explorer loses focus -> INACTIVE
  +-- Explorer context changes -> INACTIVE/rebind
  +-- foreground window changes (Alt+Tab, taskbar, Win, dialog) -> INACTIVE
  +-- mouse button pressed outside the popup -> INACTIVE
```

No keystroke dismisses: typing (letters, Shift+capitals, digits, special
characters) always keeps the session. The foreground watcher
(`ForegroundWatcherService`, EVENT_SYSTEM_FOREGROUND, no injection) and the
observe-only mouse hook (`MouseHookService`, WH_MOUSE_LL, never swallows)
feed the controller, which decides via the pure `SessionDismissalPolicy`
and ends the session through `SearchOrchestrator.ForegroundLost()` /
`OutsideClick()` (`session.end reason=foreground|outside-click`). The
foreground handle is GA_ROOT-resolved first (raw handles are often
children); unresolvable attention ends the session fail-safe. Popup
hit-testing (`ContainsScreenPoint`, physical pixels → view-owned DPI math)
reports hidden/unresolvable as outside, so geometry failures dismiss
rather than strand a session.

Invariant:

> A search session is always bound to one window HWND and one folder snapshot.

If the active window changes, the old session must not continue searching the old folder.

A native Open or Save file list is a second session kind (`SearchSessionKind.FilePicker`). It binds that dialog and the folder the dialog is showing. Its list uses `PopupPlacement.ComputeTaskbarCorner`: the bottom-right of that monitor's work area, at that monitor's DPI. The first time an Open or Save window is shown with the folder panel on, that window is moved 5 DIP to the right of the panel and then left where it is until it closes. If the app itself jumps the window straight back to where it opened (its own centering/restore racing the show), it is parked again by whichever look finds it, however late — never bounded by time (owner decision 2026-10-11); a drag always wins. Another file window is moved on its own first show. Turning the panel off puts each moved window back. Enter on a file writes that name and posts one click on Open or Save. Enter on a folder steps into it and does not press the button. An Explorer session still uses the inside-the-window fit.

---

# 7. Keyboard Processing

## 7.1 Hook layer

The hook layer produces a minimal `KeyboardEvent` containing:
- virtual key;
- key-down semantics.

No character translation occurs in the hook.

## 7.2 Dispatcher layer

The WPF dispatcher performs:
- modifier-state inspection;
- `ToUnicode` translation;
- Explorer context inspection;
- search-session decisions.

This prevents slow work from occurring in the low-level hook.

## 7.3 Modified keys

Do not start a search for keys modified by:
- Ctrl;
- Alt;
- Windows key.

Shift is allowed for producing uppercase/symbol characters (it is
transparent except for one consumer: Shift+Delete = permanent file delete —
see Delete below; Shift+arrows arrive as the plain key and take the
plain-key path). All OTHER Ctrl/Alt/Win chords pass through natively while
a session is active and the session ignores them — none dismisses, none
edits the query. EXCEPTION (FR-011a/FR-021, exact chords, Ctrl only, no
Alt/Win): Ctrl+Backspace (word-wise backward deletion, session-owned
AND consumed) and Ctrl+A (query-text select, session-owned AND consumed).
Ctrl+Delete is deliberately NOT owned (native Explorer no-op — passes
through, dispatcher Ignores it, query untouched).

Special keys:
- Esc (convergent cancel — passes through natively);
- Backspace (session-owned: swallowed, edits the query; NEVER ends the
  session — emptied query parks in "Type to search", typing resumes;
  parked-state Backspace is a silent no-op);
- Enter (session-owned: swallowed, activates immediately);
- Up/Down (session-owned: swallowed, move OUR selection — native focus
  no longer follows);
- Home/End (session-owned: swallowed; move the typing caret to the start/end
  of the query — they do NOT jump to the first/last result, and native focus
  must not slam to the first/last file and tear the mirrored selection);
- Left/Right and Ctrl+Left/Right (session-owned: swallowed; move the typing
  caret, Shift extends the selection — native focus must not move under the
  mirrored selection; `KeyDispatchPolicy` returns `MoveCaret`);
- Delete (session-owned: swallowed for timing control — the dispatcher
  deletes the popup's OWN highlighted result via the native-equivalent
  Shell delete: recycle normally, permanent with Shift+Delete (press-time
  Shift flag). Never edits query text in an Explorer session; in an
  Open/Save picker session Delete edits the query text instead and never
  deletes a file (owner decision 2026-09-28 — File-Dialog-Search-Spec D3).
  ENDS the session first (popup hides)
  so the Shell confirm dialog takes focus — no re-query afterwards. After
  Yes or No, focus is restored to the SHELLDLL_DefView items view (not the
  DUIViewWndClassName host DirectUIHWND and not the nav-pane tree) so typing
  starts a new search. True passthrough would race the ~80ms trailing
  selection mirror and could delete the wrong file — FR-011b);
- Ctrl+A (exact chord: Ctrl only, no Alt/Win — session-owned AND consumed:
  selects the query text instead of mass-selecting Explorer files; typing
  replaces the selection, Backspace clears it into the parked empty state
  (session stays — FR-011 airtight rule). Decided from the hook's
  press-time modifier snapshot, rated in KeyDispatchPolicy BEFORE the
  printable rule, idle Ctrl+A ignores);
- Ctrl+Backspace (exact chord: Ctrl only, no Alt/Win —
  session-owned AND consumed: word-wise backward deletion, DeleteWord intent
  with MoveDelta -1; no caret model, so it eats the trailing word;
  selected/single-word/emptied query parks in "Type to search",
  session stays — FR-011a; idle chord ignores). Ctrl+Delete is NOT a chord
  (native no-op, dispatcher Ignores it — removed from the query box);
- Typing keys: all unmodified printables are session-owned (swallowed)
  while a session is active, so native type-ahead cannot fight the popup.
  The FIRST keystroke always passes through (context unconfirmed).
- Airtight rule: NO editing/typing keystroke (printables, Backspace,
  Left/Right, Up/Down, Home/End, Ctrl+A, Ctrl+Backspace) and NO file-delete
  keystroke (Delete, Shift+Delete) can end a session — sessions end only via
  Esc, Enter-activation, foreground loss, or outside click.

Other function/navigation keys are ignored in V1.

## 7.4 Per-keystroke fast path (instant feel)

Full classification (UIA ancestor walk + Shell COM + folder resolve)
costs 100s of ms and ran before EVERY keystroke — the popup could not
feel instant. While a session is active with a handled (non-Ignore) key,
the controller instead re-captures a cheap window triple (foreground
root HWND + window title + focused element's UIA class — O(1) user32
reads + one UIA property, no walk, no COM) and reuses the bound folder
snapshot when it still matches the session-start triple
(`SessionWindowBinding.Matches`, pure + unit-tested). Title catches
same-window navigation; focused-class catches focus leaving the list
(address bar, search box, rename, dialogs); empty captures never match.
 ANY mismatch — or any unhandled key — takes the slow verified path
 unchanged. The fast path can only skip work, never change a decision.

## 7.5 Selection mirroring (shared popup/Explorer selection)

After every successful render and every selection move, the
orchestrator mirrors the popup's highlighted result into the session
window's native selection via Shell FolderView
`SelectItem(ParseName(name), SELECT|DESELECTOTHERS|ENSUREVISIBLE|
FOCUSED)` (verified live 2026-09-10: exclusive select + focus + scroll
into view; data-level, so no UIA virtualization pitfalls). Seam
`ISelectionSync` (production `ShellSelectionSync`, recording fake in
tests): render mirrors the top row, moves mirror the new highlight
(incl. wrap), empty/stale renders mirror nothing, sync failure is
logged (Debug `selection.synced ok=`) and never surfaces — the popup
stays authoritative. `ISearchPopup.SelectedResult` is read synchronously
on the UI thread, so mouse selection changes are mirrored correctly too
(no index tracking, no drift). Same-name file+folder collision picks the
first match (documented residual — same folder, same name, rare).

---

# 8. Explorer Context Resolution

## 8.1 Foreground test

Call `GetForegroundWindow`.

Confirm the foreground window is Explorer using class names such as:
- `CabinetWClass`;
- `ExploreWClass`.

Window-title matching is not acceptable.

## 8.2 Focus exclusion

Use `GetGUIThreadInfo` to identify the focused child window.

Do not intercept typing when focus appears to be:
- address bar;
- search box;
- rename editor;
- generic edit/combo/search control.

This is a conservative safety layer. It must be tested against current Windows 10 and Windows 11 Explorer.

## 8.3 Folder resolution

Use Shell windows enumeration and match the Shell window HWND with the foreground Explorer HWND.

Read its current location and convert a `file:///` URL to a Windows path.

Do not use the Explorer window title to infer the folder.

Win11 Explorer tabs that share one frame HWND: V1 uses the first
`Shell.Windows` row for that HWND. Extra tabs are a known unresolved
limitation — see `docs/Win11-Explorer-Tabs-Known-Issue.md`. Do not
reintroduce title-based row picking without a proven live
`Shell.Windows` row for the visible tab.

## 8.4 Non-filesystem locations

V1 should gracefully refuse to activate for locations that cannot be resolved to a normal filesystem path.

Examples:
- Home virtual namespace;
- This PC;
- Libraries;
- search results;
- special shell namespaces.

Do not crash.

---

# 9. Everything Integration

Everything is required for subfolder matches and for names containing `*` or `?`. A normal name in the open folder does not ask it (§9.1).

The application must use the official `Everything64.dll` SDK.

The SDK documentation explicitly supports:
- `Everything_SetSearch`;
- `Everything_SetMatchPath`;
- `Everything_SetMax`;
- `Everything_SetSort`;
- `Everything_SetRequestFlags`;
- `Everything_Query`;
- result count/path/name APIs.

## 9.1 Search expression

With Include subfolders off and no `*` or `?` in the name, there is no
Everything query. `SearchOrchestrator.CompleteFromFolderAsync` reads the
open folder (`DirectFolderListing`) and that read is the whole list.
A stopped or missing Everything leaves that list up.

When Everything is asked — a wildcard name, or a folder whose walk was not
complete — the expression is direct children only:

```text
parent:"<folder>\" <userQuery>
```

A wildcard-free name never reaches the engine through this path: the folder
read IS the answer (every match is a direct child by definition), so
`DirectFolderListing.AnswersWholeQuery` lets `SearchCore` skip the query —
and the static gate with it. Measured 2026-11-16 on Everything 1.4.1
(6.4M items): `parent:` is a 250-500 ms full property scan, so a keystroke
in an Open/Save dialog or in Include-subfolders mode no longer pays it.

Example:

```text
parent:"C:\Users\Mayank\Documents\" invoice
```

Verified live 2026-09-10 (Everything 1.4.1): `parent:` returns direct
children only; the old bare `"folder\"` scope was recursive and must not
be used. Drive-root scope (`parent:"C:\"`) verified live. Query text
escaping is owned by `EverythingQueryBuilder` (unit + live tests).

## 9.1a Result relevance (client-side)

The SDK's name-ascending sort is alphabetical only, so a contains-match
can outrank the prefix match the user means. The service over-fetches
(100 rows) and the pure `SearchResultRanker` enforces the contract:
file-name matches only (ground truth regardless of SDK path-matching),
names starting with the query first, then alphabetical
(case-insensitive, ordinal tiebreak), capped at the requested count.

The Explorer popup therefore ranks on **match quality alone**. Recent usage
(Global Search's `usageRank` lead, `docs/Recent-Logic.md` rule 16) is
intentionally **not** applied on any popup surface — Explorer type-to-search,
Open/Save dialog search, file-picker search, or the subfolder block (owner
decision 2026-11-25). The popup answers "what in this folder matches what I
typed"; Global Search answers "what do I use most, across the disk". A row's
open-count badge is display only and never re-sorts.

## 9.2 Query configuration

V1:
- case insensitive;
- partial filename match (a word without `*`/`?` is a contains match — `inv` finds `invoice` and `my-invoice`);
- `*` / `?` in a word are Everything's own wildcards (unquoted in the SDK query). The app does not reimplement glob. Words without those characters stay partial (contains) matches — `inv` finds `invoice` and `my-invoice`;
- regex off;
- whole-word off;
- file + folder results;
- max result count 50 visible candidates; when more ranked hits exist, the status bar says "Showing the top 50" (not a complete folder listing);
- name ascending unless reference testing proves another default is preferable.

## 9.3 Request flags

Request only data required by the popup:
- filename;
- path;
- full path;
- attributes if needed.

Do not request content, hashes, thumbnails or expensive metadata.

## 9.4 Quiet engine start/restart (owner decisions 2026-09-15/16)

The lens-menu Everything row is the engine action row. When the host
reports `Running`, clicking the row quietly exits the running Everything
(<c>Everything.exe -exit</c>, hidden) and starts it again through the
existing silent <c>-startup</c> path, so a stalled change monitor catches
up without the user touching Everything. When the host reports
`InstalledStopped`, the same click STARTS the engine through the explicit
`Menu` start trigger (owner decision 2026-09-16) — a deliberate user
action, always allowed, still deduped by the in-flight start so a rapid
double-click starts one instance. The restart path waits bounded for IPC
to drop before starting, so a wedged engine can never be double-started.
A `NotInstalled` click is a dead click (nothing to start). Owner of
status/start/exit/restart is `EverythingHostService`; query P/Invoke stays
on `EverythingSearchService`. The controller paints the transient sentence
("Restarting Everything…" / "Starting Everything…") BEFORE the action
(footer, and the idle/no-match card while the list is empty) so it is
visible while the engine is down; a successful action re-runs the live
session once and its render repaints the footer.

---

# 10. Search Concurrency

Search must be asynchronous.

Each query receives a logical generation/cancellation token.

Example:

```text
Query 1: "i"
Query 2: "in"
Query 3: "inv"
Query 4: "invo"
```

If Query 1 returns after Query 4, Query 1 must be ignored.

Preferred pattern:

```text
CancellationTokenSource previous -> Cancel
create new CTS
capture query + folder + hwnd
perform Everything call on worker thread
verify token/query/hwnd before UI update
```

Do not allow stale results to overwrite current UI.

---

# 11. Popup Window

The popup shall be:
- WPF;
- borderless;
- transparent outer window;
- rounded inner border;
- no taskbar entry;
- topmost only as needed;
- `WS_EX_TOOLWINDOW`;
- `WS_EX_NOACTIVATE`.

The popup should not become the foreground application.

The Explorer window should remain the user's logical work surface.

## 11.1 Popup contents (SUPERSEDED layout — shipped: query at BOTTOM)

Shipped V1 layout (owner 2026-09-10, Listary parity per behaviour matrix rows
4–5; query-bottom + results-above WINS over the starter sketch below):

```text
[file/folder icon] filename            [pill]

[file/folder icon] filename            [pill]

...

[search icon] query                     status + hints + brand
```

Name-only rows (no path line — UX-005, owner 2026-09-10); matched text red;
first row pre-selected. Starter sketch retained for history only:

```text
[search icon] query                         status

[file/folder icon] filename
                  path

[file/folder icon] filename
                  path

...

↑ ↓ navigate   Enter open/select   Esc close
```

The visual design is intentionally approximate in the starter implementation. Final pixel/behaviour parity requires observing the installed Listary reference and iterating.

---

# 12. Popup Positioning

Shipped: File Explorer uses `PopupPlacement.Compute` / `ComputePhysical` through `SearchPopup.PositionNearExplorer` (inside the window, 1 physical pixel in from the bottom and right, shrink only). An Open or Save search uses `PopupPlacement.ComputeTaskbarCorner` through `SearchPopup.PositionOnTaskbar` (work-area bottom-right, no inset, the file window's rectangle is not read). The first time an Open or Save window is shown with the folder panel on, `DialogBesidePanel` moves that file window 5 DIP past the panel and does not move it again for anything you do until it closes; only the app jumping it straight back to where it opened is parked again, by whichever look finds it and however late — no time bound (owner decision 2026-10-11). Another file window is moved on its own first show. Turning the panel off puts each moved window back.

Starter sketch, Explorer only:

Use the active Explorer HWND rectangle.

Initial target:
- lower-right inside/near the Explorer client area;
- margin from edges;
- never outside visible monitor bounds.

Final implementation must use DPI-aware coordinates.

Important:
- multi-monitor;
- negative monitor coordinates;
- 125%, 150%, 200% scaling;
- Explorer maximized;
- Explorer restored;
- Explorer resized.

A dedicated `PopupPlacementService` should eventually own this logic.

---

# 13. Result Activation (SHIPPED — starter section below retained for history)

Shipped V1 (owner 2026-09-09/10): Enter OPENS the selected item immediately —
files via `ShellExecute` (`ExplorerSelectionService.OpenPath`), folders by
navigating the EXISTING session window (`TryNavigateExistingWindow`,
`ActivationPolicy.Primary`); `explorer.exe /select` is strictly the
last-resort fallback when both in-place paths fail. Popup selection is
mirrored into Explorer native selection via Shell `SelectItem`
(`TrySyncSelection`, best-effort silent). V1 starter sketch:

```text
explorer.exe /select,"C:\path\file.ext"
```

This is intentionally simple but is not the final parity implementation.

Production requirement:
- prefer selecting/opening in the existing Explorer window;
- avoid creating a duplicate Explorer window where possible;
- preserve the user's current Explorer context.

The agent must investigate Shell COM selection mechanisms before declaring this area complete. (Done for V1: `SelectItem` parity verified live 2026-09-10.)

---

# 14. Icon Strategy

V1 may use lightweight glyphs for reliability.

Production target:
- obtain the real Windows Shell icon for each result;
- cache icons by extension/path where appropriate;
- never perform icon extraction synchronously on the UI thread for a large result set.
- After the last keystroke, wait 125ms, then extract 4 rows at a time with 15ms between batches. Halving those two waits (they were 250ms and 30ms) makes the list fill about twice as fast. The batch stays 4 so one tick still cannot stall Esc, and the shell is not asked for more work at once.

---

# 15. Error Handling

### Everything unavailable
If a search needs Everything and 64-bit official-installer Everything is
missing (or only 32-bit) or a one-shot start fails, paint the existing
empty-state card and footer with **Everything x64 is not installed. Need
x64.** A normal open-folder list is not that card: those names stay. Do not
use the generic "Search error" string for a missing engine. Do not open a
download page or installer. Do not freeze Explorer. SwiftLocate stays in
the tray.

Locate order: IPC already up → Windows install record (any folder) →
`C:\Program Files\Everything\Everything.exe`. Ignore
`C:\Program Files (x86)`. Portable unzip with no installer is out of
scope unless IPC is already up.

The lens stroke is green when IPC is up, red otherwise. The lens menu
Everything row is clickable (green/red dot, not a toggle): a running
engine restarts, a stopped one starts, a missing engine does nothing.
The tray icon is not recoloured.

### Everything query failure
When the search needed Everything, cancel that query. If open-folder names
are already on screen, leave them. Otherwise present a recoverable error.
Do not freeze Explorer.

### Explorer disappears
Close popup and cancel the session.

### COM failure
Treat Explorer context as unavailable.

### Hook installation failure
Fail startup with a clear diagnostic message.

### Unexpected exception
Catch at application boundaries, log, and keep the background utility alive where safe.

---

# 16. Logging

Log levels:
- Debug;
- Information;
- Warning;
- Error.

Do not log every keyboard event in production.

Useful events:
- app startup/shutdown;
- hook installed/uninstalled;
- Explorer session started;
- query duration;
- query result count;
- Everything connection failure;
- popup open/close;
- activation failure.

Logs must not contain sensitive file names by default unless diagnostic mode is explicitly enabled.

---

# 17. Resource Management

Keyboard hook:
- install once;
- unhook exactly once;
- maintain delegate lifetime.

COM:
- release enumerated Shell objects;
- do not leak COM references.

Cancellation:
- dispose old CTS after replacement.

Popup:
- reuse one popup window rather than constructing a new WPF window for every keystroke.

Everything:
- reset search state appropriately;
- do not terminate Everything.

---

# 18. Performance Budget

Target:
- idle CPU effectively negligible;
- popup creation/reuse no visible delay;
- search query dispatch under 50 ms on a healthy local system;
- no UI thread blocking;
- no filesystem enumeration on the UI thread or the keyboard hook (the open folder is read on a worker);
- no process creation per query;
- no global polling loop faster than necessary.

The performance budget is a target, not a promise. Actual results must be measured on Windows.

---

# 19. Testing Architecture

## Unit tests
Test:
- search query construction;
- state transitions;
- stale result rejection;
- path normalization;
- keyboard translation rules.

## Integration tests
Test:
- Everything SDK communication;
- real Explorer context resolution;
- result activation.

## UI tests
Test:
- popup visibility;
- query rendering;
- selection;
- keyboard navigation;
- positioning.

## Manual tests
Mandatory for:
- Explorer interaction;
- focus edge cases;
- multi-monitor;
- Windows 10/11;
- real Everything installation.

---

# 20. Test Data

Create a deterministic test folder:

```text
ExplorerTypeSearch-TestData/
  Invoice March.pdf
  Invoice April.pdf
  Invoice May.pdf
  Annual Invoice Report.docx
  Notes.txt
  report-final.pdf
  REPORT-2026.pdf
  Client Data/
    client-invoice.pdf
    client-notes.txt
  Empty Folder/
```

Also test:
- 1,000+ files;
- 10,000+ files;
- long paths;
- Unicode filenames;
- spaces;
- punctuation;
- duplicate names in different subfolders.

---

# 21. Critical Technical Risks

## R1 — Global keyboard interception
Mitigation:
- minimal hook callback;
- File Explorer file list, or a native Open/Save file list, decided in the dispatcher;
- strict exclusion of text controls;
- CallNextHookEx always.

## R2 — Explorer API variation
Mitigation:
- isolate ExplorerContextService;
- maintain Windows 10/11 test matrix.

## R3 — Wrong search scope
Mitigation:
- construct and log diagnostic search expression;
- automated query-construction tests;
- verify results against known fixture.

## R4 — Stale asynchronous results
Mitigation:
- cancellation token + query generation checks.

## R5 — Popup steals focus
Mitigation:
- WS_EX_NOACTIVATE;
- no activation on Show;
- test keyboard continuity.

## R6 — Selection opens duplicate Explorer
Mitigation:
- replace starter `/select` strategy with same-window Shell selection before production.

## R7 — DPI positioning
Mitigation:
- use PerMonitorV2 awareness;
- test 100/125/150/200%.

## R8 — Hook removal
Mitigation:
- deterministic IDisposable lifecycle and shutdown test.

---

# 22. Future Production Architecture

After the vertical slice works, refactor toward:

```text
Core/
  SearchSession
  SearchQuery
  SearchResult
  ResultRanking

Abstractions/
  IExplorerContextProvider
  ISearchProvider
  IResultActivator
  IKeyboardSource
  IPopupView

Infrastructure/
  Win32KeyboardSource
  ShellExplorerContextProvider
  EverythingSearchProvider
  ShellResultActivator

Presentation/
  SearchPopup
  PopupPlacementService

Diagnostics/
  AppLogger
  PerformanceMetrics
```

The key goal is testability and the ability to replace Windows integration pieces without changing business logic.

---

# 23. Build and Deployment

For development:
```powershell
dotnet build -p:Platform=x64 -warnaserror
dotnet test -p:Platform=x64
```

For self-contained x64, ship a **folder** publish (not a single-file exe). Release (the exe the owner runs, Information-only logging): `scripts/Build-Release.ps1`. Dev diagnostics copy (Debug build, logs Debug): `scripts/Build-Dev.ps1`. `scripts/Rebuild-SwiftLocate.ps1` publishes both, keeps both, and starts the Release program.

Single-file publish is banned: Release crashes at startup inside WPF HwndSubclass (`DllNotFoundException` in `SetWindowLongPtrWndProc`, proven 2026-09-10). `PublishSingleFile` is `false` in the csproj; do not pass `-p:PublishSingleFile=true` and do not re-enable it without a verified startup run.

```powershell
powershell -ExecutionPolicy Bypass -File scripts\Build-Release.ps1
powershell -ExecutionPolicy Bypass -File scripts\Build-Dev.ps1
```

Everything SDK DLL must be present beside the executable.

The eventual installer can be:
- MSIX;
- Inno Setup;
- WiX.

Do not build an installer until the application behaviour is stable.

---

# 24. Non-Negotiable Engineering Rules

1. Never block the keyboard hook.
2. Never block the WPF UI thread on Everything.
3. Never build a custom file index.
4. Never inject code into Explorer.
5. Never interfere with non-Explorer applications.
6. Never intercept typing in Explorer text-entry controls.
7. Never trust stale async results.
8. Never claim a test passed without actually running it.
9. Never fix a symptom without identifying the root cause.
10. Never add unrelated features during bug fixing.
11. Never replace Everything for subfolder matches or for `*` / `?` names. The open-folder read in §9.1 is the allowed exception. Do not build a private index.
12. Never declare production-ready based solely on successful compilation.

---

# 25. Definition of Technical Completion

Technical completion requires:
- Release build succeeds;
- Everything SDK integration works;
- Explorer folder resolution works;
- popup works without stealing focus;
- keyboard flow works;
- result activation works;
- Windows 10 and Windows 11 test matrix passes;
- no P0/P1 defects;
- stress test completed;
- idle CPU/memory checked;
- hook lifecycle verified;
- all known limitations documented.
