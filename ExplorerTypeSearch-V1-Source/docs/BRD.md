# BRD — Explorer Type Search
## Business Requirements Document
**Product:** Explorer Type Search  
**Document version:** 1.0  
**Status:** Development baseline / V1  
**Target platform:** Windows 10 and Windows 11, x64  
**Primary reference:** Listary Type-to-Search user experience  
**Search engine:** Everything (mandatory dependency)

---

## 1. Executive Summary

Explorer Type Search is a lightweight Windows background utility that adds a Listary-style type-to-search interaction to Windows File Explorer.

The user should be able to open any normal File Explorer folder, leave the Explorer file view active, and simply begin typing. The utility detects the typing, determines which Explorer window is active and which folder it is displaying, queries the already-installed Everything search engine, and presents the results in a compact, borderless overlay visually attached to that Explorer window.

The product is intentionally narrow. It is not intended to become a general launcher, desktop search application, content search engine, clipboard manager, or replacement for Everything.

Two owner-requested additions extend it without changing that boundary: **Global Search** (a separate Raycast-style whole-PC file/folder surface with its own master switch — `docs/Global-Search-Spec.md`) and **Snippets** (text expansion with its own master switch — `docs/Snippets-Logic.md`). The Explorer type-to-search popup stays the core product.

The product's value is the interaction layer:

**Explorer + type-to-search + Listary-like result popup + Everything search speed.**

Everything is a mandatory prerequisite and is responsible for indexing and search. The application should use the official Everything SDK/IPC rather than scraping the Everything UI or implementing a custom index.

---

## 2. Business Objective

Create a small, fast, reliable Windows utility that provides the most useful part of Listary's Explorer integration without reproducing the rest of Listary.

The desired experience is:

1. User is working in File Explorer.
2. User starts typing a filename.
3. A compact search popup appears without requiring Ctrl+F or a visible search box.
4. Results update as the user types.
5. User can navigate results entirely from the keyboard.
6. Selecting/confirming a result takes the user to the file/folder in Explorer.
7. When the search session ends, Explorer feels exactly as it did before.

---

## 3. Product Scope

### 3.1 V1 in scope

- Background Windows utility.
- Windows 10/11 x64.
- Everything mandatory.
- Global keyboard observation with strict Explorer-only activation.
- Active Explorer detection.
- Current Explorer folder resolution.
- Search of the current folder's direct children; deeper rows only when Include subfolders is on (owner 10/09/2026).
- Incremental search as the user types.
- Compact Listary-inspired popup.
- Result name and path display.
- File/folder distinction.
- Keyboard navigation.
- Escape to cancel.
- Backspace to edit query.
- Enter to activate selected result.
- Mouse selection/double-click.
- Explorer result selection/opening.
- Multiple Explorer windows.
- Explorer focus loss handling.
- Cancellation of stale searches.
- Error handling if Everything is unavailable.
- Tray icon and clean exit.
- Structured logging suitable for diagnosing issues.
- Automated/unit-testable domain logic where practical.
- Manual/UI test matrix for real Windows validation.

### 3.2 V1 explicitly out of scope

- File-content/full-text search.
- OCR.
- PDF indexing.
- Office content indexing.
- Custom filesystem index.
- Replacing Everything.
- Application launcher.
- Web search.
- Clipboard manager.
- Pressing Open or Save for the user (quick-save/open).
- Custom file preview.
- Cloud search.
- Browser integration.
- Type-to-search outside File Explorer and a native Open or Save file list.
- Linux/macOS.
- 32-bit Windows.
- Custom Everything database management.

---

## 4. Target Users

Primary user:

- Windows power user.
- Frequently works in File Explorer.
- Wants to locate files without reaching for the Explorer search box.
- Has Everything installed and running.
- Prefers keyboard-driven workflows.

The product must remain usable by a non-technical user after installation. The normal operating experience should require no configuration.

---

## 5. User Stories

