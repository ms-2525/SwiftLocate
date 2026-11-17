# TEST PLAN — Explorer Type Search

## 1. Test Execution Rule

The AI coding agent must run tests after every material implementation change.

Required loop:

1. Build.
2. Launch.
3. Perform targeted test.
4. Perform regression tests.
5. Inspect logs/errors.
6. Diagnose root cause.
7. Fix root cause.
8. Rebuild.
9. Repeat.
10. Only mark pass when observed on the real Windows environment.

A compilation success is not a functional pass.

---

## 2. P0 Tests — Must Pass

### P0-01 Basic search
- Open test folder.
- Click inside file view.
- Type `invoice`.
- Expected: popup appears and shows invoice matches from the current folder's
  direct children only, read from that folder. Everything is not required
  for this list. Subfolders are excluded — see P0-08. A name with `*` or `?`
  still asks Everything.

### P0-02 Incremental typing
Type `i`, `in`, `inv`, `invo`, `invoi`, `invoice`.
Expected: results correspond to the current query and never show stale earlier results.

### P0-03 Backspace
Type `invoice`, press Backspace twice.
Expected: query becomes `invo`, results refresh.

### P0-04 Escape
Start search, press Esc.
Expected: popup disappears and Explorer remains normal.

### P0-05 Enter
Search for unique file, press Enter.
Expected: selected item is opened/selected according to final activation specification.

### P0-06 Up/Down
Search with several results.
Expected: selection moves and wraps correctly.

### P0-06a Home/End and caret keys
Type a query of several characters with several results showing, note the
highlighted result, then press Home, End, Left, Right and Ctrl+Left/Right.
Expected: the typing caret moves inside the query text (Home to the start,
End to the end, Left/Right one character, Ctrl+arrows one word); the
highlighted result does not change and never jumps to the first or last
result; Explorer's own first/last-file jump never fires. Up/Down still move
the highlighted result.

### P0-07 Scope
Current folder:
`C:\Test\A`
Query:
`invoice`
A matching file exists in:
`C:\Test\B`
Expected: B result is absent.

### P0-08 Nested scope (direct-children-only)
Matching file exists in `A\Nested`.
Expected: nested result is ABSENT while Include subfolders is off. That
list is read from the open folder; Everything is not asked. SUPERSEDES the
pre-2026-09-10 recursive rule and the 2026-09-10 `parent:`-only rule for
this default search. Turning Include subfolders on may show the nested file
once Everything answers. The open-folder names stay if Everything is stopped.

### P0-09 Non-Explorer safety
Type in Notepad/Word/Chrome/Visual Studio.
Expected: utility does nothing.

### P0-10 Address bar safety
Focus Explorer address bar and type.
Expected: utility does not start popup.

### P0-11 Explorer search box safety
Focus Explorer search box and type.
Expected: utility does not start popup.

### P0-12 Rename safety
Rename an Explorer item.
Expected: utility does not start popup.

### P0-13 Multiple Explorer windows
Open A and B. Search in A, then B.
Expected: each query is scoped to its active window.

### P0-14 Explorer closes
Start search then close Explorer.
Expected: popup closes, no crash.

### P0-15 Everything unavailable
Stop Everything, then type a normal name in Explorer with Include
subfolders off.
Expected: no Explorer hang; SwiftLocate stays in the tray; the open
folder's matching names still appear. Everything is not asked. A name
with `*` or `?`, or Include subfolders on, is the part that needs
Everything: if 64-bit Everything is installed it may be started once
(`-startup`); if start fails or only 32-bit / missing, that search shows
**Everything x64 is not installed. Need x64.** (not "Search error"), and
any open-folder names already shown stay. Lens is red when not running,
green when running. The lens Everything row is clickable (Running / Not
running / Not installed · Need x64) with a green/red dot. Tray icon is
unchanged. Esc still closes.

### P0-16 Foreground loss dismisses
Start search, then Alt+Tab away (also: taskbar switch, Win key).
Expected: popup closes at once; typing in the new window starts nothing there until FileList typing.

### P0-17 Outside click dismisses
Start search, then click a file / empty space / nav pane in Explorer, and separately click another app.
Expected: popup closes on the click; the click itself acts normally; popup clicks (select, double-click) keep working.

