# Logic Sheet: Opening a folder that is already open in Explorer

**Status:** APPROVED (17/11/2026)
<!-- Only the owner's reply "Approved" changes DRAFT above to APPROVED, with the date (DD/MM/YYYY). Any later change to
     Sections 0–6 sets it back to DRAFT until the owner approves again. Never approve on the owner's behalf. -->

**In one line:** When you open a folder from Global Search, the Explorer window already showing that exact folder comes to the front instead of a second window opening.

**Part of:** a single feature. It completes a promise already written in the Global Search spec ("Enter goes to the folder in the Explorer window I already have open; if none is open, a new Explorer window opens there").

**What I checked before sending this:**
- Opened the same folder twice with Windows' own open command: Windows made two separate windows at the same path, so the duplicate is real today.
- Read the app's existing "try the existing window first, then a new one" step: both halves are wired to "open a new window" today, and tests for both halves already exist.
- Measured reading the list of open Explorer windows on your machine: about one hundredth of a second per read (20 reads in 201 ms), so Enter will not feel slower.
- Read your own parked research on Windows 11 tabs: a background tab cannot be proven from that list, so a two-tab window is never reused.
- Worked all 12 examples again from scratch; the answers match.
- Ran every rule over the edge cases (same folder with different capitals, a trailing backslash, parent versus child, two windows, two tabs, a minimised window, an Open dialog, a folder under a mapped drive, a refused focus, both paths failing); no two rules disagree and every case has an answer.

**How to review:** start with the pictures in Section 5, then read Sections 1 to 6. Reply **"Approved"**, or tell me what to change in your own words (for example "if the window has two tabs, still bring it forward"). Section 7 is a note for the AI builder; you can skip it.

---

## 0. Words used in this sheet

- **Open folder:** an Explorer window that is showing a folder, in its own window.
- **Come to the front (focus):** that window becomes the one in front and takes the keyboard. Its folder, scroll position, selection, sort order, size, position and monitor stay exactly as they are.
- **Reuse:** bring that same window to the front instead of opening another one.
- **Same folder:** the same place on disk. Capital letters and a trailing backslash are ignored. A mapped drive, a network path, a shortcut or a junction with a different name counts as a different place.
- **Normal Explorer window:** a real File Explorer folder window — not an Open or Save dialog, not This PC, Recycle Bin or a library, not an Explorer window showing search results, and not another program's file list.
- **Single-tab window:** an Explorer window with one tab.
- **Row:** one line in Global Search — the icon, the name, and the full path beneath it.
- **Jump:** Enter or a click on a folder row, the action menu's Open, or Enter on a bare `@alias`.
- **History:** the shared list of folders you have visited. It has no count; a visit moves the folder to the top.
- **Run count:** how many times you opened that exact path from Global Search. It is the same number the Recent list keeps and the small circle shows.

## 1. What goes in

- **Who starts it, and how:** you open Global Search with your shortcut, type, and press Enter on a folder row — or click it, use the action menu's Open, or press Enter on a bare `@alias`.
- **What you enter or choose:** nothing new.
- **Filled in automatically unless changed:**
  - The list of folders open in Explorer right now, read at the moment you press Enter (normally: the folder each window is showing, whether it is a normal Explorer window, and whether that window has one tab or more).
- **Already in the app, reused here:**
  - The "try the existing window first, then a new one" step, which today has both halves pointing at the same "open a new window" action.
  - The same way of reading which folders Explorer has open (the folder panel already reads this).
  - The same folder-open action, and the same sentence when it fails.
  - The same run count and the same History visit recording.
  - The same way the app already brings a window to the front.
  - The same rule that a successful open closes Global Search.
  - No new saved list, no new setting, and no new screen.

## 2. The rules, and what happens in each situation

