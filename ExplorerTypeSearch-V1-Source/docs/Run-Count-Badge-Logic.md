# Logic Sheet: Run count badge in Global Search

**Status:** APPROVED (17/11/2026)
<!-- Only the owner's reply "Approved" changes DRAFT above to APPROVED, with the date (DD/MM/YYYY). Any later change to
     Sections 0–6 sets it back to DRAFT until the owner approves again. Never approve on the owner's behalf. -->

**In one line:** Shows how many times each file or folder was opened from Global Search, in a small circle at the row's right end, and only on rows that have been opened at least once.

**Part of:** a single feature. It amends two lines of the Recent rules you approved (the count used to be hidden; now it is shown).

**What I checked before sending this:**
- Read the saved count in the app: every Recent entry stores the path, whether it is a folder, the run count, and the last-open time. Folder opens are recorded the same way as file opens, so folder counts are stored and the Recent sort already uses them.
- Confirmed the order and the badge read the same number, so the badge can never disagree with the list order.
- Worked all 17 examples again from scratch; the answers match.
- Ran every rule over the edge cases: 0, 1, 99, 100, 250, a missing row, Clear recent, one row's ×, the 50-path limit, a hand-edited zero, and an Explorer-only launch. No two rules disagree and every case has an answer.
- One answer marked "to revisit after you have used it": the 50-path limit, as you chose. A rarely used old item can lose its badge; if you see a file you know you ran with no badge, we move to a permanent tally.

**How to review:** start with the pictures in Section 5, then read Sections 1 to 6. Reply **"Approved"**, or tell me what to change in your own words (for example "the circle should be bigger" or "do not show it on folders"). Section 7 is a note for the AI builder; you can skip it.

---

## 0. Words used in this sheet

- **Run count:** how many times you opened that exact file or folder **from Global Search**. One number per full path, capital letters ignored. It is the same number the Recent list already keeps and sorts by.
- **Badge:** the small circle at the right end of a row that shows the run count.
- **Row:** one line in Global Search — the icon, the name, and the full path beneath it.
- **Recent list:** the list you see when you type `@recent` — files and folders you opened from Global Search, most-opened first.
- **Successful open:** Enter or a click on the row itself, the action menu's **Open**, or Enter on a bare `@alias` jump. Copy, reveal, Properties, pin, opening the settings pages, and a failed open are never opens.

## 1. What goes in

- **Who starts it, and how:** you open Global Search with your shortcut and type; or you type `@recent`; or you type an `@alias`.
- **What you enter or choose:** only the search text. There is nothing new to fill in.
- **Filled in automatically unless changed:**
  - The run count for each row, read from the saved Recent list (normally: the number already saved for that path; nothing for a path you never opened).
- **Already in the app, reused here:**
  - The Recent list's run count and its 50-path limit.
  - The same row that already draws the icon, the name, and the full path.
  - The Recent row's own × and the settings page's **Clear recent** row.
  - The existing grey and blue-grey theme colours.
  - No new saved list, no new setting, and no new log line.

## 2. The rules, and what happens in each situation

