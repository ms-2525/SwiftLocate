# Feature: Folder aliases — `@name` limits Global Search to one folder

**Product mode:** Desktop search (Mode D — office workflow utility)
**Status:** APPROVED — owner approval 2026-11-13
**Captured:** 2026-11-13 from the owner request ("add nickname/alias for a folder path … type that in the global search and only results from that path are shown … @od searches onedrive and subfolders, @od~ searches onedrive only, not subfolders").
**Owner refinements (2026-11-13):** the alias must **start** the box; when the typed first word matches a saved alias, the typed query turns **green**; an alias that does not exist is **treated as a normal search**, never refused; typing only `@od` and pressing **Enter opens the OneDrive folder**.
**Owner refinement (2026-11-17):** saved aliases are also a **picker** — the empty box lists them in a green **Folder aliases** section, and typing `@` or an alias prefix narrows that list; picking a row fills the box with `@alias `. An exact alias keeps the scope behaviour above.

**Contract for:** `docs/Global-Search-Spec.md`, `docs/Global-Search-Files-Logic.md`, `docs/Global-Search-Path-Logic.md`, `docs/Excluded-Paths-Logic.md`. This file adds the alias scope on top; nothing in those changes.

## 0. Settled domain terms (to sync into `docs/GLOSSARY.md`)

- **Folder alias:** a short name the owner gives one folder. Typed as `@name` at the start of the Global Search box, it limits the search to that folder.
- **Alias scope:** the search is confined to the aliased folder. `@od <words>` includes every subfolder; `@od~ <words>` means that folder's own files and folders only (no subfolders).
- **Aliases page:** the management page opened from Global Search settings → **Folder aliases** → **Manage…**. Add an alias + folder path, see every alias, remove one with ×. Every action saves immediately.
- **Alias token:** the first word of the box when it starts with `@`. `@od` is recursive; `@od~` is direct-only. Nothing after the first word is ever read as an alias.
- **Alias green:** the typed query is drawn in the app's green (`EngineStatusRunning`) while the first word matches a saved alias whose folder exists; otherwise it keeps the normal query colour.

## 1. Inputs & triggers

- **Who / what triggers this:** the owner typing in the Global Search box, or managing aliases from Global Search settings.
- **Required inputs:**
  - An alias name (1–16 letters, numbers, `-` or `_`; a leading `@` on the add line is optional and stripped).
  - An existing folder path.
  - In the search box: `@alias` as the first word, followed by an optional space and search words.