- **Rule 1 — Which rows it applies to.** Every folder row: Favourites, History, Search results, a Recent folder, a list alias, and a bare `@alias`. File rows are untouched.
- **Rule 2 — The four checks.** The app reuses a window only when all four are true: it is a normal Explorer folder window; it is showing exactly that folder; that window has only one tab; and it actually came to the front. If any check fails, a new Explorer window opens exactly as today.
- **Rule 3 — What coming to the front does.** It brings the window forward, restores it if it was minimised, and gives it the keyboard. It does not go to another folder, and does not change the scroll position, selection, sort order, size, position or monitor. If more than one window shows that folder, the one already in front wins; otherwise the first one that is not minimised.
- **Rule 4 — One open, one count.** A jump to an already-open folder counts exactly like a new window: one run count, and one History visit when History is on. If the focus fails and a new window opens instead, still exactly one. If both fail, no count, and `Could not open that folder.` stays on screen. Never two.
- **Rule 5 — Never worse than today.** Any doubt, refusal or error falls back to opening a new window, which is exactly today's behaviour. Global Search closes only after a successful open.
- **Rule 6 — What is not an Explorer window.** A folder open in an Open or Save dialog, This PC, Recycle Bin, a library, an Explorer window showing search results, or an Explorer running as administrator (the app cannot see that window) opens a new window. A folder reached by a different name (mapped drive, network path, shortcut or junction) is a different place and opens a new window.
- **Rule 7 — Reveal stays as it is.** Ctrl+Enter and the action menu's **Open containing folder** still open a new window with the item selected.
- **Rule 8 — No switch and nothing new saved.** There is no setting for this; the fallback is today's behaviour. The list of open windows is read at that moment and never saved, and no folder path is written to the log.

**What the user sees:**
- **Normal entry:** you press Enter on `D:\Work\GST` while a window is already showing it; that window comes to the front, Global Search closes, and the folder's run count goes up by one.
- **Something left blank:** the empty box and the existing lists behave exactly as today; nothing is opened until you press Enter.
- **A zero or an edge value:** a minimised window is restored and brought forward; a window on another monitor is brought forward but not moved; a folder that is only the other tab of a two-tab window opens a new window; the same folder open in two windows brings the one already in front.
- **Something goes wrong:** if Windows refuses to bring the window forward, a new window opens as today; if that also fails, `Could not open that folder.` stays and no count is added.

## 3. How strict the app is

- **The app must block it** (it would show the wrong folder or lose data):
  - Never bring forward a window that is not showing exactly that folder.
  - Never bring forward a window with two or more tabs.
  - Never navigate, resize, move, re-sort or re-select in the existing window.
  - Never add two counts for one jump.
  - Never lose the folder when the focus is refused: a new window still opens.