- **Rule 1 — Which rows carry it.** Every file and folder row that still exists shows the badge when its run count is 1 or more: the whole-disk **Search results**, the **Recent** list, a list alias, and the **Favourites** and **History** folders. A row with no count looks exactly as it does today: no empty circle and no reserved space.
- **Rule 2 — What one run is.** The badge shows the same count the Recent list keeps. One successful open from Global Search adds exactly one. Copy, reveal, Properties, pin, the settings pages, and a failed open never add one. Opening the same path again adds one more; the path is identified by its full text, capital letters ignored. A saved count of zero or less is read as 1, so a saved entry always shows at least 1.
- **Rule 3 — Files and folders.** Both are counted and both show the badge. A folder adds one when you open it from Global Search — Enter or click on the folder row, the menu's **Open**, or Enter on a bare `@alias` jump. Visiting a folder in Explorer, or opening it from the folder panel, does not count.
- **Rule 4 — Where it sits.** A small circle at the row's right end, vertically centred. On a Recent row, which already has its own × at the edge, the circle sits immediately to the left of the ×, with a small gap between them; the × stays at the very edge. Rows without a badge do not move.
- **Rule 5 — What the number looks like.** One to 99 shows the number itself. 100 or more shows `99+`. The circle is a fixed small size and grows or shrinks with the window like the rest of the row; it looks the same on a normal, hovered, or highlighted row. It is information only — clicking it does nothing.
- **Rule 6 — Missing rows and zero.** A row that no longer exists (`File not found`, or a dead pinned folder showing `Folder not found`) never shows a badge; it cannot be run. A badge reading 0 is never drawn, and a blank or unreadable saved list shows no badges.
- **Rule 7 — One number, one home.** The badge, the Recent order, and the Search results order all read the same saved number. Showing it never re-sorts anything and never adds a count. Clearing Recent forgets every count, so every badge disappears. A Recent row's own × forgets only that path, so that path's badge disappears everywhere. Opening a row adds its one count through the existing rule; the new number appears the next time you open Global Search.
- **Rule 8 — The 50-path limit.** The Recent list keeps the 50 highest-ranked paths. A path it forgets shows no badge; if you open it again it starts again at 1. A path you use often stays high in the list, so its badge stays.
- **Rule 9 — Nothing else changes.** Global Search only. The Explorer popup, the Open/Save dialog list, the folder panel, and every settings and management page keep today's look. There is no switch to hide the badge, no new saved key, and no path or typed word reaches the log.

**What the user sees:**
- **Normal entry:** typing `monitor exe` paints `MonitorManager.exe` with a circle **3**; the row under it, never opened from Global Search, is exactly as it is today.
- **Something left blank:** the empty box (Favourites and History only) shows circles on the rows that already have a count, and nothing on the rest.
- **Zero or an edge value:** a count of 1 shows **1**; 99 shows **99**; 100 and 250 show **99+**; a count of zero shows no circle.
- **Something goes wrong:** a file that vanished between painting and Enter shows `That file was not found.` and adds no count; a failed save keeps the count for this session (the existing Recent rule); an unreadable saved list shows no badges and the app still works.

## 3. How strict the app is

- **The app must block it** (it would make the number wrong or lose data):
  - The badge number must be the saved run count for that exact path, ignoring capital letters — never a guess, never a second count.
  - Only a successful open from Global Search adds one. Copy, reveal, Properties, pin, settings pages, and failed opens never add one.
  - A row with no count must keep today's exact layout — no empty circle, no reserved gap.
  - A missing row never shows a badge, and a badge reading 0 is never drawn.
  - Clear recent clears every badge; a Recent row's × clears only that path's badge.
  - No path, count, or typed word reaches the log.
- **The app warns, but the user may go ahead:** nothing. The badge is information only; there is nothing to warn about.
- **Users need to be aware of it** (written in the guide, not checked by the app):
  - Only opens made from Global Search count. Launching the same file from Explorer, the Start menu, the Explorer popup, or the folder panel is invisible to this number.
  - A History or Favourites folder shows its Global Search opens, not all the times you visited it in Explorer.
  - The Recent list keeps 50 paths, so a rarely used old item can lose its badge. Opening it again restarts at 1.
  - **Clear recent** wipes every count and every badge, with no confirmation and no undo.
  - The badge counts opens, not whether the app itself worked after opening; it is a convenience cue, not a usage report or a backup.

## 4. Not included this time

- Counting opens from the Explorer popup, the Open/Save dialog list, the folder panel, Explorer itself, or the Start menu.
- A permanent tally that survives the 50-path limit (a later step only if you see gaps in real use).
- The last-open time on screen.
- The badge on the Explorer popup, the dialog list, the folder panel, or any settings and management page.
- Clicking the badge, a tooltip on it, or a switch to hide it.
- Showing a full number wider than `99+`.
- Any change to the Search results or Recent sort order — both already use this number.

## 5. The feature at a glance, and its steps

**Mind map** (the whole feature on one page):

```mermaid
mindmap
  root((Run count badge))
    What goes in
      The query you type
      The saved Recent count
      No new setting
    Rules
      Circle only at 1 or more
      Same count as Recent
      Files and folders
      Right end of the row
      1 to 99, then 99+
      Missing rows show none
      One number, one home
    The app blocks
      A zero badge
      Copy or reveal adding a count
      A count that disagrees with Recent
    The app warns
      Nothing, it is information only
    You should know
      Only Global Search opens count
      Explorer visits are invisible
      Recent keeps 50, old badges can go
      Clear recent wipes every badge
    Not this time
      Explorer popup and folder panel
      A permanent tally
      Last-open time
      Clicking the badge
```

