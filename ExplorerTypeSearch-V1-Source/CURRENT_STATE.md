# CURRENT_STATE

**Updated:** 2026-11-13
**Active tasks:** Folder aliases (Global Search). Snippets and Global Search — Excluded folders completed earlier the same day.
**Status:** Folder aliases IMPLEMENTED — gate green. Not published.

## Folder aliases — `@name` limits Global Search to one folder

- An alias typed as the **first word** of the Global Search box scopes the whole query to
  its folder: `@od gst` searches OneDrive and every subfolder, `@od~ gst` only OneDrive's
  own files and folders. A later `@word` (or `me@work`) is ordinary text.
- The whole typed query turns **green** (`EngineStatusRunning`) while the first word matches
  a saved alias whose folder exists. The box is one plain text field, so the whole query is
  green, not just the token. Favourites and Recent are hidden while a scope is live.
- An unknown or invalid `@word` is an ordinary search word in the normal colour — never a
  refusal. A saved alias whose folder is gone keeps the scope (lists stay hidden) but shows
  `The folder for @od was not found.`, keeps the normal colour and sends no query.
- A bare `@od` (or `@od~`) is a jump: green, card `Type what to find in OneDrive, or press
  Enter to open the folder.`, no query; Enter opens the folder like a folder row (existing
  Explorer window first, then a new one), records Recent, and closes Global Search. Enter
  with a highlighted row always opens that row, never the alias folder.
- `folder:` / `file:`, the standalone `~` path marker, exclusions, the 300 ms debounce,
  ranking, and the visible limit all behave exactly as before inside a scope. Both keywords
  is still `Use folder: or file:, not both.`
- Management: Global Search settings → **Folder aliases** → **Manage…**, on the same page
  chrome as Favourites and Excluded folders (Back returns to settings). Alias box, folder
  box, Add, rows `@alias` + full path + ×, count, and an empty sentence. A deleted folder is
  shown as `Folder not found` and still removable. Every action saves immediately and applies
  to the next query. Refusals: `Type an alias and a folder path.`, `An alias is 1–16 letters,
  numbers, - or _.`, `That alias is already used.`, `That folder was not found.`
- Shape: 1–16 letters, numbers, `-` or `_`, case-insensitive, stored lower-case, a leading
  `@` stripped. One alias names one folder; one folder may carry several aliases. Only
  existing folders can be added (favourites path normalisation).
- Aliases are Global Search only — the Explorer popup, the Open/Save dialog search, and the
  folder panel never understand `@od`. No alias or folder path is ever logged.

### Where it lives

- Rule owner: `src/ExplorerTypeSearch/Services/FolderAliases.cs` (`FolderAliasEntry`,
  `TryAdd`/`Remove`/`Find`/`Exists`, `ToSaved`, `MergeSavedJson`, `IsAliasNameValid`,
  `NormalizePath`). Tests: `FolderAliasesTests` (Section 6 literals).
- Parser: `GlobalSearchQuery.Parse(text, aliasExists)` + `CanQuery`; `ParsedQuery` gains
  `Alias`, `AliasDirectOnly`, `ScopedText`. The no-argument call is unchanged.
- Source: `EverythingGlobalSearchSource(search, aliases)` builds `SubfolderQueryBuilder`
  (recursive) or `EverythingQueryBuilder` (direct) — the alias path is never concatenated.
- Filter/controller: `GlobalSearchFilter.Apply(..., scoped:)`; `GlobalSearchController`
  resolves the alias, owns the green/dead/bare states, `OpenScope()` for the empty Enter,
  and the page state (`_aliasesPageOpen`, `_aliasesPageError`, `_scopeEntry`, `_emptyText`).
- View: `IGlobalSearchView.Render(..., emptyText, aliasScoped)`, `ShowAliasesPage`,
  `EmptyEnterPressed`; `UI/GlobalSearchWindow` `AliasesPage` grid + green `QueryBox`.
- Composition: `AppController.CreateDefault` creates one `FolderAliases` from
  `settings.Aliases`, passes it to both the source and the controller, and copies
  `ToSaved()` back into `settings.Aliases` in the Global Search persist lambda.
