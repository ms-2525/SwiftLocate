# Feature: Recent — typing `@recent` shows what you opened from Global Search

**Product mode:** Desktop search (Mode D — office workflow utility)
**Status:** SHIPPED 2026-11-14 — built against this sheet, pinned by `RecentWalkthroughTests` + `GlobalSearchRecentTests`, owner live-check passed.
**Captured:** 2026-11-14 from the owner request: “when i type @recent then it should show the files and folders i have opened via the global search and then i can type to narrow things too.. and the recent list is sorted via the run count and then by the last open”
**Owner refinements (2026-11-14):** the new list is called **Recent**; the existing shared list is called **History** in both Global Search and the folder panel. Global Search settings gets **Clear recent**, which clears only Recent — History, Favourites, aliases, and exclusions stay.
**Next step (2026-11-14, done 2026-11-14):** built in the same cycle; this sheet is the frozen contract.
**Contract for:** `docs/Global-Search-Spec.md`, `docs/Global-Search-Files-Logic.md`, `docs/Folder-Aliases-Logic.md`, `docs/Snippets-Logic.md`, `docs/Excluded-Paths-Logic.md`, `docs/GLOSSARY.md`. This file adds the `@recent` scope on top. Nothing in those contracts changes except the reserved word, the `History` label, and the new list.

> Markmap: open this file directly in the Markmap extension or browser. The headings and bullets below are the mindmap.

## 0. Settled domain terms (synced to `docs/GLOSSARY.md`)