**Flowchart** (from opening the window to the painted row):

```mermaid
flowchart TD
    A(["You open Global Search and type"]) --> B["The app builds each row"]
    B --> C{"Is the row a missing file or folder?"}
    C -- "Yes" --> D["Paint today's row:<br/>File not found / Folder not found, no circle"]
    C -- "No" --> E{"Is this path in Recent<br/>with a count of 1 or more?"}
    E -- "No" --> F["Paint today's row exactly:<br/>no circle, no gap"]
    E -- "Yes" --> G{"Is the count 100 or more?"}
    G -- "Yes" --> H["Circle shows 99+"]
    G -- "No" --> I["Circle shows the count"]
    H --> J{"Is this a Recent row<br/>with its own x?"}
    I --> J
    J -- "Yes" --> K["Circle sits just left of the x;<br/>the x stays at the far edge"]
    J -- "No" --> L["Circle sits at the far right of the row"]
    K --> M(["Row painted; order, text and icons are unchanged"])
    L --> M
    D --> M
    F --> M
```

**Clearing the counts** (the only action that changes every badge):

```mermaid
flowchart TD
    S(["Global Search settings"]) --> T["Clear recent"]
    T --> U["Forget every Recent entry and its count"]
    U --> V["Every circle disappears"]
    U --> W["Recent shows: Nothing has been opened from Global Search yet."]
    U --> X["History, Favourites, aliases, exclusions and files on disk stay"]
```

## 6. Worked examples

**Setup R** — the Recent list already saved:

| Path | Kind | Run count | Last opened |
|---|---|---:|---|
| `C:\Tools\MonitorManager.exe` | file | 3 | 14/11/2026 10:05 |
| `D:\Work\GST` | folder | 2 | 13/11/2026 09:10 |
| `D:\Work\Returns` | folder | 1 | 12/11/2026 16:40 |
| `C:\Tools\publish.cmd` | file | 250 | 14/11/2026 11:00 |

The Search results for `monitor exe` contain `C:\Tools\MonitorManager.exe` (3), `C:\Docs\monitor-manager-exe-preference.md` (never opened), and `C:\Tools\TrafficMonitor.exe` (never opened from Global Search).

| # | Situation | What is saved / what happens | Rule | Answer |
|---|---|---|---|---|
| 1 | Normal file | `C:\Tools\MonitorManager.exe`, count 3 | 1, 2 | Circle **3** at the right end |
| 2 | Never run | `C:\Docs\monitor-manager-exe-preference.md`, no entry | 1, 6 | **No circle**; the row is identical to today |
| 3 | Folder | `D:\Work\GST`, count 2 | 1, 2, 3 | Circle **2**; in Recent it sits above `D:\Work\Returns` (1), because the same number orders the list |
| 4 | Count of 1 | `D:\Work\Returns`, count 1 | 1, 5 | Circle **1** |
| 5 | Count of 99 | a file, count 99 | 5 | Circle **99** |
| 6 | Count of 100 | a file, count 100 | 5 | Circle **99+** |
| 7 | Count of 250 | `C:\Tools\publish.cmd`, count 250 | 5 | Circle **99+** |
| 8 | Recent row | `MonitorManager.exe`, count 3, in Recent | 4 | Circle **3** immediately left of the ×; the × stays at the far edge |
| 9 | Copy path, reveal, or Properties | `MonitorManager.exe`, count 3 | 2 | Count stays **3**; the circle does not change |
| 10 | Failed open | a file that vanished between painting and Enter | 2, 6 | `That file was not found.`; **no count added**; the next paint shows the same circle it had |
| 11 | Dead pinned folder | `D:\Gone`, count 2 from before it vanished | 6 | `Folder not found`, **no circle** |
| 12 | Clear recent | any list | 7 | **Every circle disappears**; Recent shows `Nothing has been opened from Global Search yet.` |
| 13 | One Recent row's × | `MonitorManager.exe`, count 3; click its × in Recent | 7 | That circle disappears here and on its Search results row; every other circle stays |
| 14 | Forgotten by the 50-path limit | `old-setup.exe`, count 4, pushed out by 50 busier paths | 8 | **No circle**; opening it again starts at **1** |
| 15 | Hand-edited zero | the saved file says `"opens":0` | 2, 5 | The saved 0 is read as 1, so the circle shows **1** |
| 16 | Launched from Explorer only | `TrafficMonitor.exe`, launched 20 times from Explorer, never from Global Search | 3 | **No circle** |
| 17 | Zero must never be drawn | a row with count 0 | 6 | **No circle** — the app never paints a zero badge (the blocked case) |