### US-01 — Start search
As a user in File Explorer, I want to type a filename directly so that matching files appear without opening a search box.

### US-02 — Incremental refinement
As I continue typing, I want results to update immediately so that I can narrow the result set.

### US-03 — Backspace
As I make a typing mistake, I want Backspace to remove the last query character and refresh results.

### US-04 — Cancel
As a user, I want Esc to dismiss the search overlay and return to normal Explorer use.

### US-05 — Keyboard selection
As a keyboard user, I want Up/Down to change the selected result and Enter to activate it.

### US-06 — Folder awareness
As a user in a particular Explorer folder, I want results from that folder. With Include subfolders off, only the files and folders directly in it. With Include subfolders on, matches inside subfolders may be added. Not an unrelated list from the rest of the PC.

### US-07 — Multiple Explorer windows
As a user with several Explorer windows open, I want the search to apply to the currently active Explorer window only.

### US-08 — Safe typing
As a user, I want the utility to stay completely out of the way when I am typing in Chrome, Word, Visual Studio, the Explorer address bar, the Explorer search box, or a rename field.

### US-09 — Fast response
As a user, I expect the popup and results to feel instantaneous and never make Explorer hang.

### US-10 — Failure recovery
As a user, if Everything stops, I still want the names in the open folder. I want a clear recoverable error only when Everything is actually required: a name containing `*` or `?`, or matches inside subfolders. Explorer and SwiftLocate must not freeze.

---

## 6. Core Functional Requirements

### FR-001 — Background operation
The application shall run primarily as a background/tray process.

### FR-002 — Where typing starts a search
Type-to-search starts in a File Explorer file list, and in the file list of a native Open or Save window. It does not start in other applications, in the file-name box, in a confirmation box, or in Properties. The Open or Save list stays at the right of that screen, resting on the taskbar. When the folder panel is on, the Open or Save window starts 5 DIP to the right of that panel the first time that window opens, and then stays where you put it until you close it. Another program's file window is placed the first time that window opens. Turning the folder panel off puts each moved window back where it opened. Enter on a file writes that name and presses Open or Save. Enter on a folder steps into it and does not press the button.

### FR-003 — Explorer identification
The application shall identify Explorer windows using robust Windows APIs and shall not rely only on a window title.

### FR-004 — Current folder
The application shall resolve the active Explorer window's current filesystem folder.

### FR-005 — Current folder search
The search shall list the current Explorer folder's direct children only,
read from that folder at the moment of typing (SUPERSEDES the 2026-09-10
`parent:`-only rule for this default search). Everything is not asked, so
the list stays when Everything is stopped. A name containing `*` or `?`
still asks Everything. Include subfolders still adds Everything's deeper
matches, and those wait if Everything is slow or stopped. See §9.

Example:

