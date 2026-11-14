# Feature: Excluded Folders — one list, hidden from every search

**Product mode:** Desktop search (Mode D — office workflow utility)
**Status:** APPROVED — owner approval 2026-11-13
**Captured:** 2026-11-13 from the owner request ("option to add exclusions … excluded from all the search … similar to how favourites manager page is").
**Owner decision (2026-11-13):** an excluded folder hides its **search hits everywhere** — Global Search's Search results, the Explorer type-to-search, and the Open/Save dialog search. Favourites, History, and Recent rows stay visible, because the owner pinned, visited, or opened those folders on purpose.
**Contract for:** `docs/Global-Search-Spec.md`, `docs/Global-Search-Files-Logic.md`, `docs/Global-Search-Path-Logic.md`, `docs/Favourites-Logic.md` (nothing in those changes; this file adds the exclusion rule on top).

## 0. Settled domain terms (synced to `docs/GLOSSARY.md`)

- **Excluded folder (exclusion):** a folder the owner adds to the one app-wide exclusion list. That folder and everything inside it is never returned as a search hit, in any search surface.
- **Exclusions page:** the management page opened from Global Search settings → **Excluded folders** → **Manage…**. Add a path, see every excluded path, remove one. Every action saves immediately. It is not the Favourites page.
- **Search hit:** any row the search engine or the open-folder reader returns for a typed query (Global Search Search results, Explorer popup rows, Open/Save dialog popup rows, file-picker search rows). Favourites, History, Recent, and the folder panel's own Open/History lists are **not** search hits.
- **Path boundary:** an exclusion covers the folder itself and paths that continue after a separator. `D:\Work\node_modules` hides `D:\Work\node_modules\pkg\index.js` and the folder row itself, but never `D:\Work\node_modules_backup\app.ts`.

## 1. Inputs & triggers

- **Who / what triggers this:** the owner while Global Search is open (or its settings page, which stays reachable from the lens menu even while Global Search is off), or the search engine on every query.
- **Required inputs:**
  - The typed folder path on the Exclusions page.
  - Nothing else — the list is optional and starts empty.
