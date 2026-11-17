# Feature: Global Search — Files, Keywords, and Row Shortcuts

**Product mode:** Desktop search (Mode D — office workflow utility)
**Status:** DRAFT — awaiting owner approval
**Owner decisions (2026-11-12):** one mixed results list · Enter opens a file · one keyword pair shared by Global Search and the Explorer search popup · Ctrl+K opens the app action menu · Ctrl+Enter reveals the containing folder · Ctrl+C copies the path · Alt+Enter shows Properties
**Contract for:** `docs/Global-Search-Spec.md` (unchanged parts stay authoritative) and `docs/Global-Search-Path-Logic.md` (`~` is unchanged)

## 0. Settled domain terms (synced to `docs/GLOSSARY.md`)

- **Search keyword:** a typed word ending with `:` that limits a search to folders or files. Defaults `folder:` and `file:`; the owner can change both in Global Search settings. It matches at the START of any typed word and is never part of the name being matched.
- **File result:** a file row in Global Search's **Search results** section (the real Explorer type icon, from `SystemFileIcons` — the same owner the search popup uses). Enter/click opens the file with its default Windows app.
- **Everything macro:** Everything's own syntax, always the literal `folder:` / `file:`. Typed keywords are translated to it; the macro is never renamed.
- **Search results (section):** the whole-disk rows below Favourites and History; now folders **and** files ranked together.
- **Pin / favourite (the same thing):** a folder the owner keeps on purpose in the one shared Favourites list. Pinning adds the highlighted folder; unpinning removes it, on both surfaces. A new pin starts with both display switches ON.
- **Action menu:** the app's own Ctrl+K / right-click menu for the highlighted row: Open, Open containing folder, Copy path, Copy name, Properties, and Pin to favourites / Remove from favourites (folders only). It is not the Windows shell menu.
- **Reveal:** open the row's containing folder in Explorer with that row selected.

## 1. Inputs & triggers

- **Who / what triggers this:** the owner presses the Global Search shortcut, types in the search box, clicks or right-clicks a row, or presses a row shortcut (Ctrl+K, Ctrl+Enter, Ctrl+C, Ctrl+Shift+C, Alt+Enter).
- **Required inputs:**
  - Typed query text (search box).
  - Nothing else — keywords are optional.
- **Optional inputs & defaults:**
  - Folder keyword (default: `folder:`).
  - File keyword (default: `file:`).
  - Name-only marker `~` (owner decision 2026-11-15, inverted: path matching is the
    default; a `~` turns it off for the whole disk query).
  - Visible result limit (existing setting, default 20, range 5–100).

## 2. Core business rules & 4-path data flow