- Settings: root `folderAliases` array `[{"alias":"od","path":"D:\\OneDrive"}]`; an empty
  list omits the key so an old file stays byte-identical.
- Contract: `docs/Folder-Aliases-Logic.md`; addendum in `docs/Global-Search-Spec.md`;
  terms in `docs/GLOSSARY.md`.

### A word is an alias or a snippet — never both (owner decision 2026-11-13)

Both features type `@`, so the two lists now refuse the same word (rule 19). This is a hard
block (Bucket 1), symmetric — whichever page is used first wins:

- **Aliases page** → `That word is a snippet trigger — pick a different alias.`
- **Snippets page** → `That word is a folder alias — pick a different trigger.`

Both pages also dim Add before it can be pressed, exactly like the existing duplicate hint.
The rule only guards **new adds and trigger changes**: a word already saved on both sides in a
hand-edited `settings.json` keeps working, and editing an existing snippet's *text* is never
blocked (its trigger is unchanged). Pausing a snippet does not free its word.

**What counts as the same word** is one shared reader, `AliasToken` (in `Services/FolderAliases.cs`):
`@` plus 1–16 of `a–z`, `0–9`, `-`, `_`, ignoring case and a trailing `~`. So `@od`, `@OD` and
`@od~` all collide with the alias `od`, while the documented snippet shape **`@gm@` can never
collide** — an alias name cannot contain a second `@`.

Wiring: `CreateDefault` creates both stores side by side and hands each the other's predicate
(`snippetStore.OwnsAliasWord` → Global Search controller, `aliases.Has` → `SnippetsController`).
Neither store depends on the other type; each still owns its own list.

**On screen:** an **i** button beside **Manage…** on the Global Search settings → Folder aliases
row toggles a rules card (one row per rule, alias column beside snippet column): starts with `@`,
allowed characters, length, case, extra `@`, trailing `~`, examples. The card is view-only, keeps
its open state across a repaint, and closes with the settings page. AutomationIds:
`…GlobalSearchAliasesRules` (the button) and `…GlobalSearchAliasesRulesCard` (the card).

### Section 6 rows 1, 2, 5, 11 — four counted cells were short

The sheet's fixture lists `D:\OneDrive\GST Returns` (folder) and `D:\OneDrive\GST Folder`
among the disk rows, and its own rules keep folders unless `file:` is typed (rule 2, rule 9).
Four result cells printed a count that leaves folder rows out, while other rows in the same
table confirm those folders match:

| Row | Sheet says | Rule-consistent result (what the tests pin) |
|-----|-----------|---------------------------------------------|
| 1 `@od gst` | `· 4`, four files | `· 6` — the four files **plus** `GST Folder` and `GST Returns` |
| 2 `@od~ gst` | `· 1`, `GST Notes.txt` | `· 3` — `GST Notes.txt`, `GST Folder`, `GST Returns` (row 12 says the same) |
| 5 `@od folder:gst` | `· 1`, `GST Returns` | `· 2` — `GST Folder` and `GST Returns` (row 12 names `GST Folder`) |
| 11 `@od ~gst` | four files + `summary.docx` | also the two matching folder names → 7 rows |

Rows 3, 4, 6, 7-10, 12-31 are pinned exactly as written. No business rule was changed,
nothing was re-litigated: the code follows the sheet's stated rules, and
`FolderAliasWalkthroughTests` is the executable form of this table. If the owner wants the
printed figures instead, the change is a rule decision (folders excluded from a scoped
name match), not a code fix — raise it before touching the ranker.

## Earlier the same day — Snippets, and Global Search — Excluded folders

- **Snippets:** type a saved trigger (e.g. `@gm@`) in any app and it is replaced by its
  saved text. The last trigger character fires it instantly (owner decision), one Backspace
  per trigger character plus the expansion are injected as Unicode (`SnippetInjector`), and
  the typed trigger is never swallowed.
- One always-on **observational** keyboard hook while the master switch is ON, on its own
  `ListenerThread`, with the same one-second repair pattern (`SnippetExpander`). Injected
  keys carry `dwExtraInfo = "SWLSNIP"` and are ignored, so output can never re-trigger. No
  expansion inside SwiftLocate's own windows or while the search list, folder panel filter,
  or lens menu owns the keyboard.