- **Recent item:** a file or folder successfully opened from Global Search — Enter/click on a row, the action menu's **Open**, or Enter on a bare `@alias` jump. It is remembered with an open count and a last-open time.
- **`@recent` scope:** typed as the first word of the Global Search box, it shows only Recent. Highest open count first; equal counts, most recently opened first. Words typed after it narrow that list, and no whole-disk search runs.
- **Open count (the owner's “run count”):** how many times one path has been opened from Global Search. Each successful open adds exactly one; it never decreases except when the entry is evicted from the capped list or cleared from settings.
- **History and Recent are different lists:** History is the existing shared folder list (the Open/Save folder panel already uses this name) — folder-only, fed by Explorer visits and both surfaces, no count, cap 20. Recent is the new `@recent` list — files and folders opened from Global Search, count-ranked, cap 50. The two lists are separate; clearing one never clears the other.
- **Clear recent:** the settings action that forgets every Recent entry and its count. History, Favourites, aliases, exclusions, and files on disk are untouched.

## 1. Inputs & triggers

- **Who / what triggers this:** the owner types in the Global Search box; the owner opens a file or folder from Global Search.
- **Required input in the box:** `@recent` as the **first word** (any case; a leading space is ignored).
- **Optional inputs in the box:**
  - Any words after `@recent` → narrow the remembered list.
  - The current shared keyword pair (factory defaults `folder:` / `file:`) → keep folders only / keep files only.
  - A `~` anywhere → accepted and ignored; Recent already matches the full path.
- **Data that feeds the list:** every successful open from Global Search, whether the row came from Favourites, the History section, Search results, or a bare `@alias` jump.
- **Defaults:** the list starts empty. It is not seeded from the History list, because that list does not record where each visit came from and contains Explorer visits. On upgrade, `@recent` therefore says nothing has been opened yet.
- **Switches:** the Global Search master switch governs the whole component (OFF = no window and no recording; the saved list stays). The shared History switch (`globalSearch.showHistory`) does **not** hide the `@recent` list; it is a different list. The Open/Save folder panel always shows History while the panel feature is ON (owner decision 2026-11-14).
- **Clear trigger:** the owner opens Global Search settings and clicks **Clear recent** (rule 15).

## 2. Core business rules & 4-path data flow

### 2.1 Rules

1. **First word only.** `@recent` starts the mode only as the first word. `gst @recent` is an ordinary search that includes the word `@recent`. `@recent~` is **not** the mode (the `~` belongs to the existing alias/path grammar); type exactly `@recent`. Deleting the token returns the box to today's ordinary search and Favourites and History come back.
2. **The mode is a closed list, not a search.** While `@recent` is active, Favourites and History are hidden, and **no whole-disk query is sent**. Any in-flight whole-disk answer for the previous text is cancelled, so a Search results section can never appear in the mode. The list works with Everything stopped.
3. **What counts as an open.** Count one open for each **successful** action that opens the row itself:
   - Enter/click on a file row (default Windows app).
   - Enter/click on a folder row (Explorer).
   - The action menu's **Open** on either kind.
   - Enter on a bare `@alias` jump (that folder).
   - A jump to a folder that is already showing in a normal single-tab Explorer window and is brought to the front instead of opening a duplicate (`docs/Open-Folder-Focus-Logic.md`).
   **Never count:** Copy path / Copy quoted path / Copy name, Ctrl+Enter or **Open containing folder** (a reveal), Properties, Pin/Unpin, opening the settings or management pages, or a failed open (path missing, Explorer refused, default app refused).
4. **Count and time update.** Each counted open adds exactly 1 to that path's open count and sets its last-open time to that moment. A path is identified by its full path, ignoring case (`C:\Work\GST` and `c:\work\gst` are one entry); the first spelling stored is kept for display. One open action = one count, even if the launched app opens several windows.
5. **Order is fixed.** Highest open count first. Equal counts: most recently opened first. Still equal (the same stored moment): full path A→Z, ignoring case, so the order never flickers. Typing a filter never changes the order of the rows that remain.
6. **Typing narrows; it never adds rows.** Every word after `@recent` must appear (case-insensitive contains) somewhere in the item's **full path**; Recent and My lists match per word, whereas Favourites/History match the whole typed query as one phrase against the path (`GlobalSearchFilter`). The current `folder:` keyword keeps folders only; the current `file:` keyword keeps files only; both together keep nothing and show the existing `Use folder: or file:, not both.` sentence. `@recent ~gst` is the same as `@recent gst` (the marker is ignored). A `@recent`-only box shows the whole live list immediately — no disk-query wait.
7. **Missing paths are hidden, not deleted.** A remembered path that no longer exists is left out of the list (same rule as History, owner decision 2026-11-14). Its count and last-open stay saved until the cap evicts it, so it reappears if the drive or folder returns. An existence-check error keeps the row (a throw is not proof of absence). Opening a path that vanishes between painting and Enter uses the existing `That file was not found.` / `That folder was not found.` sentence and adds no count.
8. **Look and feel.** The mode's whole typed query is drawn green (`EngineStatusRunning`), the same “scope is live” signal as an alias. Rows look like every other Global Search row: name on top, full path beneath, the amber folder glyph for folders and the real Windows type icon for files. Each row carries its own × (`Remove from recent`) that forgets only that path and saves at once; the click never opens the row. The one section header is `Recent · N`, or `Recent · N of M` while a word filter is active, where M counts only the live (existing) remembered items. No section header appears when there are no rows.
9. **Empty sentences (exact).**
   - `@recent` with an empty stored list: `Nothing has been opened from Global Search yet.`
   - `@recent` with stored items that all point at missing paths: `No recent items are available.`
   - A filter with words and no match: `No recent items match “<words>”.`
   - A keyword-only filter (`file:` / `folder:`) with no match: `No recent items match this filter.`
10. **The reserved word.** `recent` is reserved, ignoring case.
    - The Aliases page refuses to add it: `That word is the built-in @recent command — pick a different alias.`
    - A snippet trigger shaped `@recent` or `@recent~` is refused: `That trigger is the built-in @recent command — pick a different trigger.`
    - Only the exact word is reserved; `@recent2` and `@recently` stay ordinary aliases.
    - An alias named `recent` already saved in an older file is never deleted. The exact token `@recent` always means the built-in list, and the Aliases page still lists the old alias so the owner can remove it with ×. `@recent~` is not the built-in (rule 1), so that older alias would still scope on the `~` form until removed. A snippet `@recent` already saved in a hand-edited file still works in other apps; the built-in only governs the Global Search box.
11. **The list survives switches.** Turning the Global Search master switch OFF stops recording (it also stops opening), but the saved list stays. Turning it back ON shows the same list. The list is never cleared by a switch.
12. **Cap and eviction.** The list keeps **50** entries (recommended default; say 20 or 100 before approval to change it). Every new open always enters the list. When the list is full, the lowest-ranked old entry is forgotten — lowest open count, then oldest last-open, then path Z→A — so a just-opened item is never dropped in the same moment. Opening an existing path never adds a duplicate and never exceeds the cap.
13. **Persistence.** One root `globalSearchRecent` array in `settings.json`; an empty list writes no key, so an untouched file stays byte-identical. An unreadable list starts empty; a failed save keeps the list for this session. Nothing about this feature is logged — no path, no count, no typed text.
14. **Nothing else changes.** The shared History list, Favourites, aliases, exclusions, the Explorer popup, the Open/Save dialog search, and the folder panel keep today's behaviour. Exclusions do **not** filter either recent list, exactly like Favourites: those are curated lists, not search hits. The open count is shown as the small circle described in `docs/Run-Count-Badge-Logic.md` on every row that has one; the last-open time is never shown.
15. **Clear recent (settings).** Global Search settings has a group **Recent** and a row **Clear recent** with a **Clear** button. It forgets every Recent entry and its open count and last-open time. It never touches History, Favourites, aliases, exclusions, the folder panel, or any file or folder on disk. With items saved the row reads `Forget the files and folders remembered by @recent. History stays.`; with nothing saved it reads `Nothing is remembered by @recent. History stays.` and the button is disabled. One click clears immediately, with no confirmation and no undo; it saves through the one funnel. If the save fails, the list is empty for this session and the old saved list returns after a restart. It works while Global Search is OFF. After clearing, `@recent` shows `Nothing has been opened from Global Search yet.` Nothing is logged.
16. **Usage also ranks the Search results (owner decision 2026-11-15, amended the same day).** In ordinary mode the Search results list is ordered in two bands, and this list's order breaks the ties inside each: **(1) name matches** — the ones the owner has opened first, in this list's order (count → newest → path), then the ones he has never opened in the normal relevance order; **(2) path-only rows** — again the opened ones first in this list's order, then the rest (phrase → same order → any order → nearest the row's name → alphabetical). The band itself never flips: a row that matches only through its folder path stays below every row whose own name matches (owner confirmed this order the same day, and confirmed on 2026-11-15 that the path band must lead with "opened the most, then most recently opened, then the other sorting"). Why it changed: Everything's answer is alphabetical and truncated, so the owner's own `publish.cmd` sat under hundreds of identically named `publish` folders he had never opened and never appeared at all. A used path is also **always put in the candidate pool** (`EverythingGlobalSearchSource.AddKnownPaths`) for the same reason — the alphabetical window is finite, and an opened path must not depend on it. A path is compared ignoring case; a used **file** path never boosts a different folder that happens to contain it. This is a ranking signal; since the run-count badge (`docs/Run-Count-Badge-Logic.md`) the count itself is also shown on a row, but the last-open time and no ranking word are ever shown, and nothing is logged. Only the Search results section uses it: Favourites, History, and the `@recent` list keep their own order. Implementation: `SearchResultRanker.Shape(… usageRank)` built by `EverythingGlobalSearchSource`, so the filter never re-orders a ranked list; `PathBand_MostOpenedFirst_ThenNewestOpen_ThenTheRest` pins the order below the names.