`C:\Projects\MyApp\`

Query:

`invoice`

The default list is that folder's own names that contain `invoice`.
Everything is not asked. A name containing `*` or `?` uses the §9
expression.

### FR-006 — Everything dependency
The application shall use the official Everything SDK/IPC for subfolder
matches and for a name containing `*` or `?`. A normal name in the open
folder is read from that folder and does not need Everything.
**64-bit Everything from the official installer** is required for those
Everything searches. SwiftLocate does not index the PC and does not
download or install Everything.

If 64-bit Everything is installed but not running, SwiftLocate starts that
copy once at launch (tray only, `-startup`) and at most once more when a
search that needs Everything finds it closed. It never starts a new process
per keystroke, never starts 32-bit Everything, and never quits Everything on
exit. SwiftLocate stays in the tray even when Everything is missing.

If 64-bit Everything is missing (not installed, or only 32-bit) or a start
attempt fails, a search that needs Everything shows the empty-state card
and footer **Everything x64 is not installed. Need x64.** A normal
same-folder list stays. Idle ("Type to search") and real no-match
("No match found") wording stay unchanged. No download page, installer,
portable-folder picker, or Windows message box.

The search-bar lens is green when Everything is running and red otherwise.
The lens menu has an Everything row — the LAST row — with subtitle Running /
Not running / Not installed · Need x64 and a green/red dot. The row is
clickable (owner decisions 2026-09-15/16 — the row was status-only before):
a running Everything is quietly restarted (exit + start, about 1–3 seconds,
"Restarting Everything…") so a newly created file or folder that was
missing from search appears without the user touching Everything by hand;
a stopped Everything is started by the same click ("Starting Everything…",
owner decision 2026-09-16) — an explicit user action, never a per-keystroke
spawn. When the engine is back the open results re-run once. A Not
installed click is a dead click — this row never installs or quits
Everything, and SwiftLocate still does not index the PC itself. The tray
NotifyIcon stays the normal SwiftLocate product icon.

### FR-007 — Incremental search
Every meaningful query change shall initiate an asynchronous Everything search.

### FR-008 — Search cancellation
A newer query shall invalidate/cancel stale search work. A stale result must never overwrite a newer result.

### FR-009 — Query session
A search session begins when a printable character is typed while Explorer's file view is active.

### FR-010 — Query accumulation
Printable characters append to the active query.

### FR-011 — Backspace (airtight 2026-09-10)
Backspace removes the final query character. It NEVER ends the search
session — not even at empty: an emptied query parks the popup in its
"Type to search" idle state (list cleared, no error styling), and the next
printable resumes searching in the same session. Hammering Backspace on the
parked state is a silent no-op. Sessions end only via Esc, Enter-activation,
foreground loss, or outside click — no editing keystroke can dismiss one.

### FR-011a — Word deletion with Ctrl+Backspace (owner requirement 2026-09-10, narrowed 2026-09-13)
Exact Ctrl+Backspace (Ctrl only) deletes the word LEFT of the query end
("annual report" → "annual ") — standard textbox
behavior adapted to a caret-less query (a fully-selected or single-word
query clears entirely).
Alt/Win variants keep native behavior. Like Backspace, word deletion NEVER
ends the session: an emptied query parks in "Type to search" and typing
resumes; word chords on the parked state are silent no-ops. When NO
session is active, the chord is untouched (native behavior).
Ctrl+Delete was REMOVED from the query box (owner requirement 2026-09-13):
native Explorer treats it as a no-op, so it passes through natively and the
dispatcher Ignores it — it never edits query text.

### FR-011b — Delete / Shift+Delete delete the highlighted FILE in Explorer (owner requirement 2026-09-13)
While an Explorer session is active, unmodified Delete deletes the popup's
highlighted result via the native-equivalent Shell delete (recycle bin with
the standard Explorer confirm dialog); Shift+Delete permanently deletes it
(same Shell path without recycle, with the standard permanent-delete
warning). Delete NEVER edits query text (it removes a file, not a character). Delete ENDS the
session first — the popup hides so the Shell confirm dialog takes focus and
answers Enter/Esc immediately; there is no re-query afterwards (cancel at
the dialog simply leaves the search closed). After Yes or No, keyboard
focus returns to that folder's file list so the next letter starts a new
search without clicking.
Right-file guarantee: the target is always the popup's OWN highlighted
result (read synchronously at press time), never Explorer's native focus —
true key passthrough would race the ~80ms trailing selection mirror and
could delete the wrong file, so the hook swallows Delete for timing control
and the orchestrator deletes the popup path. Silent no-op when idle, on an
empty list, when the target vanished (ghost row re-queried away), or when
the target left the bound folder (those keep/refresh the live session
instead of deleting). In an Open/Save window's search, Delete edits the
search text instead and never deletes a file (owner decision 2026-09-28 —
see `docs/File-Dialog-Search-Spec.md` D3).

### FR-012 — Escape
Escape closes the popup and clears the active session.

### FR-013 — Navigation
Up and Down change the selected result with wrap-around. Left/Right,
Home/End and Ctrl+arrows move the typing caret inside the query text; they
do not jump to the first or last result (owner decision recorded in
AI_LEDGER). Explorer's native first/last-file jump is swallowed while a
session is active so the mirrored selection never tears.

### FR-014 — Enter
Enter activates the selected result.

### FR-014a — Session key ownership (native Explorer suppression)
While a session is active, unmodified typing keys, Up/Down, Home/End,
Left/Right, Delete, Enter and Backspace are session-owned (swallowed):
Explorer's native type-ahead and selection must NOT move underneath the
popup — the popup's highlighted row is the single selection Enter acts on,
and Delete acts on (FR-011b).
The owned modified chords are exact Ctrl+A (FR-021) and exact
Ctrl+Backspace (FR-011a) — every other
Ctrl/Alt/Win chord passes through natively (Ctrl+Delete included: native
no-op, dispatcher Ignores it).
Rationale change 2026-09-10: the old "native moves are harmless"
position was wrong (owner-reported "two selectors" bug). Modified keys,
Esc, Tab and function/navigation keys still pass through natively.
The FIRST keystroke of a session always passes through (the hook cannot
confirm a FileList context before the dispatcher classifies it;
 swallowing blindly would eat address-bar keystrokes) — one initial
 native jump is accepted, the popup selection stays authoritative.

### FR-014b — Shared selection (popup = Explorer selection)
The popup's highlighted result is also selected natively in the same
Explorer window (exclusive select + focus + scroll into view): there is
ONE selection, shared both ways in effect — typing/moving in the popup
moves Explorer's highlight, and Enter opens what both sides show.
Mirroring is best-effort and silent: if it ever fails, the popup stays
authoritative and nothing breaks. (Owner requirement 2026-09-10,
Listary parity.)

### FR-015 — Mouse
Mouse selection and double-click activation shall be supported.

### FR-016 — No result
The UI shall show an explicit "No match found" state (never a blank
list); with zero rows no file path is shown either.

### FR-017 — Error
Everything IPC errors shall be handled gracefully.

### FR-018 — Focus safety
The utility shall not steal focus merely by displaying its popup.

### FR-019 — Text controls
Typing shall not be intercepted while the Explorer address bar, Explorer search field, rename field, or another text-entry control has focus.

### FR-020 — Attention loss ends the session (strengthened 2026-09-10)
A session is keyboard-driven: it survives ANY keystroke (letters,
Shift+capitals, digits, special characters) and ends the moment attention
leaves the popup —
(a) the foreground window stops being the session's Explorer window
(Alt+Tab, taskbar switch, Win/Start menu, dialogs, lock screen), or
(b) a mouse button is pressed outside the popup (files, empty space, nav
pane, other apps, desktop, taskbar).
The popup hides at once (no waiting for the next keystroke); the ending is
logged as `session.end reason=foreground|outside-click`. Mouse wheel never
dismisses; clicks INSIDE the popup select/activate as before. Unresolvable
attention state (e.g. foreground handle unreadable) also ends the session —
a session never goes silently stale.

### FR-021 — Query select with Ctrl+A (owner requirement 2026-09-10)
While a session is active, exact Ctrl+A (Ctrl only — Alt/Win variants keep
native behavior) selects the typed query text in the popup instead of
mass-selecting Explorer files: the session owns and swallows this chord
(one of three owned modified chords — see FR-014a), the
query highlights in OS selection colors, typing REPLACES it, and Backspace
clears it into the parked empty state (the session stays — FR-011: no
editing keystroke dismisses). Moving through results never disturbs the
selection; Left/Right collapse it (ClearQuerySelection, silent no-op
when nothing is selected). Delete is NOT a query key: it deletes the
highlighted FILE (FR-011b). When NO
session is active, Ctrl+A is untouched (native Explorer select-all).

### FR-022 — Start on login
The user can opt in to launch SwiftLocate when signing in to Windows,
from both the tray right-click menu and the search-icon (lens) settings
menu. The on/off state is the presence of `SwiftLocate.lnk` in the user's
Startup folder — not a `settings.json` key. The shortcut target is the
running exe; its working directory is that exe's folder so
`Everything64.dll` still loads after a login launch. A failed write
must never leave the tick / ON pill lying: both menus re-read the file
on open and after a click.

---

## 7. UX Requirements

### UX-001 — Listary-inspired interaction
The interaction should feel like an Explorer enhancement, not a separate application window.

### UX-002 — Borderless popup
No title bar, standard minimize/maximize buttons, or normal taskbar button.

### UX-003 — Rounded surface
Use a modern Windows-style rounded rectangular surface.

### UX-004 — Compactness
The popup should display only enough results to be useful without covering the entire Explorer window.

### UX-005 — Result hierarchy
Each result row shows only:
1. file/folder icon or type glyph;
2. filename.
No path is shown under the name (owner decision 2026-09-10: the
searched folder is the visible Explorer folder, so the path line was
noise). The full path is still used internally (Enter, selection
mirroring) but never displayed. The query text matched inside a filename
renders red (first case-insensitive occurrence; owner requirement
2026-09-10) — the rest of the name stays in the default color.

### UX-006 — Selected result
The selected result must be visually obvious.

### UX-007 — Query visibility
The current query must be visible in the popup.

### UX-008 — Status
Searching/error/no-result state should be communicated subtly without disrupting typing.

### UX-009 — Position
The popup sits inside the active Explorer window, 1px in from that window's bottom and right edges, and on the screen. A smaller window shrinks the popup; a larger window does not stretch it.

### UX-010 — Multi-monitor
Popup positioning shall work on monitors with different DPI/scaling.

### UX-011 — Keyboard-first
All core functionality must be usable without a mouse.

---

## 8. Reference Behaviour

The provided Listary screenshot is a visual/interaction reference, not a source-code reference.

The implementation shall reproduce observable UX characteristics rather than copy proprietary implementation.

The agent shall maintain a reference matrix:

| Behaviour | Reference observation | Our implementation | Status |
|---|---|---|---|
| First character | To be observed |  |  |
| Popup timing | To be observed |  |  |
| Popup location | To be observed |  |  |
| Query display | To be observed |  |  |
| Result count | To be observed |  |  |
| Icons | To be observed |  |  |
| Path display | To be observed |  |  |
| Selection | To be observed |  |  |
| Up/Down | To be observed |  |  |
| Enter | To be observed |  |  |
| Esc | To be observed |  |  |
| Backspace | To be observed |  |  |
| Mouse click | To be observed |  |  |
| Focus loss | To be observed |  |  |

The agent must observe the installed reference product where possible before declaring UX parity.

---

## 9. Search Behaviour

Everything performs filename/path search; the application does not perform content search.

Search should default to:
- case-insensitive;
- partial filename matching;
- files and folders;
- CURRENT FOLDER ONLY — direct children, subfolders excluded (owner
  requirement 2026-09-10, overriding the original recursive default below);
- best match first (names starting with the query), then alphabetical;
- explicit "No match found" state (never a blank list);
- no regex;
- no whole-word requirement.

The exact search expression must be isolated behind `ISearchProvider` so future changes do not affect UI code.

Everything's official search syntax supports restricting searches to a folder using a trailing backslash (recursive), and supports `parent:` for direct children. The default search (Include subfolders off, no `*` or `?`) does not send that query: it reads the open folder. `parent:` is still the expression when a wildcard name asks Everything, and for the direct half of an Include-subfolders search. Deeper matches are a separate Everything query. A stopped Everything leaves the open-folder names on screen.

---

## 10. Performance Requirements

### PER-001
Keyboard hook callback must return quickly and must never perform COM, Everything, WPF, disk I/O, or logging.

### PER-002
Search requests must execute away from the WPF UI thread.

### PER-003
UI must remain responsive while search is running.

### PER-004
Stale search results must be discarded.

### PER-005
Popup appearance should target a perceived response below approximately 100 ms on a healthy local system.

### PER-006
The application should normally consume minimal CPU while idle.

### PER-007
The application must not poll Explorer continuously at a high frequency.

### PER-008
The application must not create a new process for every character typed.

---

## 11. Reliability Requirements

- No unhandled exception should terminate the background process.
- Failure of Everything should not freeze Explorer.
- Failure to resolve Explorer context should simply result in no activation.
- Hook cleanup must occur on application exit.
- COM objects must be released appropriately.
- Search cancellation must be deterministic.
- Popup must not survive after its Explorer target is gone.
- Application restart should restore normal operation without requiring a reboot.

---

## 12. Security and Privacy

- No cloud service.
- No telemetry in V1.
- No file contents are uploaded.
- Search queries remain local.
- Everything remains the local search engine.
- No administrator privileges required for normal operation.
- No DLL injection into Explorer.
- No modification of Explorer executable files.
- Global keyboard observation must be limited to the minimum information required for the feature.

---

## 13. Technical Constraints

- C#.
- Modern .NET LTS.
- WPF.
- x64.
- Windows 10/11.
- Everything mandatory.
- Official Everything SDK.
- Win32/COM interop where necessary.
- No custom indexing.
- No synchronous work in the keyboard hook.
- No Explorer process injection.

---

## 14. Acceptance Criteria

V1 is not complete until all critical criteria pass on a real Windows machine:

1. Everything running → app starts successfully.
2. Explorer open → typing a character shows popup.
3. With Include subfolders off, results are the current folder's direct children, read from that folder. Everything is not required for that list. A `*` or `?` name still uses Everything. Nested files stay absent until Include subfolders is on.
4. Results update while typing.
5. Backspace works.
6. Esc closes.
7. Up/Down works.
8. Enter activates.
9. Mouse selection works.
10. Multiple Explorer windows work.
11. Explorer address bar does not trigger search.
12. Explorer search box does not trigger search.
13. Rename does not trigger search.
14. Chrome/Word/Visual Studio typing is unaffected.
15. Explorer closing during search does not crash the app.
16. Everything stopping does not hang Explorer.
17. Rapid typing does not produce stale result display.
18. Popup works across multiple monitors/DPI configurations.
19. App can run for several hours without obvious CPU/memory growth.
20. Clean exit removes the keyboard hook.

---

## 15. Definition of Done

The product is Done only when:
- source builds in Release;
- packaged executable runs on clean Windows test environment;
- Everything dependency is detected;
- all critical manual tests pass;
- regression suite passes after every significant fix;
- no known P0/P1 defect remains;
- logs are sufficient to diagnose failures;
- documentation matches actual behaviour.

---

## 16. Future Enhancements — Not V1

Potential future features:
- exact Listary-style keyboard number shortcuts;
- native same-window selection without launching a new Explorer process;
- better shell icons;
- user-configurable popup size;
- search ranking refinement;
- direct-child vs recursive mode;
- exclusion rules;
- installer;
- update mechanism;
- accessibility;
- automated visual comparison against reference screenshots.

These must not be implemented merely because they are technically interesting.

---

## 17. External Technical References

- Listary Type-to-Search: https://www.listary.com/feature/search-files
- Listary download/platform information: https://www.listary.com/download
- Everything SDK: https://ftp.voidtools.com/support/everything/sdk/
- Everything C# SDK example: https://ftp.voidtools.com/support/everything/sdk/csharp/
- Everything searching: https://voidtools.com/support/everything/searching/
- Everything search syntax: https://voidtools.com/support/everything/search_syntax/
- Microsoft SetWindowsHookEx: https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowshookexw
- Microsoft LowLevelKeyboardProc: https://learn.microsoft.com/en-us/windows/win32/winmsg/lowlevelkeyboardproc
- Microsoft IShellWindows: https://learn.microsoft.com/en-us/windows/win32/api/exdisp/nn-exdisp-ishellwindows