- **Rule 1 — No keyword means everything.** Typing only a name searches folders **and** files on the whole disk. Files and folders are ranked together in one **Search results** list (owner decision). Favourites and History (folders) stay above, filtered by the same text.
- **Rule 2 — A keyword limits, it never widens.** The folder keyword shows only folders; the file keyword shows only files. The keyword is read at the start of a typed word, anywhere in the box, capital letters ignored: `file:gst` and `gst file:` and `report file:gst` all work. The rest of that word is the name to find.
- **Rule 3 — Keyword alone lists that whole kind.** Typing just `file:` lists files (alphabetical, capped by the visible limit); just `folder:` lists folders the same way.
- **Rule 4 — Keywords are one shared pair.** Global Search and the Explorer search popup read the same two words from the same settings owner. Changing them in Global Search settings changes both surfaces immediately. Everything's internal macros stay `folder:` / `file:` forever.
- **Rule 5 — The colon is mandatory and automatic.** A keyword is one word of 1–12 letters or numbers; the app adds the trailing `:` if the owner leaves it out (`f` becomes `f:`). Blank means "factory default". Garbage is refused with a plain message and the previous pair stays.
- **Rule 6 — The two keywords must differ.** Same word twice (capital letters ignored) is refused.
- **Rule 7 — Renaming retires the old words.** After changing to `fi:` / `dir:`, typing `file:` is an ordinary name word (quoted for Everything, so it can never act as a macro) and lists nothing. Only the saved words act as keywords.
- **Rule 8 — `file:` hides the folder lists.** While the file keyword is used, Favourites and History are hidden (they are all folders) so "files only" means files only. The folder keyword and no keyword leave those two sections as they are today.
- **Rule 9 — Both keywords at once is a plain refusal.** No Everything query, no rows, one footer sentence: `Use folder: or file:, not both.` (with the owner's current words).
- **Rule 10 — Enter on a file opens it (owner decision).** The file opens with its default Windows app, exactly like a double-click in Explorer, and Global Search closes. This replaces the old "never launches a file" rule. A folder row still navigates as today. Opening a file never changes History, but it does add that file to Recent (docs/Recent-Logic.md).
- **Rule 10b — `@recent` is the separate remembered list.** Typed as the first word, it replaces the ordinary sections with the files and folders successfully opened from Global Search, count-ranked then newest-first; words after it narrow by every-word full-path match and the shared keyword keeps one kind. It never sends a disk query, so files and folders both appear there regardless of `file:`/`folder:` state. Full contract: `docs/Recent-Logic.md`.
- **Rule 11 — Everything failures stay soft.** If Everything is stopped, files and folders from disk disappear, Favourites/History keep working, and the footer says whole-disk search needs Everything.
- **Rule 12 — Off is still inert.** With Global Search off there is no window, no query, and no shortcut; the settings page (including the keyword boxes) stays reachable from the lens menu, and a keyword change still applies to the Explorer search popup.
- **Rule 13 — Ctrl+Enter reveals the row.** A file row opens its folder in Explorer with the file selected; a folder row opens its parent folder with that folder selected. The existing Explorer window is reused when possible; otherwise a new window opens with `/select`. Global Search closes and the opened folder enters History; Recent is unchanged, because a reveal is not an open. A drive root has no parent: stay open and say `That folder has no parent.`
- **Rule 14 — Ctrl+K opens the action menu for the highlighted row.** Right-clicking a row selects it and opens the same menu. Menu order: **Open**, **Open containing folder**, **Copy path**, **Copy name**, **Properties**, then **Pin to favourites** / **Remove from favourites** (folder rows only; files never show it). Pin and favourite are the same shared list. Esc closes the menu only; a second Esc closes Global Search. With no highlighted row, Ctrl+K does nothing.
- **Rule 15 — Ctrl+C copies the path, unless text is selected.** If the search box has a non-empty text selection, Ctrl+C does the normal text copy. Otherwise it copies the highlighted row's full path (`Path copied.`). Ctrl+Shift+C copies the same path in quotes (`Quoted path copied.`). No row and no selection: nothing. A clipboard failure says `Could not copy that path.` and stays open. **The highlight never moves on a row shortcut** — Ctrl+C on the third row copies the third row's path and leaves the highlight on the third row (owner report 2026-11-14: the footer repaint used to snap it back to the first Favourites row).
- **Rule 16 — Alt+Enter shows Properties.** Opens the native Windows Properties dialog for the highlighted row. The existing focus-loss rule closes Global Search behind it.
- **Rule 17 — Row shortcuts are read-only except pinning.** No shortcut or menu item deletes, moves, renames, or runs anything as administrator. Pin/Unpin only touches the shared Favourites list, and only after an explicit menu click.
- **Rule 18 — Menu actions apply to the highlighted row only.** Opening the menu never changes the search, the query, or the selection.

**4-path shadow data check:**

- **Path 1 (normal valid input):** type `gst` → Favourites, History, then a mixed Search results list; Enter opens a file or navigates to a folder; Ctrl+Enter reveals; Ctrl+K opens the menu; Ctrl+C copies the path.
- **Path 2 (blank / missing input):** empty box → Favourites + History only, **no** disk query (unchanged). Blank keyword box on save → factory default word. Ctrl+K with no rows → nothing.
- **Path 3 (zero / boundary input):** `file:` alone → files only, alphabetically, capped at the visible limit. Both keywords → refusal sentence, zero rows, zero queries. `~` alone → same as an empty box, zero queries. Ctrl+Enter on a drive root → `That folder has no parent.` A file that vanished after the list painted → `That file was not found.`, no launch.
- **Path 4 (upstream / file error):** Everything stopped → local folders stay usable, footer explains; file launch fails → `Could not open that file.`, Global Search stays open; clipboard unavailable → `Could not copy that path.`; invalid keyword → plain message, old pair kept; unreadable settings → factory pair.

## 3. Materiality filter (enforce vs. warn vs. user guide)

- **Bucket 1 — Hard enforce (code + tests):**
  - Everything macros never change: typed words map to literal `folder:` / `file:`; a typed word can never inject query syntax.
  - Keyword shape: one word, 1–12 letters/numbers, exactly one colon at the end; the colon is added automatically; the two words must differ; blank = default; invalid is never saved.
  - Defaults `folder:` / `file:` on missing or unreadable saved values.
  - One shared pair — both surfaces read the same current words.
  - Files open only on an explicit Enter/click on a file row. Never on hover, focus, paint, or startup. Folders are never launched as files.
  - Row shortcuts act only on the highlighted row; the menu carries no delete/move/rename item.
  - Ctrl+C must not break normal text copy: a non-empty search-box selection always wins.
  - Pin only ever adds or removes a folder from the shared Favourites list, and only after an explicit menu click.
  - Opening, revealing, copying, and Properties never change the file system.
  - No folder path, file path, or typed text in the log (existing closed vocabulary only).
  - An existing settings file without `searchKeywords` behaves exactly as today.
- **Bucket 2 — Soft warning (plain message, owner can carry on):**
  - Both keywords in one query → `Use folder: or file:, not both.`
  - Invalid keyword pair → `A keyword is one word, letters or numbers, ending with :.` / `Those two keywords must be different.`
  - Missing file → `That file was not found.`
  - Missing folder → `That folder was not found.`
  - Drive root reveal → `That folder has no parent.`
  - Launch refused → `Could not open that file.`
  - Clipboard refused → `Could not copy that path.`
  - Everything stopped → existing whole-disk message.
- **Bucket 3 — User responsibility (guide only, no code):**
  - Choosing short, easy words; avoiding a word they type inside real file names (a keyword is swallowed at a word start).
  - Accepting that files open with whatever Windows has registered for that type (a `.exe` runs).
  - Choosing which folders to pin and which History/Recent items to keep.
  - Using Explorer's own right-click menu when a shell-only action (Send to, Open with, Delete) is needed — Global Search's action menu is intentionally small.

## 4. Out of scope (not built in this task)

- The real Windows shell context menu (Open with, Send to, Cut, Delete, Rename, shell extensions).
- Ctrl+Shift+Enter (new Explorer window) and Ctrl+D (direct pin hotkey) — not chosen; pinning lives in the action menu.
- File rows in Favourites or History (those lists stay folders only). Recent is the separate `@recent` list and may contain files; it is covered by `docs/Recent-Logic.md`.
- File content search, previews, thumbnails, or extension filters.
- Per-surface keyword pairs (owner chose one shared pair).
- Custom Everything macros or query syntax beyond the two keywords.
- Drag-and-drop, per-row stars, pinning from Explorer's own context menu.

---

## 5. Workflow diagrams

Search and open:

```mermaid
flowchart TD
    A([Owner types in the Global Search box]) --> B{Both keywords present?}
    B -- Yes --> C[No query, no rows<br/>footer: Use folder: or file:, not both.]
    B -- No --> D{Which keyword?}
    D -- File keyword --> E[Ask Everything for FILES<br/>hide Favourites and History]
    D -- Folder keyword --> F[Ask Everything for FOLDERS<br/>keep Favourites and History]
    D -- None --> G[Ask Everything for FILES AND FOLDERS<br/>keep Favourites and History]
    E --> H[Merge: local folder lists (when shown) then Search results<br/>remove paths already shown, rank by name]
    F --> H
    G --> H
    H --> I{Enter / click on a row}
    I -- Folder row --> J{Navigate existing Explorer window<br/>or open a new one}
    J -- ok --> K[Record in History, close Global Search]
    J -- fail --> L[footer: Could not open that folder.]
    I -- File row --> M{File still exists?}
    M -- No --> N[footer: That file was not found.]
    M -- Yes --> O[Open with the default app]
    O -- ok --> P[Close Global Search<br/>History unchanged]
    O -- fail --> Q[footer: Could not open that file.]
```

Row shortcuts:

```mermaid
flowchart TD
    A([A row is highlighted]) --> B{Which shortcut?}
    B -- Enter --> C[Open: file launches, folder navigates]
    B -- Ctrl+Enter --> D{Containing folder exists?}
    D -- File / normal folder --> E[Navigate the existing Explorer window to the parent<br/>and select the row; else a new window with /select<br/>record the folder in History, close]
    D -- Drive root --> F[footer: That folder has no parent.]
    B -- Ctrl+K / right-click --> G[Action menu: Open, Open containing folder,<br/>Copy path, Copy name, Properties,<br/>Pin to favourites / Remove from favourites - folders only]
    G --> H[Only the highlighted row changes<br/>Esc closes the menu only]
    B -- Ctrl+C --> I{Text selected in the search box?}
    I -- Yes --> J[Normal text copy]
    I -- No --> K[Copy the full path<br/>footer: Path copied.]
    B -- Ctrl+Shift+C --> L[Copy the quoted path<br/>footer: Quoted path copied.]
    B -- Alt+Enter --> M[Native Windows Properties dialog]
```

Settings save flow:

```mermaid
flowchart TD
    S([Owner edits the two keyword boxes]) --> T[Add trailing : / trim / lower-case]
    T --> U{One word, 1-12 letters or numbers,<br/>and the two differ?}
    U -- No --> V[Plain error, previous pair kept]
    U -- Yes --> W[Apply to both surfaces<br/>save to settings.json<br/>repaint]
```

## 6. Concrete walkthrough table (use these literals in tests)

Fixture — visible limit 20; keywords `folder:` and `file:`; pins:
`D:\Work\Clients`, `D:\Work\GST Returns`, `D:\Work\Invoices 2026-27`.
History entries (newest first): `D:\Work\Audit FY25-26`, `D:\Work\GST Audit 2025-26`,
`E:\Compliance\GST Notices`, `D:\Work\Clients`, `F:\Archive\GST Returns 2025`.
Disk fixture: folders `E:\Compliance\GST Reconciliation`, `D:\Work\GST Returns`
(pin), `D:\Work\GST Audit 2025-26` (History), `E:\Compliance\GST Notices` (History),
`F:\Archive\GST Returns 2025` (History); files `D:\Work\GST\GST Return 2026-27.xlsx`,
`D:\Work\GST\gst-notes.txt`, `D:\Work\Clients\GST Audit 2025-26.docx`.

| # | Action | Exact expected result |
|---|--------|-----------------------|
| 1 | Type `gst` | `Favourites · 1` = `D:\Work\GST Returns`; `History · 3` = `D:\Work\GST Audit 2025-26`, `E:\Compliance\GST Notices`, `F:\Archive\GST Returns 2025`; `Search results · 4` in this order: `GST Audit 2025-26.docx`, `GST Reconciliation` (folder), `GST Return 2026-27.xlsx`, `gst-notes.txt`. One mixed Up/Down list; no path twice. |
| 2 | Type `file:gst` | Favourites and History hidden; `Search results · 3` = `GST Audit 2025-26.docx`, `GST Return 2026-27.xlsx`, `gst-notes.txt`. |
| 3 | Type `folder:gst` | `Favourites · 1` and `History · 3` as row 1; `Search results · 1` = `GST Reconciliation`. |
| 4 | Type `gst file:` | Same screen as row 2 (keyword works at any word start). |
| 5 | Type `file: folder: gst` | No sections, no rows, footer `Use folder: or file:, not both.`, 0 disk queries. |
| 6 | Type `file:` alone | Favourites/History hidden; `Search results · 3` = the fixture files alphabetically (`GST Audit 2025-26.docx`, `GST Return 2026-27.xlsx`, `gst-notes.txt`); a real disk fills to 20. |
| 7 | Type `~gst` | **Name-only:** the same rows as row 1 without any path-only match (a file inside a `gst` folder whose own name has no `gst` disappears). Row 7b: typing `gst` without the marker keeps that path-only row, painted below the name matches. |
| 8 | Enter on `GST Return 2026-27.xlsx` | The file opens in its default app; Global Search closes; History still starts with `D:\Work\Audit FY25-26` (no file added); Recent now contains that file with count 1. |
| 9 | Enter on `GST Reconciliation` | Existing Explorer window navigates there; Global Search closes; that folder becomes first in History. |
| 10 | Delete `gst-notes.txt` while the list is painted, then Enter on it | Footer `That file was not found.`; nothing launches; Global Search stays open. |
| 11 | Settings → Folder keyword `reports` → Save | Saved as `reports:`; typing `reports:audit` limits to folders containing `audit`; the file keyword still works as `file:`. |
| 12 | Settings → Folder keyword `file:` while File keyword is `file:` → Save | Refused: `Those two keywords must be different.`; both words unchanged. |
| 13 | Settings → Folder keyword `re ports` → Save | Refused: `A keyword is one word, letters or numbers, ending with :.`; nothing saved. |
| 14 | Settings → Folder keyword blank → Save | Folder keyword returns to `folder:`; the box shows `folder:`. |
| 15 | Settings → Folder `dir`, File `fi` → Save, restart | `settings.json` holds `"searchKeywords":{"folder":"dir:","file":"fi:"}`; `fi:gst` lists files, `dir:gst` lists folders; the Explorer search popup understands `fi:` and `dir:` too. |
| 16 | After row 15, type `file:gst` | 0 rows: `file:` is now an ordinary word, quoted, and no Windows name can contain `:` — nothing matches, no Everything macro is used. |
| 17 | Remove `searchKeywords` from `settings.json`, restart | Both words are `folder:` / `file:`; `gst` again searches files and folders. |
| 18 | Everything stopped, type `gst` | Favourites/History still filter; `Search results` section shows `Whole-disk search needs Everything x64 running.` |
| 19 | Open settings page while Global Search is OFF, change the folder keyword to `dir:`, Save | Saved; Explorer search popup accepts `dir:` immediately; no Global Search window or query exists. |
| 20 | Settings file mid-edit: `"folder":"fi:"`, `"file":"fi:"` | Next start: both fall back to `folder:` / `file:` (the pair is invalid together). |
| 21 | Ctrl+Enter on `GST Return 2026-27.xlsx` | Explorer shows `D:\Work\GST` with `GST Return 2026-27.xlsx` selected; Global Search closes; History first = `D:\Work\GST`; Recent unchanged. |
| 22 | Ctrl+Enter on `GST Reconciliation` | Explorer shows `E:\Compliance` with `GST Reconciliation` selected; Global Search closes; History first = `E:\Compliance`; Recent unchanged. |
| 23 | Ctrl+Enter on a drive root row `C:\` | Global Search stays open; footer `That folder has no parent.` |
| 24 | Ctrl+C on `gst-notes.txt`, no text selected | Clipboard = `D:\Work\GST\gst-notes.txt`; footer `Path copied.`; the highlight stays on `gst-notes.txt` |
| 25 | Select `gs` in the search box, press Ctrl+C | Clipboard = `gs`; the row path is not copied; footer unchanged. |
| 26 | Ctrl+Shift+C on `gst-notes.txt` | Clipboard = `"D:\Work\GST\gst-notes.txt"`; footer `Quoted path copied.` |
| 27 | Ctrl+K on `gst-notes.txt` | Menu = Open, Open containing folder, Copy path, Copy name, Properties (5 rows, no pin row). Esc closes the menu only; Global Search stays open; Esc again closes it. |
| 28 | Ctrl+K on pinned `D:\Work\GST Returns` → `Remove from favourites` | `Favourites · 2`; the folder panel loses it too. |
| 29 | Ctrl+K on History row `D:\Work\Audit FY25-26` → `Pin to favourites` | `Favourites · 4`, new pin last, both Panel and Search switches ON. |
| 30 | Alt+Enter on `D:\Work\GST Returns` | Windows Properties dialog for the folder; Global Search closes by the existing focus-loss rule. |
| 31 | Ctrl+K with no rows | Nothing happens; no menu, no message. |
| 32 | Right-click `GST Reconciliation` | That row becomes highlighted and the same 6-row menu opens for it. |
| 33 | Ctrl+K on a file row → `Copy name` | Clipboard = `gst-notes.txt` (name only, no path). |

## 7. Internal AI handoff contract (owner can ignore)

- **Settings owner:** `Services/SearchKindWords.cs` owns the current pair, the defaults
  (`DefaultFolder` = `folder:`, `DefaultFile` = `file:`), validation/normalisation
  (trim → lower-case → append `:` → 1–12 letters/digits before the colon → pair must differ),
  `Read(JsonElement root)` and `MergeSavedJson(json, pair)`. A new root node
  `"searchKeywords":{"folder":"folder:","file":"file:"}` is read by `SearchSettings.Load`
  and written by `SearchSettings.Save`; the factory pair is omitted so an untouched file stays
  byte-identical. `SearchKindWords.Apply(pair)` is called by the composition root at startup and
  by the Global Search controller after a successful edit, so both surfaces switch immediately.
  `EngineFolder` / `EngineFile` stay literal `folder:` / `file:`.
- **Query:** `Services/GlobalSearchQuery.cs` — `Build` no longer forces `folder:`: no keyword →
  no kind macro; folder keyword → `folder:`; file keyword → `file:`; both → empty string and the
  controller sets the refusal footer. Name words keep the 8-word cap; the keyword is not a name
  word. `EverythingQueryBuilder` / `SearchKindWords.Parse` pick up renamed words automatically.
- **Source:** `Services/EverythingGlobalSearchSource.cs` — `SearchFoldersAsync` becomes
  `SearchAsync(text, maxResults, token)` returning `IReadOnlyList<SearchResult>` (path + name +
  `IsFolder`), kind-filtered client-side, ranked through
  `SearchResultRanker.ShapeParsed(..., matchPath)` (new optional `matchPath` parameter; kind-only
  queries stay alphabetical via `ShapeAll`). `IGlobalSearchSource` follows.
- **Rows/filter:** `GlobalSearchRow` gains `IsFolder` (default `true`; favourites/History always
  true, Recent can be either). `GlobalSearchFilter.Apply(..., SearchKind kind, ...)` omits Favourites and History when the
  kind is Files, omits every section on Conflict, and otherwise behaves exactly as today (dedupe,
  `N of M` headers, dead-pin notice).
- **Controller:** `Services/GlobalSearchController.cs` — parses the query, sets the conflict footer,
  keeps `_disk` as `SearchResult` rows, opens file rows through an injected `Func<string,bool>`
  (production: `ExplorerSelectionService.OpenPath`), keeps `_folderExists` for pins/folders and
  adds `_fileExists` for file rows. New row-action seam:
  `event Action<GlobalSearchAction, string, bool>? RowActionRequested` with
  `Open, OpenContainingFolder, CopyPath, CopyQuotedPath, CopyName, Properties, Pin, Unpin`;
  injected `Func<string,bool> revealInExplorer` (navigate the existing window to the parent, then
  `TrySyncSelection`; else `SelectInExplorer`), `Func<string,bool> copyText`
  (production: `Clipboard.SetText` on the UI thread), `Func<string,bool> showProperties`
  (new `Services/ShellProperties.cs` via `SHObjectProperties`). Pin/Unpin reuses
  `FolderPanelFavourites` + `SyncFavouriteSettings`; footers `Pinned.` /
  `Removed from favourites.` History is written for a revealed folder, never for a file; Recent is never written by a reveal.
  Settings paint gains the current pair + keyword error; new view event
  `KeywordsSubmitted(folder, file)`; new `IGlobalSearchView.ShowSettings` parameters.
- **Keyboard:** `UI/GlobalSearchWindow.xaml.cs` `OnPreviewKeyDown` handles Ctrl+Enter, Ctrl+K,
  Ctrl+C (only when `QueryBox.SelectionLength == 0`), Ctrl+Shift+C and Alt+Enter, and marks them
  handled. Menu-open state swallows the first Esc so only the menu closes. Right-click on a row
  selects it and raises the same menu request.
- **Highlight ownership:** the controller owns the highlighted index (`Render` takes a flat
  `selectedIndex`), so every move the window makes on its own — Up/Down and right-click — raises
  `IGlobalSearchView.SelectionChanged(int)` and the controller stores it. Without that round-trip a
  controller repaint (a footer sentence, a disk answer, a pin) passed the stale index and snapped the
  cursor back to the first row (owner report 2026-11-14: Ctrl+C on a folder jumped the cursor to the
  first Favourites row). The controller remembers the row by **path + section** as well as by index
  (`IndexOfSelected`, the same resolve order as the folder panel): an index alone drifts whenever a
  repaint inserts or removes a row above, which pinning does by adding the new Favourites row over
  the History row the owner was on. Pinned by
  `GlobalSearchControllerTests.CopyPath_KeepsTheHighlightOnTheRowTheOwnerMovedTo`,
  `CopyPath_AfterAMoveWithNoDiskRows_StaysOnTheMovedRow`,
  `PinningFromTheMenu_KeepsTheHighlightOnTheRowThatWasPinned` +
  `GlobalSearchWindowRenderTests.MovingTheHighlight_ReportsTheNewIndexToTheController`.
- **View:** `UI/GlobalSearchWindow.xaml(.cs)` — one colour per curated list kind, drawn on the
  section header and the folder glyph from the same `App.xaml` token (Favourites pink, History
  grey, Recent amber, My lists purple, Folder aliases green; a Recent file gets the real type
  icon); **Search results** rows get the real Explorer icon from the
  shared `UI/FileIconView` presenter (folder icon for folders, registered type icon for files;
  the same size and column as the popup and the folder panel; a null lookup degrades to the flat
  glyph) and keep the neutral header; placeholder becomes `Search files and folders… · ~ matches names only`;
  action menu built as a themed WPF `ContextMenu` anchored at the row, with one AutomationId per
  item; settings page gains a **Search keywords** group (two text boxes, Save button, Enter saves,
  hint "The : is added automatically", error line). The folder-alias picker paints `@alias` over
  the folder path and a click fills the box with `@alias ` (docs/Folder-Aliases-Logic.md rule 20).
  Render tests assert the per-kind glyph and header colours, the real shell icon on both a result
  folder row and a result file row (one shared
  SystemFileIcons instance, like the popup), the menu rows for a file and a folder, and the
  keyword rows. Every row that still exists and has a saved Global Search run count of at least
  one carries the run-count circle at its right end — files and folders, `99+` from 100, no circle
  for zero or a missing row, and a Recent row's circle just left of its ×
  (`docs/Run-Count-Badge-Logic.md`); `RunCountBadgeTests` pins the display rule and the render
  tests pin the painted circle.
- **Test seams (non-tautological literals from Section 6):**
  `SearchKindWordsTests` (normalise/validate/read/merge/apply, serial collection),
  `GlobalSearchQueryTests` (no keyword → no macro; `file:` → `file:`; both → empty),
  `EverythingGlobalSearchSourceTests` (kind filter + mixed ranking),
  `GlobalSearchFilterTests` (Files hides folder lists; Conflict hides all),
  `GlobalSearchControllerTests` (file open vs folder navigate, reveal, clipboard, properties,
  pin/unpin, missing paths, refusal footer),
  `GlobalSearchSettingsTests` (`searchKeywords` read/merge, invalid pair),
  `GlobalSearchWindowRenderTests` (curated colours + real result icons, action-menu rows, keyword boxes).
- **Docs/ledger in the same change:** update `docs/Global-Search-Spec.md` (files now in scope,
  search/settings/shortcut sections), `docs/GLOSSARY.md` (terms above), `AI_LEDGER.md` §4
  (`SearchKindWords` also owns the saved pair; `ShellProperties` owns the Properties dialog) and
  `CURRENT_STATE.md`.
- **Slices (each ≤ 3 production files):**
  1. `SearchKindWords` pair (normalise/validate/apply/read/merge) + `SearchSettings` wiring + tests.
  2. `GlobalSearchQuery` kind macros + `EverythingGlobalSearchSource` files + ranker `matchPath` + tests.
  3. `GlobalSearchFilter` rows/kind rules + tests.
  4. Controller: file open, reveal, copy, properties, pin/unpin, keyword submit + fakes.
  5. Window: file glyph, action menu, keyboard shortcuts, keyword group + render tests.
  6. Docs, ledger, build (`dotnet build -p:Platform=x64 -warnaserror`), tests, publish via
     `scripts\Rebuild-SwiftLocate.ps1`, owner click-through.