- **Optional inputs & defaults:**
  - `~` immediately after the alias (`@od~`) → direct children only. Default is recursive.
  - The shared `folder:` / `file:` keyword, the standalone `~` name-only marker, and the 5–100 visible limit (Global Search Max results) all keep working inside a scope.
  - The alias list (default: empty — today's exact behaviour, and no `folderAliases` key is written).

## 2. Core business rules & 4-path data flow

1. **First word only.** A token is an alias only when it is the first word and starts with `@`. A later `@word` (or `me@work`) is ordinary text.
2. **`@od` is recursive, `@od~` is direct-only.** `@od gst` searches `D:\OneDrive` and everything under it; `@od~ gst` searches only the files and folders directly inside `D:\OneDrive`. The `~` must be attached to the alias. A `~` separated by a space is still the Global Search name-only marker (path matching is the default).
3. **A matching scope shows only that folder's hits.** Favourites and History are hidden while the first word matches a saved alias. The box itself is the scope indicator.
4. **Aliases are case-insensitive.** `@OD`, `@Od` and `@od` are the same alias; the stored name is lower-case.
5. **Green means the scope is live.** While the first word matches a saved alias **and** that folder still exists, the typed query is drawn green (`EngineStatusRunning`). The whole query text is green, not only the alias token: the box is one plain text field, and the scope applies to the whole query. No match, no valid shape, or a deleted folder keeps the normal query colour.
6. **A non-matching `@word` is a normal search.** If the first word starts with `@` but is not a saved alias (or is not a valid alias shape), the box is searched exactly as today: the `@word` is an ordinary search word, the query stays in the normal colour, and Favourites/History stay visible. It is never a refusal. The one exception is a one-word `@prefix` of a saved alias, which opens the picker (rule 20).
7. **A deleted folder stays a scope, but is not green.** The alias matches, so the search is still confined to its path; the card says `The folder for @od was not found.` and no query is sent. The typed text keeps the normal colour because the scope cannot run. × on the Aliases page removes the stale alias.
8. **A bare alias is a jump, not a dump.** `@od` (or `@od~`) with no words and no keyword is green, shows `Type what to find in OneDrive, or press Enter to open the folder.`, and sends no query. Pressing **Enter** opens the aliased folder exactly like a folder result: reuse the existing Explorer window, else open a new one; record it in History while the History switch is on and in Recent; close Global Search. A keyword alone is still a real search: `@od file:` lists files under the alias, `@od~ folder:` lists the folder's direct subfolders.
9. **Scope and keywords combine.** `@od file:gst` = files only, inside OneDrive; `@od~ folder:gst` = direct subfolders only, name contains gst. Both keywords at once is still the existing refusal (`Use folder: or file:, not both.`) with no query.
10. **Scope and the name-only marker combine.** `@od gst` is a recursive scope with the default path matching (a word may match a folder name under `D:\OneDrive`). `@od ~gst` is that same scope with names only. `@od~ ~gst` is direct children only, which is name-only by construction.
11. **The alias page owns management.** Add takes an alias and a folder path; the list shows `@od`, the full path and ×. Add and remove save immediately and apply to the next query without a restart.
12. **One alias, one folder.** An alias maps to exactly one folder. The same folder may carry two aliases. The list is not reorderable; the page lists them in add order.
13. **Only existing folders can be added.** Same normalisation as favourites (trim, `/` → `\`, strip wrapping quotes, drop trailing separators except roots). Missing folders are refused on the page.
14. **Exclusions still apply.** A row inside an excluded folder is dropped even when it matches the alias scope. Exclusions win over an alias.
15. **Search behaviour inside a scope is unchanged otherwise.** Same disk-query settle window, newer keystroke cancels the older query, same ranking (name prefix first, then alphabetical), same visible limit, same row actions and Enter behaviour.
16. **Aliases are Global Search only.** The Explorer type-to-search, the Open/Save dialog search, and the folder panel do not understand `@od`; they keep today's behaviour.
17. **Nothing is ever deleted, moved, or opened by an alias action.** Removing an alias only forgets the shortcut; the folder is untouched.
18. **No alias or path in the log.** No new log vocabulary.
19. **A word is an alias or a snippet — never both.** A saved snippet trigger that is shaped like an alias token (`@` plus 1–16 letters, numbers, `-` or `_`, ignoring case and a trailing `~`) cannot be added as an alias, and an alias's word cannot be added as such a snippet trigger. Each page refuses with its own plain sentence (`That word is a snippet trigger — pick a different alias.` / `That word is a folder alias — pick a different trigger.`) and dims Add before it can be pressed. The documented snippet shape `@gm@` can never collide, because an alias name cannot contain a second `@`. Pausing a snippet does not free its word, and editing an existing snippet's text never trips the rule (its trigger is unchanged). A word already saved on both sides in a hand-edited file keeps working: the rule only guards new adds and trigger changes. **`recent` is also reserved by the built-in `@recent` list:** a new alias cannot use that word (`That word is the built-in @recent command — pick a different alias.`), and a snippet trigger `@recent` or `@recent~` is refused the same way on its own page. An alias named `recent` already saved in an older file is never deleted and still scopes on `@recent~`; only the exact token `@recent` always opens the built-in list (`docs/Recent-Logic.md` rule 10).
20. **The saved aliases are a picker, not only a command.** The empty box paints a **Folder aliases** section (green header + `@name` rows over their folder path) after Favourites and History. A box whose ONLY word is `@` or an `@prefix` of at least one saved alias paints that section narrowed to the matching aliases (`@o` → `@od`, `@one`) and sends no whole-disk query. Clicking or Enter on a picker row fills the box with `@alias ` and paints the live scope; it never opens, records, or closes. An exact saved alias — live or dead — is the scope (rules 5–8), never a picker row, so `@od` keeps today's screen. A prefix that matches no saved alias (and any box with a second word) is the ordinary search of rule 6, unchanged. Dead aliases stay listed and flagged `Folder not found`. `file:` hides the picker with the other folder lists. The section is absent when no alias is saved. This is the ONE exception to "an unknown `@word` never changes the layout".

### 4-Path Shadow Data Check

- **Path 1 (normal):** `@od gst` is drawn green and returns four OneDrive hits and nothing from Favourites, History, or other folders; `@od~ gst` returns only the direct ones.
- **Path 2 (blank / missing input):** `@od` alone is green and shows `Type what to find in OneDrive, or press Enter to open the folder.`; Enter opens the folder and closes Global Search; no query is sent. The truly empty box shows Favourites, History, then the green Folder aliases picker; a lone `@` shows every saved alias. Empty alias or empty path on the page → `Type an alias and a folder path.`
- **Path 3 (zero / boundary):** no matches → `SEARCH RESULTS · 0` (still green); a drive-root alias (`@c` → `C:\`) works; `@od~` excludes every deeper row; a second alias for the same folder is allowed; `@nope gst` is an ordinary search in the normal colour; `@o` (a prefix of `@od`) shows only the matching aliases and sends no query; `@zz` with no saved prefix is an ordinary search.
- **Path 4 (storage / upstream error):** alias folder deleted → plain card sentence, normal colour, no query, `Folder not found` on the page; unknown alias → ordinary search; Everything stopped → the scoped search shows the existing whole-disk message; a failed settings save keeps the list on screen for this session.

## 3. Materiality filter (enforce vs. warn vs. user guide)

- **Bucket 1 — Hard enforce (code + tests):**
  - Alias names are unique case-insensitive, 1–16 characters of letters/numbers/`-`/`_`, stored lower-case.
  - Only existing folders can be added; path normalisation matches the favourites store.
  - An alias token is read only from the first word; nothing later can change the scope.
  - `@alias` is recursive and `@alias~` is direct-only; the two can never be confused.
  - A matching alias always hides Favourites and History.
  - An unknown/invalid `@word` never changes the search: no scope, no green, ordinary words.
  - A dead alias folder sends **no** query and shows **no** rows; Favourites/History stay hidden.
  - The scoped query text is produced only by `EverythingQueryBuilder` (direct) or `SubfolderQueryBuilder` (recursive); the alias path is never concatenated by hand.
  - Exclusions still filter scoped rows.
  - Green appears only for a matched alias with an existing folder.
  - Removing an alias deletes nothing on disk.
  - Empty list writes no `folderAliases` key; an old file loads unchanged.
  - A word is a folder alias or a snippet trigger, never both (rule 19); each page refuses with its own sentence.
  - No alias or folder path in the log.
- **Bucket 2 — Soft warning (plain message, owner can carry on):**
  - `An alias is 1–16 letters, numbers, - or _.` (Aliases page only)
  - `That alias is already used.`
  - `That folder was not found.`
  - `The folder for @od was not found.` (search card)
  - `Type an alias and a folder path.`
  - `Type what to find in OneDrive, or press Enter to open the folder.`
  - `Could not open that folder.` (Enter on a bare alias when Explorer refuses)
- **Bucket 3 — Owner responsibility (guide only, no code):**
  - Choosing short aliases that do not collide with words the owner types in filenames.
  - Remembering the alias must be the first word.
  - Deciding which folders deserve an alias.
  - Accepting that a matching scope hides Favourites and History by design.
  - Knowing `@od~` (attached) means no subfolders while `@od ~word` (spaced) means path matching.

## 4. Out of scope (not built in this task)

- Aliases in the Explorer popup, Open/Save dialog search, or folder panel.
- One alias pointing at several folders.
- Reordering an alias. Renaming is supported (`FolderAliases.TryRename`, wired in the Global Search controller); to change the folder an alias points at, remove then re-add it.
- Auto-creating aliases from favourites or History folders.
- Aliases for single files.
- Opening the alias folder directly from the Aliases page.
- Combining two aliases (`@od @wk`) in one query.
- Alias suggestions, autocomplete, or a dropdown while typing.
- Per-alias result limits, kinds, or default sort.

---

## 5. Workflow diagrams

Typing a scoped search:

```mermaid
flowchart TD
    A([Owner types in the Global Search box]) --> B{"First word starts with @ ?"}
    B -- No --> C[Today's whole-disk search, normal colour]
    B -- Yes --> D{"Name 1-16 letters/numbers/-/_ ?"}
    D -- No --> C
    D -- Yes --> E{"Alias saved?"}
    E -- No --> C
    E -- Yes --> F{"Folder still exists?"}
    F -- No --> G["Normal colour; card: The folder for @od was not found. No query; local lists hidden."]
    F -- Yes --> H["Query turns green; local lists hidden"]
    H --> I{"Any search words or a keyword?"}
    I -- No --> J["Card: Type what to find in OneDrive, or press Enter to open the folder. No query. Enter opens the folder."]
    I -- Yes --> K{"Alias ends with ~ ?"}
    K -- Yes --> L["parent: scope (the folder's own files and folders)"]
    K -- No --> M["path: scope (the folder and every subfolder)"]
    L --> N["Ask Everything, rank, drop excluded rows"]
    M --> N
```

Managing aliases:

```mermaid
flowchart TD
    S(["Global Search settings page"]) --> T["Click Folder aliases · Manage…"]
    T --> U["Aliases page: alias box, folder box, saved list"]
    U --> V{"Add / Enter pressed"}
    V -- "alias or path blank" --> W["Inline: Type an alias and a folder path."]
    V -- "name invalid" --> X["Inline: An alias is 1–16 letters, numbers, - or _."]
    V -- "name already used" --> Y["Inline: That alias is already used."]
    V -- "folder missing" --> Z["Inline: That folder was not found."]
    V -- "valid and new" --> AA["Append, save, apply to the next query"]
    U --> AB{"× on a row"}
    AB --> AC["Remove the alias, save; @alias falls back to an ordinary word"]
    U --> AD{"Back"}
    AD --> S
```

## 6. Concrete walkthrough table (use these literals in tests)

Correction 17/11/2026: row 1 now reads 7 rows (it printed 4 before). Path matching is on by default, so the two GST folders and `summary.docx` count as well; `tests/ExplorerTypeSearch.Tests/FolderAliasWalkthroughTests.cs` pins this.

Fixture:
- Aliases: `od` → `D:\OneDrive`, `wk` → `D:\Work`.
- Favourite `D:\Work\GST Returns` (SEARCH ON); recent `E:\Compliance\GST Notices`.
- Disk rows: `D:\OneDrive\GST Notes.txt`, `D:\OneDrive\GST Returns` (folder), `D:\OneDrive\GST Folder` (folder),
  `D:\OneDrive\Reports\GST Return 2026-27.xlsx`, `D:\OneDrive\Reports\Old\2024\GST Old.pdf`,
  `D:\OneDrive\Personal\gst-todo.md`, `D:\OneDrive\GST Folder\summary.docx`,
  `D:\Work\GST\return.txt`, `E:\Compliance\GST Notices`.

| # | Action | Exact expected result |
|---|--------|-----------------------|
| 1 | Type `@od gst` | Query text green. Only `SEARCH RESULTS · 7`: `GST Folder`, `GST Notes.txt`, `GST Old.pdf`, `GST Return 2026-27.xlsx`, `GST Returns`, `gst-todo.md`, `summary.docx` (path matching is on, so the two GST folders and the file inside `GST Folder` count). Favourites and History are hidden; `D:\Work\GST\return.txt` and `E:\Compliance\GST Notices` are absent. |
| 2 | Type `@od~ gst` | Query text green. `SEARCH RESULTS · 1`: `GST Notes.txt` only. |
| 3 | Type `@OD GST` | Same screen as row 1 (case-insensitive alias and words, still green). |
| 4 | Type `@od file:gst` | Green; `SEARCH RESULTS · 4`; `GST Returns` (folder) is absent. |
| 5 | Type `@od folder:gst` | Green; `SEARCH RESULTS · 1`: `D:\OneDrive\GST Returns`. |
| 6 | Type `@od~ folder:gst` | Green; `SEARCH RESULTS · 1`: `D:\OneDrive\GST Returns` (direct child). |
| 7 | Type `@od` | Green; no sections, empty card `Type what to find in OneDrive, or press Enter to open the folder.`, 0 disk queries. |
| 7a | Press Enter on bare `@od` | The existing Explorer window navigates to `D:\OneDrive`; Global Search closes; History starts with `D:\OneDrive` while the History switch is on. No file is opened. |
| 7b | No Explorer window exists, press Enter on bare `@od` | A new Explorer window opens at `D:\OneDrive`; Global Search closes. |
| 7c | Press Enter on `@od gst` (seven rows) | The highlighted row opens as usual; the alias folder itself is **not** opened. |
| 7d | Press Enter on `@od file:` (files listed) | The highlighted file opens as usual; the alias folder is not opened. |
| 8 | Type `@od~` | Green; same card as row 7, 0 queries. Enter opens `D:\OneDrive` (the `~` limits the search, not the open target). |
| 9 | Type `@nope gst` | Normal colour; Favourites and History are shown; the whole box is an ordinary AND search (`"@nope" "gst"`), so 0 rows match and the card reads `No files or folders match “@nope gst”`. No alias message, no scope. |
| 10 | Type `@o!x gst` | Normal colour; ordinary AND search (`"@o!x" "gst"`); no alias message, no scope. |
| 11 | Type `@od gst` | Green; recursive scope with the DEFAULT path matching: `GST Notes.txt`, `GST Old.pdf`, `GST Return 2026-27.xlsx`, `gst-todo.md`, **plus** `summary.docx` (its folder name carries gst). |
| 11b | Type `@od ~gst` | Green; same scope, names only: the four files plus `GST Notes.txt`-style name matches, and `summary.docx` is gone. |
| 12 | Type `@od~ ~gst` | Green; only direct children whose own name matches: `GST Notes.txt`, `GST Returns`, `GST Folder`; `summary.docx` is absent (a direct-only scope never matches the scope path). |
| 13 | Type `gst @od` | Today's unscoped search (the alias is not the first word); normal colour, Favourites and History shown. |
| 14 | Type `me@work` | Ordinary word search; the `@` is escaped by the existing builder, no alias scope, normal colour. |
| 15 | Type `@od`, then Backspace to `@o` | The scope drops. The green **FOLDER ALIASES · 1 of 2** picker shows `@od` over `D:\OneDrive`; no disk query; Favourites/History are filtered against the word `@o` (nothing matches). |
| 15a | Type `@o gst` | `@o` is no longer a lone alias prefix: ordinary search for the two words, normal colour, alias message never shown. |
| 15b | Type `@zz` (no saved prefix) | Ordinary search for the word `@zz`; normal colour; Favourites/History shown exactly as today. |
| 16 | Settings → Folder aliases → Manage… | Page: back, title `Folder aliases`, count `2 aliases`, alias box, folder box, Add, rows `@od` → `D:\OneDrive` and `@wk` → `D:\Work`, × on each. |
| 17 | Add alias `@OD` with `D:\Work` | Inline `That alias is already used.`; count stays `2 aliases`. |
| 18 | Add alias `o d` with `D:\Work` | Inline `An alias is 1–16 letters, numbers, - or _.`; nothing added. |
| 19 | Add alias blank with `D:\Work` | Inline `Type an alias and a folder path.`; nothing added. |
| 20 | Add alias `docs` with `D:\Nope` | Inline `That folder was not found.`; nothing added. |
| 21 | Add alias `docs` with `E:/My Documents/` | Row appended: `@docs` → `E:\My Documents`; `settings.json` gains `"folderAliases":[{"alias":"od","path":"D:\\OneDrive"},{"alias":"wk","path":"D:\\Work"},{"alias":"docs","path":"E:\\My Documents"}]`; count `3 aliases`. |
| 22 | Type `@docs` | Green; empty card `Type what to find in My Documents.`, 0 queries. |
| 23 | Back from the page | Returns to the Global Search settings page (not the list). |
| 24 | Restart the app, type `@od gst` | Green; same four rows as row 1 (the list persisted). |
| 25 | Delete `D:\OneDrive` from disk, open the Aliases page | `@od` row greyed with `Folder not found`; × still removes it. Typing `@od gst` keeps the normal colour, hides Favourites/History, shows `The folder for @od was not found.`, 0 queries. |
| 26 | Click × on `@od`, then type `@od gst` | Normal colour; ordinary search (`"@od" "gst"`), no scope, Favourites/History shown. |
| 27 | Exclude `D:\OneDrive\Reports` in Excluded folders, type `@od gst` | Green; `SEARCH RESULTS · 2`: `GST Notes.txt`, `gst-todo.md`; the Reports rows are filtered by the exclusion. |
| 28 | Stop Everything, type `@od gst` | Green; no Search results; the existing `Whole-disk search needs Everything x64 running.` sentence; Favourites/History stay hidden. |
| 29 | Add alias `c` with `C:\`, type `@c windows` | Green; files and folders named windows anywhere on C: (capped at the visible limit); D: rows are absent. |
| 30 | Remove `folderAliases` from `settings.json`, restart | Aliases page shows `No folder aliases yet — type an alias and a folder above, then Add.`; `@od gst` is an ordinary search again. |
| 31 | Old `settings.json` with no `folderAliases` key | No aliases; every other search setting behaves exactly as today; nothing is rewritten by opening. |
| 32 | Open Global Search with an empty box | Favourites, History, then green `FOLDER ALIASES · 2`: `@od` → `D:\OneDrive`, `@wk` → `D:\Work`. |
| 33 | Click the `@od` picker row | Box becomes `@od ` and turns green; card `Type what to find in OneDrive, or press Enter to open the folder.`; no query; the folder is not opened. |

## 7. Internal AI handoff contract (owner can ignore)

- **Alias owner:** new `Services/FolderAliases.cs`.
  - `FolderAliasEntry(string Alias, string Path)` (alias stored lower-case, no `@`).
  - `TryAdd(aliasRaw, pathRaw, exists) → Added | Duplicate | InvalidAlias | InvalidPath`; the alias input may carry a leading `@`, which is stripped; shape is exactly 1–16 of `a–z`, `0–9`, `-`, `_`.
  - `Remove(alias)`, `Find(alias) → FolderAliasEntry?` (case-insensitive), `Entries`, `ToSaved()`, `static MergeSavedJson(json, entries)`, `static IsAliasNameValid`.
  - Folder paths use the favourites normalisation (trim, `/` → `\`, strip wrapping quotes, drop trailing separators except roots). Thread-safe lock like `FolderPanelFavourites`. Never throws.
- **Settings:** root `"folderAliases": [{"alias":"od","path":"D:\\OneDrive"}]`, read by `SearchSettings.Load` into `List<FolderAliasEntry> Aliases` and written by `SearchSettings.Save` through `FolderAliases.MergeSavedJson`; an empty list omits the key so today's file stays byte-identical.
- **Parser:** `Services/GlobalSearchQuery.cs` — `ParsedQuery` gains `string? Alias`, `bool AliasDirectOnly`, `string? ScopedText`. `Parse(text, Func<string,bool>? aliasExists = null)`: if the first word starts with `@`, split off an attached `~`, and when `aliasExists` says the name is saved, record the alias/direct flag and parse the remainder; otherwise parse the **whole box normally**, so an unknown `@word` stays an ordinary word. The alias `~` is never treated as the path marker. Add `CanQuery(ParsedQuery)` = `Words.Count > 0 || Kind is Folders or Files` (Conflict → false). Never throws; the existing no-argument call keeps today's behaviour (no aliases).
- **Source:** `Services/EverythingGlobalSearchSource.cs` gains an optional `FolderAliases? aliases = null`. It calls the alias-aware `Parse`; with a resolved alias it builds `directOnly ? EverythingQueryBuilder.Build(entry.Path, parsed.ScopedText) : SubfolderQueryBuilder.Build(entry.Path, parsed.ScopedText)` (both tested builders own escaping and `parent:` vs `path:` scope). Then today's `Keep(kind)` + rank (`matchPath: parsed.PathSearch`). An unresolved alias falls through to today's whole-disk query. The alias path is never string-concatenated.
- **Filter:** `GlobalSearchFilter.Apply(..., bool scoped = false, ..., IReadOnlyList<FolderAliasEntry>? aliases = null)` — when `scoped`, skip the Favourites and History sections entirely (including the manage header). When `IsAliasPicker(aliases, query)` is true, add the **Folder aliases** section after History: every saved alias on an empty box, or the aliases starting with the one-word `@prefix`; each row is `GlobalSearchRow(entry.Path, FolderAlias, Name: "@" + entry.Alias)` and a dead folder stays flagged. Results-section logic is unchanged.
- **Picker:** `GlobalSearchFilter.IsAliasPicker(aliases, query)` is the ONE predicate — empty box, or a one-word `@`/`@prefix` with at least one saved prefix match; an exact alias (live or dead) returns false. The controller calls it again in `ShouldQueryDisk`, so the picker state sends no whole-disk query. `UI/GlobalSearchWindow` draws the row name from `GlobalSearchRow.Name` (falling back to `NameOfPath`), and a click or Enter on a `FolderAlias` row sets the box to `@alias ` instead of raising `RowActivated`.
- **Controller:** `GlobalSearchController` gains `FolderAliases` and page state `_aliasesPageOpen` / `_aliasesPageError`. On each query it calls the alias-aware `Parse`, resolves the entry, and:
  - no alias → today's screen, normal colour, `scoped = false`;
  - alias + dead folder → `scoped = true`, green **off**, `_emptyText = "The folder for @od was not found."`, no query; Enter does nothing;
  - alias + live folder → `scoped = true`, green **on**; no words/kind → `_emptyText = "Type what to find in OneDrive, or press Enter to open the folder."`, no query, `_scopeEntry` holds the entry; otherwise normal disk query and `_scopeEntry = null`.
  `Paint` passes `scoped` to the filter, `aliasScoped` and `_emptyText` to the render. New `OpenScope()` (called by the view's empty Enter) opens `_scopeEntry.Path` through the existing `_navigateExisting` / `_openNewWindow` seams, records History through the existing history gate, closes on success, and paints `Could not open that folder.` on failure. Page handlers `OpenAliasesPage` / `CloseAliasesPage` (returns to settings), `OnAliasSubmitted(alias, path)` and `OnAliasRemoved(alias)` persist, clear `_disk`, re-query and paint; `Open()`/`Close()` reset the page flags and `_scopeEntry`.
- **View:** `IGlobalSearchView.Render` gains trailing `string? emptyText = null, bool aliasScoped = false`. The window sets `QueryBox.Foreground = AppTheme.Brush(aliasScoped ? "EngineStatusRunning" : "QueryTextForeground")` on every paint (the placeholder keeps `HintText`), and when `emptyText` is non-empty with no rows it shows that sentence instead of `No files or folders match “…”`. A new `event EventHandler? EmptyEnterPressed` is raised by `OnPreviewKeyDown` when Enter is pressed and no row is highlighted; `ActivateSelected` keeps its row behaviour, except a `FolderAlias` row fills the box with `@alias ` (rule 20). New `ShowAliasesPage(bool open, IReadOnlyList<FolderAliasEntry> entries, string? error)`; events `AliasesManageRequested`, `AliasesPageClosed`, `AliasSubmitted(string alias, string path)`, `AliasRemoveRequested(string alias)`. `ShowSettings` keeps its signature; a new **FOLDER ALIASES** group with a `Manage…` button raises `AliasesManageRequested`.
- **Window:** `UI/GlobalSearchWindow.xaml(.cs)` gains an `AliasesPage` grid mirroring the Exclusions page, with two add boxes (alias, folder path), Add, error line, list (`@alias` + path + ×), empty sentence, and footer hint `@alias = the folder and its subfolders · @alias~ = that folder only. Esc goes back.` AutomationIds: `…GlobalSearchAliasesPage`, `…AliasesBack`, `…AliasName`, `…AliasPath`, `…AliasesAdd`, `…AliasesList`, `…AliasesSettingsManage`. `Activated` focuses the alias box; `Hide()` collapses the page; `OnPreviewKeyDown` handles the page before the favourites/exclusions pages: Enter in either box adds, Esc clears both boxes then goes back. Back returns to settings.
- **Composition:** `AppController` creates `var aliases = new FolderAliases(settings.Aliases)`, passes it to `new EverythingGlobalSearchSource(search, aliases)` and `GlobalSearchController`, and in the Global Search persist lambda adds `settings.Aliases = aliases.ToSaved().ToList();` before `settings.Save()`.
- **Non-tautological test literals (from Section 6):** `FolderAliasesTests` (name normalise/shape/duplicate/dead folder/remove/read/merge), `GlobalSearchQueryTests` (first-word alias, `~` suffix, case, keywords, unknown falls through to the whole box, `CanQuery`), `EverythingGlobalSearchSourceTests` (recursive `path:` scope, direct `parent:` scope, unknown alias uses today's query), `GlobalSearchFilterTests` (scoped hides local lists; empty box adds `Folder aliases` after History; `@o` narrows to `@od`/`@one`; `@zz` and `@o gst` are not the picker; `file:` hides it; dead alias stays flagged), `GlobalSearchControllerTests` (green on/off, empty-card sentences, no query for dead/bare, empty Enter opens the scope folder / records History / closes, Enter on a row never opens the scope folder, unknown falls through, `@o` picker sends no query, page add/remove/errors, re-query), `GlobalSearchWindowRenderTests` (settings row, aliases page rows/count/empty/error, two boxes, green vs normal query brush, empty Enter raised only with no rows, picker row name + click fills the box).
- **Docs/ledger in the same change:** `docs/GLOSSARY.md`, `docs/Global-Search-Spec.md` (alias addendum + settings pointer), `AI_LEDGER.md` (state ownership, rule map, one-home row), `CURRENT_STATE.md`.
- **Slices (≤3 production files each):**
  1. `FolderAliases` + `SearchSettings` root key (+ tests).
  2. `GlobalSearchQuery` alias-aware parse + scope text (+ tests).
  3. `EverythingGlobalSearchSource` scoped query + `GlobalSearchFilter` scoped flag (+ tests).
  4. `GlobalSearchController` resolution/page state + `IGlobalSearchView` render/empty text/green (+ fake-based tests).
  5. `UI/GlobalSearchWindow` settings row + Aliases page + green query (+ render tests).
  6. `AppController` composition, docs/ledger, full gate: `dotnet build -p:Platform=x64 -warnaserror`, `dotnet test -p:Platform=x64 --filter Category!=Live`.