---

## 7. Note for the AI builder (you can skip this)

- **Where this sheet lives:** `docs/Run-Count-Badge-Logic.md`; `CURRENT_STATE.md` carries `LANE: feature` and `LOGIC_SHEET: docs/Run-Count-Badge-Logic.md`.
- **Contract for:** `docs/Recent-Logic.md` — rule 14 and §4 change: the count is now shown by this sheet; the last-open time stays hidden. `docs/Global-Search-Files-Logic.md` §View gains the row-badge sentence. `docs/GLOSSARY.md` gains **Run count badge** under the Global Search terms. The recording, sorting, cap, Clear, and per-row × rules stay in `Recent-Logic.md`; this sheet owns only the display.
- **The tested rule:** `Services/RunCountBadge.cs` (new, sole display owner):
  - `public static bool Shows(int opens, bool exists) => exists && opens >= 1;`
  - `public static string Text(int opens) => opens >= 100 ? "99+" : opens.ToString(CultureInfo.InvariantCulture);`
  - Tested by `RunCountBadgeTests` with the Section 6 literals (1, 99, 100, 250, 0, missing row), no mocks.
- **Row data:** `GlobalSearchRow` (in `Services/GlobalSearchFilter.cs`) gains `int Opens = 0` as its last parameter, so every existing construction compiles and shows nothing. `Apply` and `ApplyList` gain an optional `Func<string, int>? runCount`; `ApplyRecent` sets `Opens` from `entry.Opens`. `GlobalSearchRecent` gains `OpensOf(string? path)` (case-insensitive, 0 when unknown) as the one count owner. `GlobalSearchController.Paint` passes `_recent.OpensOf` to both filters.
- **Row paint:** `UI/GlobalSearchWindow.BuildRow` adds the circle only when `RunCountBadge.Shows(row.Opens, row.Exists)`. A non-Recent row gets one new Auto column at the end; a Recent row gets the circle in a new column and the × moves to the last column. With no badge, no column or child is added, so today's tree is byte-identical (the existing render tests already pin the child structure).
- **Visual:** a fixed 22×22 DIP circle at 100% (scales with the window's root LayoutTransform), `CornerRadius` 11, background `PillBorder`, number in `SecondaryText`, `PillFontSize` (11) with `PillFontWeight`, centred. No new colour token unless the selected row's `SelectedBackground` shows a contrast problem in the render check.
- **Render tests:** `GlobalSearchWindowRenderTests` — a row with count 3 contains a circle with "3"; a count-0 row has no circle and the same child count as today; 100 renders "99+"; a Recent row keeps the × as its last child; a dead row has no circle; a clean row keeps no empty badge column.
- **Planned slices** (each at most 3 production files):
  1. `RunCountBadge` + `GlobalSearchRecent.OpensOf` + `RunCountBadgeTests` / `GlobalSearchRecentTests`.
  2. `GlobalSearchFilter` row count + `GlobalSearchController` wiring + `GlobalSearchFilterTests` / `GlobalSearchControllerTests`.
  3. `GlobalSearchWindow.BuildRow` circle + `GlobalSearchWindowRenderTests`.
  4. Docs, `AI_LEDGER.md` (Global Search line + one-home row), `CURRENT_STATE.md`, build, tests, publish, owner click-through.
- **Gate:** `dotnet build -p:Platform=x64 -warnaserror` → 0 warnings; `dotnet test -p:Platform=x64 --filter Category!=Live` → green; publish through `scripts\Rebuild-SwiftLocate.ps1`; the owner checks the circle on screen.
- **Owner-language check:** Sections 0–6 contain no file names, field names, or code symbols; money is not involved; dates are DD/MM/YYYY.