17. **The Explorer popup never uses usage ranking (owner decision 2026-11-25).** Every popup surface — the Explorer type-to-search popup, the Open/Save dialog search, the file-picker search, and the subfolder (deeper) block — ranks by match quality only and passes `usageRank: null` (`EverythingSearchService.QueryCandidatesAsync` → `ShapeParsed`, `SearchOrchestrator.ShapeForMode`/`ShapeFromFanOut`, `SubfolderRanker.Shape`). A file opened a hundred times from Global Search does **not** rise in the popup: the popup answers "what in this folder best matches what I typed", not "what do I use most". The count is still *displayed* where a row carries one (`docs/Run-Count-Badge-Logic.md`), and the badge never re-sorts. This difference from rule 16 is deliberate, not a defect — do not "fix" it by threading the Recent list into the popup.

### 2.2 4-Path shadow data check

- **Path 1 — normal:** `@recent` immediately shows the live remembered files and folders, count-first then newest-first; typing `gst` narrows it in place; Enter opens a row, adds one count, saves, and closes Global Search.
- **Path 2 — blank / missing:** the empty box is today's Global Search, unchanged. `@recent` with no stored items shows `Nothing has been opened from Global Search yet.` A blank path is never stored; recording ignores empty text.
- **Path 3 — zero / boundary:** one item; equal counts; equal last-open times (path A→Z breaks the tie); a drive-root folder (`C:\`); a path with spaces or quotes; a keyword-only filter with no matching kind; exactly 50 items and one new open (new item enters, lowest-ranked old entry leaves); Clear with four items → the Recent list is empty and History keeps its own entries; Clear with zero items → the row reads `Nothing is remembered by @recent. History stays.` and the button is disabled; a file and folder with the same name in different folders (separate entries).
- **Path 4 — upstream / error:** a remembered path deleted or a drive disconnected → row hidden, count kept; Explorer refuses to open a folder → existing `Could not open that folder.`, no count; the default app refuses a file → existing `Could not open that file.`, no count; Everything stopped → the list still works; a failed settings save → the in-memory list remains for the session; a failed settings save after Clear → the Recent list is empty for this session, the old saved list returns after a restart; a double-click/Enter race → the window closes after the first successful open, so one count.

## 3. Materiality filter (enforce vs. warn vs. owner responsibility)

- **Bucket 1 — Hard enforce (code + tests):**
  - Only a successful open of the row itself adds a count; copy, reveal, properties, pin, settings pages, and failed opens never add one.
  - One path = one entry, ignoring case; the first spelling is kept.
  - Order is exactly: open count descending → last-open descending → full path A→Z ignoring case.
  - `@recent` is read only from the first word and never sends a whole-disk query.
  - The shared Favourites, History, alias, exclusion, popup, dialog, and folder-panel behaviour is untouched.
  - A missing remembered path is hidden but keeps its count; an existence-check exception keeps the row.
  - `recent` is refused as a new alias and as an `@recent`-shaped snippet trigger.
  - The list is capped at 50 and a new open always enters.
  - The shared list's header is `History`; the new list's header is `Recent` — one name each.
  - Clear recent empties only the Recent store; History, Favourites, aliases, exclusions, and disk files are untouched. The button is disabled when Recent is empty and saves immediately when pressed.
  - An empty list writes no `globalSearchRecent` key; the settings file stays byte-identical when untouched.
  - No path, count, or typed word reaches the log.
- **Bucket 2 — Soft warning (plain sentence, owner can carry on):**
  - `Nothing has been opened from Global Search yet.`
  - `No recent items are available.`
  - `No recent items match “gst”.`
  - `No recent items match this filter.`
  - Settings row with items: `Forget the files and folders remembered by @recent. History stays.`
  - Settings row when empty: `Nothing is remembered by @recent. History stays.`
  - `That word is the built-in @recent command — pick a different alias.`
  - `That trigger is the built-in @recent command — pick a different trigger.`
  - Existing open failures: `That file was not found.`, `That folder was not found.`, `Could not open that file.`, `Could not open that folder.`
  - Existing keyword refusal: `Use folder: or file:, not both.`
- **Bucket 3 — Owner responsibility (guide only, no code):**
  - Deciding which rows to open; the list only remembers what was actually opened from Global Search.
  - Remembering `@recent` must be the first word.
  - Knowing the count and last-open time are not displayed; they only decide the order.
  - Knowing the list starts empty after this feature is installed (old History is not copied).
  - Knowing a deleted item's count is kept in case the path returns, and the cap can forget an old item.
  - Choosing a different cap (20 / 50 / 100) before approval; the app does not offer a cap setting.
  - Knowing Clear has no undo and no confirmation dialog; it is a convenience list, not a backup.
  - History is cleared only by its own rules, never by Clear recent.
  - Not treating either list as a backup or a full history.

## 4. Out of scope (not built in this task)

- Showing the last-open time on a row or in the header (the open count itself is shown by `docs/Run-Count-Badge-Logic.md`).
- Searching the whole disk from inside `@recent`, or mixing Recent with Search results.
- Applying Favourites, aliases, exclusions, or the shared History switches to this list.
- Seeding the list from the History list or from Explorer visits.
- Clearing History from this row; that is the shared history and is never touched here.
- A confirmation dialog for Clear (one click, no undo).
- `@recent` in the Explorer popup, the Open/Save dialog search, or the folder panel.
- More than one `@recent` token, or `@recent` after another word.
- A different sort order, per-item pin/pause, import/export, or a settings switch for the cap.
- Editing a stored spelling or merging two paths that differ only by case.

---

## 5. Mindmap view (Markmap)

- Recent (`@recent`)
  - Inputs
    - First word `@recent`, any case
    - Words after it narrow the list
    - Current `folder:` / `file:` keywords
    - `~` accepted and ignored
  - Core rules
    - Files and folders
    - Only successful opens from Global Search
    - Count descending, then last-open descending, then path A→Z
    - Local and instant; no whole-disk query; Everything may be stopped
    - Green scope; Favourites and History hidden
    - Missing paths hidden, counts kept
    - 50 entries; a new open always enters
    - Clear recent in settings; only Recent is cleared
    - `recent` is reserved for aliases and `@recent`-shaped snippet triggers
  - 4 paths
    - Normal: list → type to narrow → open → count +1 → close
    - Blank: empty box unchanged; empty list sentence
    - Boundary: ties, one item, drive root, 50 + 1, keyword-only
    - Error: missing path, failed open, save failure, Everything stopped
  - Materiality
    - Bucket 1: record, order, cap, first word, no disk, reserved, privacy
    - Bucket 2: plain sentences
    - Bucket 3: owner choices
  - Out of scope
    - Counts on screen
    - Disk search inside the list
    - Seeding from History
    - Remove one item; clearing History

## 6. Power Automate-style workflow

```mermaid
flowchart TD
    A(["Owner types in the Global Search box"]) --> B{"First word exactly @recent (any case)?"}
    B -- "No" --> C["Today's Global Search:<br/>Favourites, History, whole-disk results"]
    B -- "Yes" --> D["Recent mode:<br/>box turns green, Favourites and History hidden,<br/>in-flight disk query cancelled, no disk query sent"]
    D --> E{"Any remembered Recent items?"}
    E -- "No" --> F["Card: Nothing has been opened<br/>from Global Search yet."]
    E -- "Yes" --> G["Hide missing paths<br/>Sort: open count high to low,<br/>then newest last open, then path A to Z"]
    G --> H{"Words after @recent, or folder:/file:?"}
    H -- "Yes" --> I["Keep rows whose full path contains<br/>every word; keep only the chosen kind"]
    H -- "No" --> J["Show the whole live list"]
    I --> K{"A row is opened?"}
    J --> K
    K -- "No" --> L["Owner keeps typing or closes"]
    K -- "Yes" --> M{"Open succeeded?"}
    M -- "No" --> N["Existing sentence<br/>That file / folder was not found.<br/>No count added"]
    M -- "Yes" --> O["Open count +1<br/>last open = now<br/>save the list<br/>close Global Search"]
```

Clearing Recent from settings:

```mermaid
flowchart TD
    S(["Global Search settings page"]) --> T["Recent group"]
    T --> U{"Any Recent items saved?"}
    U -- "No" --> V["Row: Nothing is remembered by @recent.<br/>History stays.<br/>Clear button disabled"]
    U -- "Yes" --> W["Row: Forget the files and folders<br/>remembered by @recent.<br/>History stays.<br/>Clear button enabled"]
    W --> X{"Owner clicks Clear?"}
    X -- "No" --> Y["No change"]
    X -- "Yes" --> Z["Empty the Recent list<br/>save immediately<br/>Clear button disables"]
    Z --> AA["@recent now shows<br/>Nothing has been opened<br/>from Global Search yet."]
    Z --> AB["History, Favourites, aliases,<br/>exclusions, and files on disk untouched"]
```

## 7. Concrete walkthrough table (non-tautological; copy these literals into tests)

**Setup S** — four remembered items:

| Path | Kind | Open count | Last opened |
| :--- | :--- | ---: | :--- |
| `C:\Work\GST\Notice.pdf` | file | 3 | 14/11/2026 10:05 |
| `D:\OneDrive\GST` | folder | 3 | 14/11/2026 09:10 |
| `C:\Work\GST` | folder | 2 | 14/11/2026 08:00 |
| `C:\Work\Returns` | folder | 1 | 14/11/2026 11:00 |

| # | Start state | Owner action | Expected screen (exact) | Rule | Bucket |
| :--- | :--- | :--- | :--- | :--- | :--- |
| 1 | No stored items | Type `@recent` | Green query; no section header; card `Nothing has been opened from Global Search yet.` | 2, 9 | 1 |
| 2 | Setup S | Type `@recent` | Header `Recent · 4`; rows in this order: `C:\Work\GST\Notice.pdf` (3, 10:05), `D:\OneDrive\GST` (3, 09:10), `C:\Work\GST` (2, 08:00), `C:\Work\Returns` (1, 11:00) | 5 | 1 |
| 3 | Setup S | Type `@recent gst` | Header `Recent · 3 of 4`; rows: `C:\Work\GST\Notice.pdf`, `D:\OneDrive\GST`, `C:\Work\GST`; `C:\Work\Returns` is gone | 6 | 1 |
| 4 | Setup S | Type `@recent file:` | Header `Recent · 1 of 4`; only `C:\Work\GST\Notice.pdf` | 6 | 1 |
| 5 | Setup S | Type `@recent folder:` | Header `Recent · 3 of 4`; rows: `D:\OneDrive\GST`, `C:\Work\GST`, `C:\Work\Returns` | 6 | 1 |
| 6 | Setup S | Type `@recent xyz` | No header; card `No recent items match “xyz”.` | 9 | 2 |
| 7 | Setup S | Open `C:\Work\Returns` from Search results at 14/11/2026 12:00 (success), then type `@recent` | New order: `C:\Work\GST\Notice.pdf` (3, 10:05), `D:\OneDrive\GST` (3, 09:10), `C:\Work\Returns` (2, 12:00), `C:\Work\GST` (2, 08:00) | 3, 4, 5 | 1 |
| 8 | Setup S | Copy the path of `C:\Work\GST`, then type `@recent` | Order and counts unchanged from Setup S | 3 | 1 |
| 9 | Setup S | Ctrl+Enter (reveal) on `C:\Work\GST\Notice.pdf`, then type `@recent` | Order and counts unchanged from Setup S | 3 | 1 |
| 10 | Setup S with `D:\OneDrive\GST` deleted from disk | Type `@recent` | Header `Recent · 3`; rows: `C:\Work\GST\Notice.pdf`, `C:\Work\GST`, `C:\Work\Returns`; the deleted path keeps its count 3 in the saved list | 7 | 1 |
| 11 | Setup S with `D:\OneDrive\GST` deleted, then type `@recent gst` | — | Header `Recent · 2 of 3`; rows: `C:\Work\GST\Notice.pdf`, `C:\Work\GST` | 7, 8 | 1 |
| 12 | 50 saved items: 49 have counts 2–10; `F:\Old` has count 1, last opened 01/01/2026 09:00 | Open `E:\New\File.txt` once at 14/11/2026 13:00, then type `@recent` | Still 50 rows; `E:\New\File.txt` is present with count 1 (last row); `F:\Old` is forgotten | 12 | 1 |
| 13 | Setup S; Everything is stopped | Type `@recent` | The same four rows as row 2; no `Whole-disk search needs Everything x64 running.` sentence | 2 | 1 |
| 14 | Setup S | Type `gst @recent` | Ordinary search; no Recent section; Favourites and History stay visible | 1 | 1 |
| 15 | Setup S | Type `@recent~` | Ordinary search; no Recent section | 1 | 1 |
| 16 | Aliases page open, folder `D:\OneDrive` exists | Add alias `recent` + `D:\OneDrive` | Error `That word is the built-in @recent command — pick a different alias.`; no alias row is added | 10 | 2 |
| 17 | Snippets page open | Add trigger `@recent` with any expansion | Error `That trigger is the built-in @recent command — pick a different trigger.`; no snippet row is added | 10 | 2 |
| 18 | Setup S; the settings file cannot be written | Open `C:\Work\Returns` successfully, then type `@recent` | The list shows the new count 2 and last-open 14/11/2026 12:00 for this session; the old saved list returns after a restart | 13 | 1 |
| 19 | History contains `E:\Visited`; Recent is empty | Clear the box (empty query) | Header `History · 1`; no Recent section; `E:\Visited` is the only row | 8 | 1 |
| 20 | Setup S; History contains `E:\Visited` | Settings page → Clear recent | Recent is empty; the row reads `Nothing is remembered by @recent. History stays.` and Clear is disabled; `@recent` shows `Nothing has been opened from Global Search yet.`; History still shows `E:\Visited`; Favourites unchanged | 15 | 1 |
| 21 | Recent is empty; History contains `E:\Visited` | Settings page → try Clear recent | Row reads `Nothing is remembered by @recent. History stays.`; Clear is disabled; clicking does nothing; History is untouched | 15 | 1 |
| 22 | Setup S; Global Search OFF | Settings page → Clear recent → turn Global Search ON → type `@recent` | Recent is empty; card `Nothing has been opened from Global Search yet.`; History keeps its own entries | 15 | 1 |
| 23 | Setup S; the settings file cannot be written | Settings page → Clear recent → type `@recent` | Recent is empty for this session; after a restart the old Setup S list returns | 15 | 1 |

---

## 8. Internal AI handoff contract (owner can ignore)

**Repo conventions override the template's TypeScript paths.** This is a C#/.NET 10 WPF repo; pure rules live in `src/ExplorerTypeSearch/Services/` and xUnit tests in `tests/ExplorerTypeSearch.Tests/`. One concept = one owner file (`AI_LEDGER.md` §4).

### 8.1 Pure seams

- **The list — `Services/GlobalSearchRecent.cs` (new, sole owner):**
  - `public sealed record RecentItem(string Path, bool IsFolder, int Opens, long LastOpenedMs)`.
  - `public sealed class GlobalSearchRecent` with `MaxEntries = 50`; `Record(string path, bool isFolder, long nowUnixMs)`, sorted `Entries` snapshot, `Count` (for the settings row), `Clear()`, `Remove(path)` (one row's ×, ignoring case; false for blank/unknown), `ToSaved()`, static `Read(JsonElement)` / `MergeSavedJson(string, IEnumerable<RecentItem?>?)`.
  - Saved entry shape: `{"path":"C:\\Work\\GST","isFolder":true,"opens":3,"lastOpenedMs":1763100000000}`; `lastOpenedMs` is UTC Unix milliseconds. An empty list writes no key.
  - Path identity: trim, one `FolderPathNormalizer.Normalize` spelling, `StringComparer.OrdinalIgnoreCase`; keep the first stored spelling. A re-open updates `IsFolder` to the latest successful kind but never rewrites the path spelling. Record is pure and in-memory — path existence is an injected predicate at render, never a disk call inside the store.
- **The reserved token — `Services/RecentScope.cs` (new, sole owner):** `Token = "@recent"`, `Name = "recent"`, `IsToken(string firstWord)`, `IsReservedAlias(string name)`, `IsReservedTrigger(string trigger)`. `GlobalSearchQuery`, `GlobalSearchController`, the Aliases page, and `SnippetsController` call this one type, so the word has one owner.
- **Parser — `Services/GlobalSearchQuery.cs`:** `ParsedQuery` gains `RecentOnly` and `RecentText` (the remainder after the token). `Parse` checks the exact first word `@recent` (trimmed, case-insensitive) **before** the alias check and independently of the alias predicate, so `MatchText` works too. `@recent~` is not the mode. `CanQuery` is false for the mode; `Build` returns empty; `MatchText` returns the remainder words.
- **Filter — `Services/GlobalSearchFilter.cs`:** rename the existing `RecentTitle` to `HistoryTitle = "History"` (the shared list's header) and add `RecentTitle = "Recent"`. `ApplyRecent(IReadOnlyList<RecentItem> entries, string? query, SearchKind kind, Func<string, bool, bool>? exists)` returns a `GlobalSearchResult` with one `GlobalSearchSectionKind.Recent` section (title `Recent`), the existing `Header` rule (`N` / `N of M`), rows carrying `IsFolder` and `Exists`. The controller passes `(path, isFolder) => isFolder ? _folderExists(path) : _fileExists(path)`. Hide missing rows (fail-open on exception), match every word against the full path through `NameMatcher`, apply the parsed kind, preserve store order. Check existence only for rows that survive the word/kind filter, so typing does not stat every remembered path.
- **Controller — `Services/GlobalSearchController.cs`:** owns the store and a `_recentOnly` state. `OnQueryChanged` parses, cancels/skips `StartDiskQuery`, paints through `ApplyRecent`, sets the Section 2.1 rule 9 empty sentence, and passes `aliasScoped: true` for the green query. `OnRowActivated` records after a successful file/folder open; `OpenScope` records a successful bare-alias jump; `OnRowActionRequested(Open)` flows through `OnRowActivated`; `RevealInExplorer`, `CopyText`, `ShowProperties`, `PinFolder`, and `UnpinFolder` never record. `SyncRecentSettings()` copies `ToSaved()` into `settings.RecentItems` before the one `Persist()`. `OnClearRecentRequested` clears `_footer`, calls `_recent.Clear()`, `SyncRecentSettings()`, `Persist()`, then `Paint(view)`; it never touches `_history`, `_panelSettings.History`, `_favourites`, `_aliases`, or `_exclusions`. `OnRecentRemoveRequested` forgets only that path (`_recent.Remove`), then the same `SyncRecentSettings()` + `Persist()` + `Paint(view)`; unknown paths change nothing.
- **View — `Services/IGlobalSearch.cs` + `UI/GlobalSearchWindow.xaml.cs`:** `IGlobalSearchView` gains `event EventHandler? ClearRecentRequested;` and `event Action<string>? RecentRemoveRequested;`, and `ShowSettings` gains `bool hasRecentItems`. Every `@recent` row carries its own × (`RemoveGeometry`, danger red, tooltip `Remove from recent`) that raises `RecentRemoveRequested` with that row's path; the click is marked handled so the row's open never fires. The settings page adds a group **Recent** and a row **Clear recent** (AutomationId `ExplorerTypeSearch.GlobalSearchClearRecent`) using the existing `SettingsRow` + neutral `ActionButton("Clear", …)`; disabled when `hasRecentItems` is false. Subtitle with items: `Forget the files and folders remembered by @recent. History stays.`; empty: `Nothing is remembered by @recent. History stays.` Rename the two existing switch rows and their group headings from **Recent folders** to **History**. Reword the settings note and the exclusion-page sentence from "Favourites and Recent" to "Favourites, History, and Recent".
- **Settings — `Services/SearchSettings.cs`:** root `RecentItems` list; load root `globalSearchRecent`; save through `GlobalSearchRecent.MergeSavedJson`; an empty list writes no key.
- **Composition — `AppController.CreateDefault`:** create `GlobalSearchRecent` from `settings.RecentItems`, pass it to `GlobalSearchController`, wire the persist funnel, and pass `RecentScope` into the Aliases page and `SnippetsController` reserved-word checks.

- **Rename:** the shared section title and its tests move from `Recent` to `History`; the new section is `Recent`. Update `GlobalSearchFilterTests`, `GlobalSearchWindowRenderTests`, the exclusion-page copy, the settings note, and the spec docs.

### 8.2 Planned vertical slices

1. **Domain proof:** `GlobalSearchRecent` + `RecentScope` + `RecentWalkthroughTests` (the Section 7 table copied literally, including the Clear rows) + `GlobalSearchRecentTests` (record, case-insensitive dedupe, count/time, sort ties, cap/eviction, Clear, load/save round-trip, fail-soft).
2. **Parser + filter:** `GlobalSearchQueryTests` (first word, case, `@recent~`, not-first-word, `file:`/`folder:` remainder, no query) + `GlobalSearchFilterTests` (shared `History` header, new `Recent` header, full-path filter, kind, missing rows, `N of M`).
3. **Wiring + persistence:** `GlobalSearchControllerTests` (record on row Open and bare alias; never on copy/reveal/properties/pin; no disk query; exact empty sentences; save; reserved alias; Clear recent empties only the Recent store, works while OFF, and keeps History/Favourites) + `GlobalSearchWindowRenderTests` (file icon vs amber folder, `History`/`Recent` headers, Clear row enabled/disabled) + `AliasSnippetConflictTests` rows for the built-in word.
4. **Owner docs:** `docs/GLOSSARY.md` (already synced), this sheet, the one-line reserved-word rule in `docs/Folder-Aliases-Logic.md` and `docs/Snippets-Logic.md`, the `History` rename in `docs/Global-Search-Spec.md` and `docs/Global-Search-Files-Logic.md` (plus the exclusion copy in `docs/Excluded-Paths-Logic.md`), and `AI_LEDGER.md` §Global Search after the build passes.

### 8.3 Gate and boundaries

- `dotnet build -p:Platform=x64 -warnaserror` → 0 warnings, 0 errors.
- `dotnet test -p:Platform=x64 --filter Category!=Live` → green; the live suite is not needed because `@recent` never calls Everything.
- `Services/` never imports `ExplorerTypeSearch.UI`; the store is pure; no new log vocabulary; no path or typed text in the log.
- **Clear recent is included** and empties only the Recent store. Per-row × (`Remove from recent`) forgets only that path. Neither changes the sort, record, or cap rules.