- **Snippets page** (tray → `Snippets…`), 720×640: master ON/OFF, a **+ Add snippet** button
  that reveals the add/edit form on demand, pause one snippet, ▲▼ sort, delete, the exact
  refusal sentences, and the mid-word warning. A trigger that is already saved shows
  `That trigger is already used.` and dims Add before it can be pressed (the store refuses it
  too; one trigger = one snippet). Every successful expansion plays the bundled chime
  (`assets/snippet expanded.mp3`, Content, peak −13.5 dBFS); audio failure is silent and
  never blocks the injection. Settings shape `snippets` (`enabled`, `items[]`), factory
  default omitted. Contract: `docs/Snippets-Logic.md`; terms in `docs/GLOSSARY.md`; Bucket 3
  note in the in-app Features card (`FeaturesBody6`).
- **Excluded folders:** `Excluded folders → Manage…` on the Global Search settings page
  opens the Exclusions page (same chrome as the Favourites page; Back returns to settings)
  with an add line, a count, every excluded path with ×, an empty sentence, and
  `Folder not found` for a deleted folder. Every add and remove saves immediately. One
  app-wide list in the root `excludedPaths` array; an empty list omits the key. Only existing
  folders can be added; normalised duplicates are refused; nested/redundant entries are
  allowed exactly as typed. Rule owner `Services/ExcludedPaths.cs`: a path hides itself and
  every file and folder inside it, case-insensitive and separator-bounded
  (`D:\Work\node_modules` never hides `D:\Work\node_modules_backup`). Enforced on every
  search surface (`EverythingSearchService` plus the popup's typed first paint through the
  `AppController.openFolder` lambda); Favourites, Recent, and the folder panel's own lists are
  untouched. Independent of the Global Search master switch. Contract:
  `docs/Excluded-Paths-Logic.md`; terms in `docs/GLOSSARY.md`.

**Verification:**
- `dotnet build -p:Platform=x64 -warnaserror`: 0 warnings, 0 errors.
- `dotnet test -p:Platform=x64 --filter Category!=Live`: 2572 passed, 0 failed
  (Folder aliases adds 187 tests: `FolderAliasesTests`, `FolderAliasWalkthroughTests`
  — the Section 6 table row by row — `AliasSnippetConflictTests` (the shared-word rule),
  `GlobalSearchQueryTests`, `EverythingGlobalSearchSourceTests`, `GlobalSearchFilterTests`,
  `GlobalSearchControllerTests`, `SnippetsControllerTests`, and
  `GlobalSearchWindowRenderTests` / `SnippetWindowRenderTests`).
- Live `Category=Live` not run. Not published; no zip rebuilt.

**Next:**
- Folder aliases click-through, in this order:
  1. Global Search → gear → **Folder aliases** → **Manage…** → add `@od` → `D:\OneDrive`.
  2. Type `@od gst` in the box: the text is green, only OneDrive rows appear, Favourites and
     Recent are gone. Backspace to `@o`: the colour returns to normal.
  3. Type `@od` alone and press **Enter**: OneDrive opens and Global Search closes.
  4. Add `@od` again: `That alias is already used.` Click × on `@od` and type `@od gst`:
     an ordinary search again.
  5. Shared-word rule: save a snippet with trigger `@od` (Tray → `Snippets…` → `+ Add
     snippet`). It is refused with `That word is a folder alias — pick a different trigger.`
     and Add is dimmed. Then remove the alias and save the snippet — it works; typing `@od`
     in Notepad expands it. `@gm@` stays free in both directions.
  6. Rules card: Global Search → gear → Folder aliases → click **i**. The table appears under
     the row; click **i** again to hide it. It never changes a setting.
- Snippets: tray menu → `Snippets…`, add `@gm@` → `gmail.com`, turn the switch ON, then type
  `@gm@` in Notepad.
- Exclusions: Global Search → gear → Excluded folders → Manage… → add a noisy folder (for
  example `D:\Work\node_modules`) → search for a file inside it → it is absent everywhere;
  click × → it returns.
- Publish with `scripts\Rebuild-SwiftLocate.ps1` when ready.