- **The app warns, but the user may go ahead:** nothing. This is a convenience, not a warning.
- **Users need to be aware of it** (written in the app's notes, not checked by the app):
  - A two-tab Explorer window is not reused; a new window opens. Windows does not reliably say which tab is in front, so this waits for the parked tab research.
  - An Explorer running as administrator, and a folder reached by a mapped drive, network path, shortcut or junction with a different name, opens a new window.
  - A window on another virtual desktop should come forward with you; if Windows only flashes its taskbar button, that is Windows, not the app.
  - Ctrl+Enter and **Open containing folder** still open a new window.
  - This applies to Global Search only. The Explorer popup, the Open/Save dialog list and the folder panel are unchanged.

## 4. Not included this time

- **Navigating one existing Explorer window to a different folder.** That is the bigger version: it loses whatever that window was showing and picks a window you did not choose. Skipped as unreliable.
- **Reusing a two-tab window.** The parked tab research must prove which tab is in front first.
- **Reveal and Open containing folder.** Rule 7 keeps today's behaviour.
- **An on/off switch.**
- **The Explorer popup, the Open/Save dialog list, the folder panel, and every file row.**

## 5. The feature at a glance, and its steps

**Mind map** (the whole feature on one page: what goes in, the rules, what is blocked or left to you, and what is not included):

```mermaid
mindmap
  root((Open a folder from Global Search))
    What goes in
      A folder row, the menu Open, or a bare alias
      The list of open Explorer windows, read then
    Rules
      Only a normal Explorer window
      Only exactly that folder
      Only a single-tab window
      Only if it really came to the front
      One run count and one History visit
    The app blocks
      Bringing forward the wrong folder
      Focusing a two-tab window
      Changing the existing window
      Counting twice
      Losing the folder when focus is refused
    Users should know
      Two-tab windows open a new window
      Admin Explorer and other names open a new window
      Reveal still opens a new window
    Not this time
      Navigating an existing window to another folder
      Reusing a two-tab window
      A switch
```

**Flowchart** (from pressing Enter to the result, with the app's yes/no checks):

```mermaid
flowchart TD
    Start(["You press Enter on a folder row"]) --> Q1{"Is that exact folder showing in a normal, single-tab Explorer window?"}
    Q1 -- "No" --> New["Open a new Explorer window (today's behaviour)"]
    Q1 -- "Yes" --> Front["Bring that window to the front; restore it if minimised"]
    Front --> Q2{"Did it come to the front?"}
    Q2 -- "No" --> New
    Q2 -- "Yes" --> Count["Close Global Search; add one run count and one History visit when History is on"]
    New --> Q3{"Did the new window open?"}
    Q3 -- "No" --> Fail["Stays open and shows: Could not open that folder."]
    Q3 -- "Yes" --> Count
```

## 6. Worked examples

| # | Situation | What is open | Rule that applies | Answer |
|---|---|---|---|---|
| 1 | The exact folder is open | One normal window showing `D:\Work\GST`; you open `D:\Work\GST` | Rules 2 and 3 | **That window comes to the front; Global Search closes; run count 1 more** |
| 2 | Same folder, different capitals and a trailing backslash | A window showing `d:\work\gst`; you open `D:\Work\GST\` | Rule 2, same folder | **That window comes to the front; run count 1 more** |
| 3 | The parent folder is open, the child is opened | A window showing `D:\Work`; you open `D:\Work\GST` | Rule 2, not the same folder | **A new window opens at `D:\Work\GST`; the `D:\Work` window is untouched** |
| 4 | The same folder is open in two windows | One window in front, one minimised | Rule 3, which window | **The front window comes forward; run count 1 more** |
| 5 | The folder is the visible tab of a two-tab window | Both tabs in one Explorer window | Rule 2, one tab only | **A new window opens; run count 1 more** |
| 6 | The folder is the other tab of a two-tab window | The window shows `D:\Work`; `D:\Work\GST` is its other tab; you open `D:\Work\GST` | Rule 2, the tab cannot be proven | **A new window opens at `D:\Work\GST`; run count 1 more** |
| 7 | Only an Open dialog is at that folder | An Open dialog at `D:\Work\GST`; no Explorer window | Rule 6, not an Explorer window | **A new window opens at `D:\Work\GST`; run count 1 more** |
| 8 | Windows refuses to bring the window forward | A matching window that does not come to the front | Rule 2, the fourth check | **A new window opens; run count 1 more** |
| 9 | Both paths fail | A matching window refuses, and the new window also fails | Rule 4 | **Stays open and shows `Could not open that folder.`; no count** |
| 10 | The same place under another name | A window showing `Z:\GST` (mapped drive); you open `\\server\share\GST` | Rule 6, a different name | **A new window opens; the `Z:` window is untouched** |
| 11 | The only matching window is minimised | One window, minimised | Rule 3 | **Restored and brought forward; run count 1 more** |
| 12 | Ctrl+Enter on a file whose folder is open | The file's folder is open in a window | Rule 7, reveal unchanged | **A new window opens with the file selected** |

---

## 7. Note for the AI builder (you can skip this)

- **Where this sheet lives:** `docs/Open-Folder-Focus-Logic.md`. Set `CURRENT_STATE.md` to `LANE: feature` and `LOGIC_SHEET: docs/Open-Folder-Focus-Logic.md` before writing code.
- **The tested function:** `Services/FolderWindowFocus.cs` — one pure entry point (e.g. `Choose(target, candidates)`) plus `SameFolder`. A candidate is a plain record: window handle, folder path, is a real Explorer frame, tab count, row count for that window, has a "more tabs" title, is minimised, is visible. Tested by `tests/ExplorerTypeSearch.Tests/FolderWindowFocusTests.cs` with the Section 6 rows as literal answers. No COM and no Win32 in the pure half.
- **Existing code to reuse:**
  - `Services/ShellWindowLocator.cs` — the one owner of `Shell.Application` → `Windows()` enumeration. Add `TryFindFolderWindow(path)` there; reuse `Warmup()` when Global Search opens.
  - `ExplorerContextService.FileUrlToPath` — the one `LocationURL` → path conversion.
  - `Interop/NativeMethods.cs` — `GetClassName`, `EnumChildWindows`, `GetWindowText`, `IsWindowVisible`, `IsIconic`, `IsWindow`, `SetForegroundWindow`, `SwitchToThisWindow`.
  - `GlobalSearchController` already has the `_navigateExisting` → `_openNewWindow` seam, records History and Recent only on success, and closes through `CloseAfterOpening`. Do not duplicate any of that.
  - `GlobalSearchControllerTests` already has `Navigated` / `OpenedNew` fakes and asserts History on the navigate path — extend, do not rewrite.
- **Exact wiring:** in the `AppController` composition root,
  - `navigateExisting: path => SafeFocusExistingFolder(path)` (new; true only when the window actually came forward),
  - `openNewWindow: path => SafeOpenFolder(path)` (unchanged).
- **Focus primitive:** `SetForegroundWindow`; if the target is not foreground, `SwitchToThisWindow(hwnd, true)`; poll `GetForegroundWindow` for up to about 120 ms; return true only when it is the target. Restore a minimised window first. Never use `AttachThreadInput` unless a measured case needs it.
- **Eligibility (all four):**
  1. `GetClassName(hwnd) == "CabinetWClass"` and `IsWindowVisible(hwnd)`.
  2. `FileUrlToPath(LocationURL)` equals the target after `Path.GetFullPath`, `Path.TrimEndingDirectorySeparator` and `OrdinalIgnoreCase` comparison.
  3. Exactly one `Shell.Windows` row for that window handle, at most one `ShellTabWindowClass` descendant, and the existing more-tabs title check says no (expose it from `ShellWindowLocator` rather than copying the regex).
  4. Forced to the foreground and verified.
- **Which window:** the foreground match first, then the first non-minimised one in enumeration order. Never move or resize.
- **Performance:** measured 10.1 ms per full enumeration on this machine. Call it on the dispatcher like the existing `TryNavigateExistingWindow` (Enter already blocks on the same Shell COM). Pre-warm `ShellWindowLocator.Warmup()` off-thread when Global Search opens so the first read is not cold. Revisit if a measured run exceeds about 100 ms.
- **Never:** rewrite `TryNavigateExistingWindow` (Explorer popup), `SafeRevealInExplorer`, `ExplorerFolderSource`, the file-open path, or the counting rules. Do not log a path; at most one outcome word (`focus` / `new` / `failed`).
- **Docs to amend on approval:** `docs/Global-Search-Spec.md` hard rule 4 ("navigation only (`TryNavigateExistingWindow`, else a new Explorer window)") becomes "bring the window already showing that folder to the front, otherwise open a new one"; `docs/Recent-Logic.md` rule 3 gains one sentence that a jump to an already-open folder counts once; `AI_LEDGER.md` Global Search bullet and its one-home row; `docs/GLOSSARY.md` **Open folder focus**; one sentence in the Features card; `CURRENT_STATE.md`.
- **Planned slices** (each at most 3 production files, in this project's own folders):
  1. Pure rule and its tests.
  2. Window read and focus adapter, plus one live probe on the owner's machine.
  3. Composition wiring, one controller test for the single count, docs; then `dotnet build -p:Platform=x64 -warnaserror` and `dotnet test -p:Platform=x64`.
- **Owner-language check:** Sections 0–6 contain no file names, code, field names or symbols such as `<` or `==`; paths are shown as plain examples.