### P0-18 Typing never dismisses
Start search, type letters, Shift+capitals, digits, special characters (`- _ . ( )SPACE`).
Expected: session stays alive through all of it; only Esc / Enter / foreground loss / outside click ends it.

---

## 3. P1 Tests

### P1-01 Empty query
Start, then remove all characters with Backspace.
Expected: session STAYS (FR-011 airtight rule) — popup parks in "Type to
search" (blank list, no error); typing resumes searching; hammering
Backspace on the parked state never closes anything. (Esc / Enter /
foreground loss / outside click still end sessions.)

### P1-01a Word deletion (Ctrl+Backspace; Ctrl+Delete is native no-op)
Start, type `annual report`, press Ctrl+Backspace.
Expected: query becomes `annual ` (trailing word eaten), session stays,
results refresh. Press Ctrl+Backspace again: popup parks in "Type to
search", session stays, typing resumes. Press Ctrl+Delete at any point:
query UNCHANGED (removed from the query box 2026-09-13 — native Explorer
no-op). With no popup, both chords behave natively (Explorer untouched by
the hook).

### P1-01b File deletion (Delete / Shift+Delete)
Start, type a query with 2+ results, move to the second row, press Delete.
Expected: the search popup closes AT ONCE and the standard Explorer recycle
confirm — naming THAT file — takes focus (Enter confirms, Esc cancels).
On confirm the file recycles; on cancel nothing happens; either way the
search stays closed, query text was never touched, and keyboard focus is
back on the folder's files-and-folders view — the next letter opens search
without clicking (not the address bar, not the left navigation pane).
Repeat with Shift+Delete: permanent-delete warning, same close + refocus
behavior. With an empty list or no popup, Delete behaves natively. Manual
E2E only (destructive): use scratch files, verify recycle-bin restore works.

### P1-02 Fast typing
Paste-like fast keyboard sequence manually or through UI automation.
Expected: final query wins.

### P1-03 No results
Type nonsense.
Expected: clean no-results state.

### P1-04 Case
Test uppercase/lowercase.
Expected: case-insensitive by default.

### P1-05 Spaces
Search `annual report`.
Expected: correct matching behaviour according to Everything syntax/reference.

### P1-06 Unicode
Search Unicode filenames.

### P1-07 Punctuation
Test hyphens, underscores, dots, parentheses.

### P1-08 Folder result
Search a folder name.
Expected: folder appears and can be activated.

### P1-09 Long filename
Expected: ellipsis/truncation, no layout break.