- **Optional inputs & defaults:**
  - The exclusion list (default: empty — today's exact behaviour, and no `excludedPaths` key is written).
  - Global Search master switch: **does not** control the list. Exclusions are app-wide search policy.

## 2. Core business rules & 4-path data flow

1. **One list, app-wide.** There is exactly one exclusion list. Global Search, the Explorer type-to-search, the Open/Save dialog search, and the file-picker search all read the same list.
2. **A path covers its whole subtree.** Excluding `D:\Work\node_modules` hides that folder row and every file and folder underneath it, at any depth.
3. **Path boundary, not text prefix.** `D:\Work\node_modules` never hides `D:\Work\node_modules_backup`. Matching is case-insensitive and separator-aware.
4. **Search hits disappear; saved lists do not.** An excluded folder that is a favourite, a History entry, or a Recent item still appears in FAVOURITES, HISTORY, and RECENT (and in the folder panel's lists). It never appears in Search results, in the Explorer popup, or in a dialog search.
5. **Every search surface is filtered.** Global Search's whole-disk rows, the Explorer popup's typed rows (including its first paint from the open folder), the dialog popup, and the file-picker search all drop excluded paths before anything is shown. A query whose results are all excluded shows zero rows; it is not a failure.
6. **Only existing folders can be added.** A missing path is refused with a plain message (same rule as favourites). A path that no longer exists later stays listed, greyed `Folder not found`, and can still be removed with ×.
7. **Duplicates are refused.** Normalisation (trim, `/` → `\`, strip wrapping quotes, drop trailing separators except roots) runs first; the same folder in different case or spelling is `That folder is already excluded.`
8. **Nested entries are allowed.** Adding a path already covered by a parent exclusion is accepted and listed exactly as typed. Removing the parent leaves the child exclusion working. The list is a flat list, not a tree.
9. **The Exclusions page owns management.** The page lists every excluded path in saved order, with its full path and ×. The add line takes a path and Add / Enter. The page is opened from Global Search settings and Back returns to that settings page.
10. **Immediate and remembered.** Every add and remove saves through the one settings funnel and applies to the next query without a restart. A restart keeps the list.
11. **Drive roots are allowed.** Excluding `C:\` hides every search hit on C:. The page shows the path exactly as normalised; there is no extra confirmation.
12. **Removal restores results.** Removing an exclusion makes its paths searchable again on the next query.
13. **Nothing is ever deleted or changed on disk.** Exclusions only hide rows. Explorer, the folder panel, and manual browsing still open the folder normally.
14. **No path in the log.** The existing closed log vocabulary gains no folder paths, and no new log event is needed.
15. **Off stays inert for Global Search, not for exclusions.** Turning Global Search off removes its window and shortcut, but the exclusion list stays active for the Explorer search and the Exclusions page stays reachable from the lens menu.

### 4-Path Shadow Data Check

- **Path 1 (normal):** Settings → Excluded folders → Manage… → add `D:\Work\node_modules` → row appears, saved, `app` no longer lists anything inside it in any search surface.
- **Path 2 (blank / missing input):** the add box is empty and Add/Enter is pressed → inline `Type a folder path.`; the list does not change. Empty list → `No excluded folders yet — type a folder path above and click Add.`
- **Path 3 (zero / boundary):** empty list = today's behaviour, no settings key. `D:\Work\node_modules` does not hide `D:\Work\node_modules_backup`. A drive root hides the whole drive. Every result excluded → the Search results section is `SEARCH RESULTS · 0`.
- **Path 4 (storage / upstream error):** a failed settings save keeps the on-screen list for this session (existing fail-soft rule) and never loses entries. A missing folder is refused on add. Everything stopped → no disk rows at all, the list stays intact, and the page still adds and removes.

## 3. Materiality filter (enforce vs. warn vs. user guide)

- **Bucket 1 — Hard enforce (code + tests):**
  - An excluded path is never returned by any search surface (Global Search results, Explorer typed rows including first paint, dialog search, file-picker search).
  - The rule is subtree + path boundary + case-insensitive; it can never hide a sibling whose name merely starts with the same text.
  - Only existing folders can be added; normalised duplicates are refused.
  - The list survives a restart, and an empty list writes no `excludedPaths` key (today's file stays byte-identical).
  - Excluding, adding, removing, and the master switch never delete, move, rename, or open anything.
  - The exclusion list is independent of the Global Search master switch.
  - No folder path in the log.
- **Bucket 2 — Soft warning:** none needed. A drive root is a deliberate choice, not a warning case.
- **Bucket 3 — Owner responsibility (guide only, no code):**
  - Which folders are worth excluding, and that a drive root hides every result on that drive.
  - That Favourites, History, and the folder panel's own lists are intentionally not filtered.
  - That excluding a folder does not hide it inside Explorer itself.
  - That nested/redundant entries are allowed and harmless.

## 4. Out of scope (not built in this task)

- Excluding single files (folders only).
- Name or wildcard exclusions (for example "every `node_modules` anywhere"); the owner asked for exact paths.
- Per-surface lists or per-surface ON/OFF switches.
- Filtering Favourites, History, or the folder panel's Open/History lists.
- Everything's own index-level Exclude settings or a rebuilt index.
- A folder-picker dialog; the add line takes a typed or pasted path like the Favourites page.
- Sorting, reordering, or grouping the exclusion list.
- Hiding excluded folders inside Explorer or the Open/Save dialog's own folder tree.
- Temporary "pause exclusions" switch.

---

## 5. Workflow diagrams

Add a folder:

```mermaid
flowchart TD
    A(["Global Search settings page"]) --> B["Click Excluded folders · Manage…"]
    B --> C["Exclusions page: add line + the saved paths"]
    C --> D{"Add/Enter pressed"}
    D -- "blank" --> E["Inline: Type a folder path."]
    D -- "missing folder" --> F["Inline: That folder was not found."]
    D -- "already listed (any case)" --> G["Inline: That folder is already excluded."]
    D -- "exists and new" --> H["Append; save; next query hides it everywhere"]
    C --> X{"× on a row"}
    X --> Y["Remove; save; its paths become searchable again"]
    C --> Z{"Back"}
    Z --> A
```

A search:

```mermaid
flowchart TD
    Q(["Typed query in any search surface"]) --> R["Engine / open-folder reader returns rows"]
    R --> S{"Is the row equal to an excluded path,<br/>or inside one after a separator?"}
    S -- Yes --> T["Drop the row (never painted)"]
    S -- No --> U["Keep the row for ranking and painting"]
    T --> V["Favourites / History / folder-panel lists are not touched"]
    U --> V
```

## 6. Concrete walkthrough table (use these literals in tests)

Fixture:
- Excluded list: empty at the start.
- Existing folders: `D:\Work`, `D:\Work\node_modules`, `D:\Work\node_modules_backup`, `D:\Work\src`, `D:\Workshop`.
- Disk rows for `app` (visible limit 20), in existing ranker order: `app.js` (`D:\Work\node_modules\app.js`), `app.log` (`D:\Work\app.log`), `beta-app.txt` (`D:\Workshop\beta-app.txt`), `delta-app.ts` (`D:\Work\node_modules_backup\delta-app.ts`), `gamma-app.ts` (`D:\Work\src\gamma-app.ts`).
- `D:\Work\node_modules` is pinned with SEARCH ON and is the newest recent entry.

| # | Action | Exact expected result |
|---|--------|-----------------------|
| 1 | Global Search → gear | Settings page has a group **EXCLUDED FOLDERS**, a row `Excluded folders` with description `Hidden from every search, with everything inside it. Favourites and History are not affected.`, and a `Manage…` button. |
| 2 | Click `Manage…` | Exclusions page: back button, title `Excluded folders`, count `0 excluded folders`, add box (placeholder `Type or paste a folder path`) focused, `Add` button, and `No excluded folders yet — type a folder path above and click Add.` |
| 3 | Type `D:\Nope` → Add | Inline `That folder was not found.`; count stays `0 excluded folders`; `settings.json` has no `excludedPaths` key. |
| 4 | Type `D:/Work/node_modules/` → Add | Row `node_modules` with path `D:\Work\node_modules` and ×; count `1 excluded folder`; error line clears; `settings.json` gains `"excludedPaths":["D:\\Work\\node_modules"]`. |
| 5 | Type `"D:\Work\node_modules"` → Add | Inline `That folder is already excluded.`; count stays `1 excluded folder`. |
| 6 | Type `d:\WORK\node_modules` → Add | Inline `That folder is already excluded.`; count stays `1 excluded folder`. |
| 7 | Back → search page → type `app` | `FAVOURITES · 1` and `RECENT · 1` still show `D:\Work\node_modules`; `SEARCH RESULTS · 4` in this order: `app.log`, `beta-app.txt`, `delta-app.ts`, `gamma-app.ts`. `D:\Work\node_modules\app.js` is absent. |
| 8 | Explorer popup in `D:\Work`, type `app`, subfolders ON | Rows `app.log`, `delta-app.ts`, `gamma-app.ts`; `app.js` is absent. |
| 9 | Open/Save dialog popup in `D:\Work`, type `app` | `app.js` is absent; `app.log` shows. |
| 10 | Back to the Exclusions page, click × on `node_modules` | Count `0 excluded folders`, empty sentence returns, key drops out of `settings.json`; typing `app` again shows `SEARCH RESULTS · 5` with `app.js` first. |
| 11 | Add `D:\Work`, type `app` | `SEARCH RESULTS · 1` = `beta-app.txt`; Favourites/History still show `D:\Work\node_modules`. |
| 12 | Also add `D:\Workshop`, type `app` | `SEARCH RESULTS · 0`; nothing crashes and the query stays open. |
| 13 | Add `D:\Work\node_modules_backup`, type `app` with only `D:\Work` excluded | `D:\Work\node_modules_backup\delta-app.ts` is still listed — boundary proof. |
| 14 | Add `C:\`, type `app` | Every `C:` hit is hidden; `D:` hits still show. |
| 15 | Delete `D:\Work\node_modules` from disk, reopen the Exclusions page | The row is shown greyed with `Folder not found`; × still removes it; searches never show anything from it. |
| 16 | Restart the app | The list is still there; `app` still hides every excluded path. |
| 17 | Remove `excludedPaths` from `settings.json`, restart | Exclusions page shows `0 excluded folders`; `app` again lists all five rows. |
| 18 | Turn Global Search OFF in the lens menu, then search in Explorer | Excluded paths are still hidden; the lens menu's Global Search settings still opens the Exclusions page and a saved change applies to the next Explorer query. |
| 19 | Stop Everything, open Global Search and type `app` | No Search results; Favourites/History still paint; the Exclusions page still lists and saves. |
| 20 | Add an exclusion while it is also a favourite, then type its name | Favourites/History keep the row; Search results never show it or anything inside it. |

## 7. Internal AI handoff contract (owner can ignore)

- **Rule owner:** new `Services/ExcludedPaths.cs` (`Normalize`, `TryAdd(raw, exists) → Added | Duplicate | Invalid`, `Remove`, `IsExcluded(candidate)`, `Keep(rows)`, `Entries`, `ToSaved()`, `static MergeSavedJson(settingsJson, paths)`). Thread-safe lock like `FolderPanelFavourites`. `IsExcluded` = `candidate.Equals(excluded, OrdinalIgnoreCase) || candidate.StartsWith(excluded.TrimEnd('\\') + "\\", OrdinalIgnoreCase)`; `Keep` preserves order and never throws. This is the one home of the rule.
- **Settings:** root `"excludedPaths": ["D:\\Work\\node_modules"]`, read by `SearchSettings.Load` into the root property `List<string> Exclusions` (root level, like `searchKeywords`, so the Explorer search reads it while Global Search is off) and written by `SearchSettings.Save` through `ExcludedPaths.MergeSavedJson`; empty list omits the key so an untouched file stays byte-identical.
- **Enforcement seams (both call `ExcludedPaths.Keep` — no second rule):**
  1. `Services/EverythingSearchService.cs` — optional constructor parameter `ExcludedPaths? exclusions = null`. In `SearchCore`, drop excluded rows after `DirectFolderListing.Merge` and before `SearchResultRanker.ShapeParsed` (so kept slots backfill). In `QueryCandidatesAsync`, drop excluded rows before returning. This covers the Explorer popup, dialog popup, file-picker search, the subfolder deeper query, and Global Search's whole-disk source.
  2. `AppController`'s `openFolder` lambda — the popup's typed first paint reads the open folder directly; it returns `exclusions.Keep(DirectFolderListing.Read(...))` so a pre-paint can never flash an excluded row.
- **Composition:** `AppController` creates `var exclusions = new ExcludedPaths(settings.Exclusions)` before the service, passes it to `new EverythingSearchService(exclusions)`, the `openFolder` lambda, and `GlobalSearchController`. In the Global Search persist lambda add `settings.Exclusions = exclusions.ToSaved().ToList();` before `settings.Save()`; the folder-panel persist lambda keeps writing the already-current list.
- **Controller:** `GlobalSearchController` gains the `ExcludedPaths` dependency, `_exclusionsPageOpen`, `_exclusionsPageError`, `OpenExclusionsPage` (settings closes), `CloseExclusionsPage` (settings page returns), `OnExcludedPathSubmitted` and `OnExcludedPathRemoved` (persist, clear `_disk`, `StartDiskQuery` when a query is active, `Paint`). `Open()`/`Close()` reset the page flags. `Paint` calls the view with `ExcludedPathEntry(path, _folderExists(path))` rows.
- **View seam:** `IGlobalSearchView.ShowExclusionsPage(bool open, IReadOnlyList<ExcludedPathEntry> entries, string? error)`; `readonly record struct ExcludedPathEntry(string Path, bool Exists)`; events `ExclusionsManageRequested`, `ExclusionsPageClosed`, `ExcludedPathSubmitted(string)`, `ExcludedPathRemoveRequested(string)`. `ShowSettings` keeps its signature; its new **EXCLUDED FOLDERS** group raises `ExclusionsManageRequested`.
- **Window:** `UI/GlobalSearchWindow.xaml(.cs)` gains an `ExclusionsPage` grid mirroring the Favourites page (back, title `Excluded folders`, count, add line + `Add`, error line, list, empty sentence, footer hint) with AutomationIds `ExplorerTypeSearch.GlobalSearchExclusionsPage`, `…ExclusionsBack`, `…ExclusionsPath`, `…ExclusionsAdd`, `…ExclusionsList`, `…ExclusionsSettingsManage`. `Activated` focuses the page's add box; `Hide()` collapses it; `OnPreviewKeyDown` handles the page before the favourites page: Enter adds, Esc clears a non-empty box else goes back.
- **Non-tautological test literals (from Section 6):** `ExcludedPathsTests` (normalise, duplicate in other case, boundary vs `node_modules_backup`, drive root, quotes, forward slashes, remove, `Keep` order, `MergeSavedJson` empty/omitted), `GlobalSearchControllerTests` (open page, blank/missing/duplicate adds, remove, persistence, settings-row event), `GlobalSearchWindowRenderTests` (settings row + page rows/count/empty/error), `GlobalSearchSettingsTests` (`excludedPaths` read/merge). Enforcement call sites are one line each; the rule itself is fully unit-tested.
- **Docs/ledger in the same change:** `docs/GLOSSARY.md`, `docs/Global-Search-Spec.md` (settings + management page pointer), `AI_LEDGER.md` (state ownership + rule map row), `CURRENT_STATE.md`.
- **Slices (≤3 production files each):**
  1. `ExcludedPaths` + `SearchSettings` root key (+ tests).
  2. Enforcement: `EverythingSearchService` + `AppController` composition/openFolder lambda (+ `Keep` tests).
  3. `GlobalSearchController` + `IGlobalSearchView` page state/events (+ fake-based tests).
  4. `UI/GlobalSearchWindow` settings row + Exclusions page (+ render tests).
  5. Docs/ledger, full gate: `dotnet build -p:Platform=x64 -warnaserror`, `dotnet test -p:Platform=x64`.