### P1-10 Long path
No path is displayed (UX-005, owner 2026-09-10).
Expected: name-only rows; popup remains stable. Rows show the Explorer
icon for the file type (same as Explorer shows); the matched query text
inside each filename renders light blue (`MatchHighlight`, #72B4FF; rest
of the name default color); scrollbar is the thin rounded modern style;
query bar is the dark rounded pill (`QueryBarBackground`, #292929).
Selected row is dark grey (`SelectedBackground`, #333333, also while
hovered); a merely hovered row is a slightly darker grey
(`HoverBackground`, #2B2B2B).

### P1-11 Query select (Ctrl+A)
Start search, type 2+ characters, press Ctrl+A.
Expected: query text highlights (OS selection color); Explorer files do NOT mass-select; typing a letter replaces the whole query; Backspace clears it into the parked empty state (session stays). Idle Ctrl+A (no popup) still selects all files natively.

### P1-12 Start on login
Right-click the tray icon: "Start on login" is present (tick = shortcut exists).
Open a search, click the lens, "Start on login" shows ON or OFF to match the tray tick.
Click it on: `SwiftLocate.lnk` appears in the Startup folder; both menus show on.
Click it off: the shortcut is gone; both menus show off.
After a Debug rebuild, turning it off then on retargets the shortcut at the running exe.

---

## 4. P1 Window/Display Tests

- Explorer maximized.
- Explorer restored.
- Explorer resized.
- Explorer near screen edge.
- Explorer on monitor 1.
- Explorer on monitor 2.
- Different monitor DPI.
- 100%.
- 125%.
- 150%.
- 200%.
- Negative monitor coordinates.

Expected:
- popup remains attached to target Explorer;
- popup remains fully visible;
- no flicker;
- no focus theft.

---

## 5. Stress Tests

### S-01 Large result set
Create at least 10,000 matching filenames.
Expected:
- UI remains responsive;
- only a bounded number of results are requested/displayed.

### S-02 Rapid query changes
Perform 50+ query changes.
Expected:
- no stale result display;
- no unhandled exceptions.

### S-03 Long running
Run utility for 4+ hours.
Expected:
- no obvious CPU growth;
- no obvious memory leak;
- hook remains active.

### S-04 Explorer churn
Open/close/navigate Explorer repeatedly.
Expected:
- no crashes;
- no orphaned popup.

### S-05 Everything restart
Start app, stop Everything, restart Everything.
Expected:
- utility recovers without restart where feasible.

---

## 6. Regression Checklist

After every fix:
- Basic search.
- Backspace.
- Esc.
- Enter.
- Up/Down.
- Home/End (caret moves in the query).
- Scope.
- Non-Explorer safety.
- Address bar.
- Rename.
- Multiple Explorer windows.
- Everything failure.

---

## 7. Defect Severity

### P0
- Explorer crashes/freezes.
- Other applications' typing is broken.
- Keyboard hook blocks Windows.
- Search causes system-level instability.
- Data/file operation is destructive.

### P1
- Core search unusable.
- Wrong folder results.
- Popup steals focus.
- Enter opens wrong item.
- Severe repeated crash.

### P2
- Visual defect.
- Positioning issue in an edge configuration.
- Minor keyboard issue with workaround.

### P3
- Cosmetic issue.
- Documentation issue.
- Non-critical enhancement.

---

## 8. Release Gate

Release is blocked by any open P0 or P1 issue.

## 9. Live-suite protocol (F-013/F-014 — Everything/indexer-dependent tests)

Live tests (`Everything*Live*`, `EverythingConcurrency*`) need a quiet idle
window + a fully indexed fixture; in-suite they flake (~10%, live-indexer
timing — ledger debt #5). Fixtures live through `LiveIndexRoot`
(`%LocalAppData%\SwiftLocateLiveTests`), never `%TEMP%`: a machine may exclude
Temp from the Everything index, and then the live class reports ENVIRONMENT
while the app is fine. Rules:

- Automated tests never drive foreign windows or inject system-wide input:
  no Notepad/global `keybd_event`/`SendInput`, no foreground theft, no real
  OS dialogs. The live category is Everything-indexer only; real-dialog
  steering and the classifier E/F/I walkthrough are owner E2E, never
  automated (the desktop-driving classes were deleted 2026-09-28 after they
  typed into the owner's other applications).

- Run live tests ISOLATED first (`--filter`), then the full suite; an isolated
  pass + in-suite fail = indexer timing, not an app defect — rerun in a quiet
  window before touching code. Live tests carry `[Trait("Category", "Live")]`:
  fast loop excludes them, full gate still runs everything per AGENTS.md.
  Fast unit loop (no rebuild, no live/index/dialog waits):
  `dotnet test tests\ExplorerTypeSearch.Tests\ExplorerTypeSearch.Tests.csproj -p:Platform=x64 --no-build --filter "Category!=Live"`
  Live only, isolated:
  `dotnet test tests\ExplorerTypeSearch.Tests\ExplorerTypeSearch.Tests.csproj -p:Platform=x64 --no-build --filter "Category=Live"`
  Full gate (unchanged, still required):
  `dotnet test -p:Platform=x64`
  Live Everything tests fast-fail (red ENVIRONMENT Fail, not a 60s hang) when
  Everything x64 IPC is down at test start, so a stopped engine no longer
  burns 3x60s index polls; start Everything x64 and rerun live tests.
- Before E2E: reset the fixture, wait for Everything indexing, verify the
  `ENV-*` gate; `ENVIRONMENT-*` failures are environment failures (record
  machine/index state), never app failures.
- Outstanding before production release: classifier E/F/I rerun, DPI/pixel
  matrix (100/125/150/200%), 10k-file stress, 4h+ soak, Everything-restart
  recovery, hook-latency + log-growth numbers.

Release requires:
- all P0 tests pass;
- all P1 tests pass or documented exceptions approved;
- stress tests completed;
- build reproducible;
- Everything dependency documented;
- no unexplained hangs.
