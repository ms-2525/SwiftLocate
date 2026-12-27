# Global Search — Spec

> Product name: **Global Search**. Types use the
> `GlobalSearch*` prefix and the `globalSearch` settings key.
> Status: **shipped**. Built 2026-11-11 against this sheet, live-checked by the owner, and extended twice since.
> **2026-11-12 addendum:** files, editable search keywords, and the row shortcuts
> (Ctrl+K / Ctrl+Enter / Ctrl+C / Alt+Enter) are frozen in
> `docs/Global-Search-Files-Logic.md`. Where this file still says folders-only,
> that logic sheet wins.
> **2026-11-13 addendum:** excluded folders are frozen in
> `docs/Excluded-Paths-Logic.md`: one app-wide root `excludedPaths` list managed
> from the settings page (Excluded folders → Manage…). Search hits everywhere are
> filtered; Favourites, History, and the folder panel's own lists stay visible.
> This file is the contract for Global Search only. `docs/BRD.md`,
> `docs/TDD.md`, `docs/TEST-PLAN.md`, `docs/Folder-Panel-Spec.md` and `AI_LEDGER.md` stay
> authoritative for everything that already ships.

## Problem

The app can already type-to-search inside Explorer, and the Open/Save **folder panel** already
shows Open folders, favourite folders and History folders. But the History/favourite lists are only
reachable inside a save/open dialog, and the panel only takes the keyboard after a mouse click.
The owner wants a Raycast-style surface that opens anywhere, lists History and pinned folders, and
filters them by typing — with the full folder path under each name. Files were added on
2026-11-12 (one mixed results list, open with the default app).

## Settled decisions (owner answers 2026-11-11)

| # | Decision | Owner choice |
|---|----------|--------------|
| D1 | How it opens | A global shortcut, from any app, with no Explorer window required |
| D2 | Default shortcut | `Ctrl` twice (`double-ctrl`), and **the owner can change it** |
| D3 | What typing searches | Pinned + History folders first, then files and folders on the PC through Everything; the shared `folder:` / `file:` keyword limits the kind. `@recent` first instead shows only the closed Recent list |
| D4 | Lists | **One** shared pinned list and **one** shared History list. Each favourite has its own `panel` / `globalSearch` flags (default both ON), changed from the Favourites page. Global Search keeps one whole-section History switch; the Open/Save folder panel always shows History while the panel feature is ON (owner decision 2026-11-14). Recent is a third, separate list: files and folders opened from Global Search, count-ranked, cap 50. |
| D5 | Packaging | A **separate, removable component** with one master ON/OFF switch, exactly like the Open/Save folder panel: off means no hook, no window, no query, no writes |

## Separate component (owner requirement 2026-11-11)

The Global Search surface is its own module, not a mode bolted onto the Explorer search popup:

- Its own settings object (`globalSearch`), its own controller (`GlobalSearchController`), its
  own window (`UI/GlobalSearchWindow`), its own shortcut service (`GlobalShortcutService`), and
  its own filter/query helpers.
- The only shared pieces are deliberate: the pinned/History stores, the Everything boundary, the
  Explorer navigation call, the theme tokens, and the one settings-write funnel.
- **One master switch**, in two always-reachable places:
  - Lens menu row **Global Search** with an ON/OFF pill (click toggles, menu stays open).
  - Tray menu check **Global Search** (re-synced from settings on every open).
- OFF is fully inert: the shortcut registration/listener is removed, the window closes, any
  in-flight disk query is cancelled, and no Global Search setting is written except `enabled: false`.
  The shared lists stay saved and reappear untouched when it is turned back on.
- ON/OFF never changes the Explorer search popup, the Open/Save folder panel, or Quick Switch.
  Global Search settings (shortcut, History switch) are reachable from the lens row even while it
  is off; favourites are per entry on the Favourites page.

## Settled terms

- **Global Search** — the centred Raycast-style window this feature adds.
- **Pin / favourite** — a folder the owner keeps on purpose. One shared list; every entry carries its own `panel` and `globalSearch` display switches.
- **Favourites page** — the management page opened by the sliders **Manage favourites** button on the Favourites header: add, remove, sort, and set both per-entry switches.
- **History** — folders the owner visited in Explorer or opened from either surface. One shared
  list, newest first, capped at 20.
- **Recent** — files and folders successfully opened from Global Search, remembered with an open
  count and a last-open time. A separate list from History: count-ranked, capped at 50, and
  cleared only by the settings row **Clear recent**.
- **`@recent`** — typed as the first word of the box, shows only Recent; words after it narrow the
  list and no whole-disk query runs. Full contract: `docs/Recent-Logic.md`.
- **Shortcut gesture** — what opens Global Search: either a modifier tapped twice (`double-ctrl`,
  `double-shift`, `double-alt`) or a chord with at least one modifier (`ctrl+alt+space`).

## User stories

1. As the owner, I press my shortcut in any app and Global Search opens centred on the monitor my
   mouse is on, so I do not have to find an Explorer window first.
2. As the owner, I see my pinned folders first (pink folder), then my History folders (grey folder),
   each with the full path under the name, so two folders with the same name are never confused.
3. As the owner, I type and the two lists filter instantly, case-insensitively, over the full path.
4. As the owner, if nothing local matches — or in addition to local matches — Global Search asks
   Everything for files and folders on the whole disk and shows them in a **Search results** section
   below, never repeating a path already shown above.
5. As the owner, Up/Down moves, Enter opens the highlighted row (a folder navigates, a file opens),
   Esc closes Global Search (with or without text, and from its settings page), clicking outside
   also closes it on the plain search screen (never while a settings or management page is open),
   and pressing the shortcut again when it is already open closes it too.
6. As the owner, Enter brings forward the Explorer window that already shows exactly that folder
   (single tab only); otherwise a new Explorer window opens there.
7. As the owner, I pin the folder I am looking at, reorder pins, and remove them, and the same pins
   are available inside the Open/Save folder panel if I leave that switch on.
8. As the owner, I can change the shortcut (double-tap or chord) inside Global Search, and the change
   survives a restart.
9. As the owner, I can choose per favourite whether it appears in the folder panel and in
   Global Search (one PANEL and one SEARCH switch each), and hide History per surface, so each
   surface shows only what I want there.
10. As the owner, the feature never types into, deletes from, or submits anything in another app;
    it only observes the keys it needs to recognise my shortcut.
11. As the owner, if Everything is stopped or missing, my pins and History still work and the
    Global Search says plainly that whole-disk search needs Everything.
12. As the owner, an old settings file keeps working and no existing search, dialog, or panel
    behaviour changes.

## Hard rules (Bucket 1 — enforce in code and tests)

1. **Never swallow or rewrite unrelated keys.** The shortcut listener always passes every key to
   the next hook. It only observes key-down/key-up and timing.
2. **Never log key content or folder paths.** The existing closed log vocabulary gains counts and
   outcome words only (`ok=`, `mode=`, `count=`).
3. **Only existing folders can be pinned.** A missing folder is never silently added. A pin that
   later disappears is shown as `Folder not found` and can only be removed, never opened.
4. **Opening a folder never deletes, moves, or renames anything.** It brings the window
   already showing that exact folder to the front when it can prove it (`TryFocusExistingFolder`),
   otherwise it opens a new Explorer window (`OpenPath`). Neither path navigates, moves or resizes
   the existing window.
5. **Opening is explicit and never destructive.** Enter/click opens a folder or a file with its
   default app; the action menu never carries delete, move, or rename. Global Search never presses
   Enter/Open/Save in a file dialog.
6. **Shared lists are never lost on upgrade.** Favourites and history stay in the existing
   `folderPanel` settings object; old files load unchanged.
7. **Disabled means inert.** With Global Search switch off: no shortcut hook, no Global Search window, no
   Everything query, no settings writes, and no change to today's app.
8. **One lifecycle per surface.** Opening Global Search closes any live Explorer search session, so
   two lists never compete for the keyboard.
9. **A shortcut must be valid and available.** Invalid saved values fall back to `double-ctrl`;
   a chord already owned by another app is reported and the old shortcut stays active.
10. **No blocking work on the UI thread.** Everything queries and folder opening run off-thread or
    through the existing async seams; every result is stale-guarded.

## Soft warnings (Bucket 2 — allow with a plain message)

- A saved pin whose folder no longer exists: shown greyed with `Folder not found`; Enter paints
  `That folder was not found.` in the footer and Global Search stays open; × removes it.
- Everything stopped/not installed: local lists still work; the disk section shows
  `Whole-disk search needs Everything x64 running.`
- Shortcut refused by Windows (already used): the recorder says
  `That shortcut is used by another app — try another.` and keeps the previous gesture.
- Explorer navigation fails: open a new Explorer window; if that also fails, Global Search says
  `Could not open that folder.` and stays open.

## Owner responsibility (Bucket 3 — guide only, no code)

- Choosing a shortcut that does not clash with the owner's other tools.
- Deciding which favourites each surface shows (one `panel` and one `globalSearch` switch per entry), and whether History shows in each surface.
- Which folders are worth pinning.

## Behaviour

### Activation

- Default: `double-ctrl`. Two Ctrl presses with a release between them, each tap within **400 ms**
  of the previous release, and **no other key pressed while Ctrl was held**, opens Global Search.
  The fire happens on the **second Ctrl release**, so `Ctrl+C` can never open it.
- Also supported: `double-shift`, `double-alt`, and any chord made of
  `ctrl`/`alt`/`shift`/`win` + one non-modifier key (`ctrl+alt+space`, `win+shift+f`, …).
- Refused: bare letters/numbers, a lone modifier, `ctrl+alt+del`, `alt+tab`, `alt+f4`, `win+l`,
  `ctrl+esc`, `win+tab`.
- The shortcut is ignored while Global Search is already open and while the shortcut recorder is
  open.
- The Global Search is reachable from the lens menu row and the tray menu even when the shortcut is
  unavailable. Tray → **Global Search** toggles the master switch; the lens row always opens
  Global Search in settings mode.

### Layout (Raycast-like)

- 1352 × 858 DIP at 100% (the prototype's 640 × 520 plus the owner's +25% width and +50% height,
  then a further +30% width on 2026-11-13, then +30% width / +10% height on 2026-11-16),
  centred on the monitor under the mouse; shrinks to fit a small work area.
- Search bar at the top (real WPF text box, focused on open; the caret shows only while Global Search
  is the active window).
- Sections below, fixed order: **Favourites** (pink folder), **History** (grey folder),
  **Folder aliases** (green `@name` rows beside their folder path), **Search results**
  (real Explorer icon). A hidden or empty section is omitted.
  `@recent` as the first word replaces those with the one **Recent** section
  (amber folders, real type icons on files). A live folder-alias scope keeps its existing
  green query text and hides the local lists.
- **One colour per list kind** (owner decision 2026-11-17): the section header label AND the
  curated folder glyph carry the same token — Favourites pink (`FolderFavouriteForeground`),
  History grey (`FolderHistoryForeground`), Recent amber (`FolderRecentForeground`),
  My lists purple (`FolderListForeground`), Folder aliases green (`FolderAliasForeground`).
  **Search results** keep the neutral `HintText` header and the real Explorer icons, so the
  Windows file-type look is never recoloured.
- **Settings follows the same colours** (owner decision 2026-11-17): the group heading for History
  is grey, Recent amber, Folder aliases green, My lists purple, Excluded folders red, and Search
  results stays neutral. Each management page title carries its list colour (Favourites pink,
  Folder aliases green, My lists and a list's Items page purple, Excluded folders red), and the
  folder glyph on those pages matches.
- **Folder-alias picker** (owner decision 2026-11-17): an empty box lists every saved alias under
  **Folder aliases**; typing a lone `@` or an `@prefix` narrows that section to the aliases it can
  become (e.g. `@o` shows `@od` and `@one`). A picker row shows the alias (`@od`) over its folder
  path; clicking or Enter fills the box with `@od ` and paints the live scope — it does not open
  the folder. An exact saved alias is the existing scope, never a picker row. A prefix that matches
  no saved alias stays an ordinary search word, exactly as before, and the picker state sends no
  whole-disk query. Full contract: `docs/Folder-Aliases-Logic.md` rule 20.
- Each row: the curated lists keep their defined folder colour; **Search results** rows show the
  real Explorer icon from the shared `SystemFileIcons` owner — the folder icon on folders, the
  registered type icon on files. All three use the one shared size and column
  (`UI/FileIconView`), so spacing never drifts. Below the name, the full path is shown in italics,
  wrapped at separators (shared `FolderPathText`). A row that still exists and has been opened from
  Global Search at least once carries the run-count circle at its right end — files and folders,
  1 to 99 as the number and `99+` from 100; a Recent row's circle sits just left of its ×, and a
  zero or missing row has no circle (`docs/Run-Count-Badge-Logic.md`).
- Footer: row count / state, hint keys, and a gear button. The gear opens settings:
  on/off, shortcut recorder + reset, the History switch, editable search
  keywords, Clear recent, and Manage pages for Favourites, Excluded folders,
  and Folder aliases.
- Esc closes Global Search (with or without text, and from its settings page). On the plain
  search screen, clicking outside closes, and losing foreground closes — a watchdog enforces this
  even when Windows skips the deactivate event, and a Global Search that never becomes active
  closes itself. **Exception (owner decision 16/11/2026):** Global Search never auto-dismisses
  while the settings page, the shortcut recorder or any management page (Favourites, Excluded
  folders, Folder aliases, My lists, list items) is open — configuring is working in the app, and
  our own Browse dialog takes the foreground. Esc closes from the settings page; on a management
  page Esc first clears the box, then goes Back. The shortcut is a
  toggle: pressing it while Global Search is open closes it. A dismissal hands the foreground back
  to the window that owned it before Global Search appeared; a close that follows opening a row
  leaves the foreground to the launched file or folder. Opening Global Search never steals focus
  back after it closes.

### Search

- Empty text: Favourites, History, then Folder aliases (each subject to the switches; the alias
  picker shows only when at least one alias is saved). A History folder that no longer
  exists is left out of the list entirely; a dead favourite still shows, flagged, so it can be
  managed. A dead alias stays in the picker flagged so it can be fixed on the Aliases page.
- Typing: instant local filter (case-insensitive contains over the full path via `NameMatcher`).
  The whole-disk query starts only after the owner's **150 ms quiet wait**
  (`GlobalSearchPhasePolicy.QuietWaitMs`, a code value; set it to 0 and the search starts on
  every key). A newer keystroke restarts the wait and cancels the older query at any point.
  **Stage 1** then asks for the name matches (the name band answers ~60-130 ms after the wait)
  and paints them at the top of `Search results`. **Stage 2** appends the folder-path matches
  under the `Also matching folder paths` divider, keeping the existing 250 ms settle inside the
  source for that 300-600 ms scan; when Stage 1 already fills the visible limit, Stage 2 is
  skipped (no divider, no scan), and a name row never moves below a path row.
- While a stage is pending, the list paints **three grey skeleton rows** (never results: not
  selectable, not openable, not counted) and the footer reads `Searching the whole disk…`.
  `No files or folders match “…”` appears only once Everything has answered — a pending query is
  never painted as a verdict (owner report 2026-11-15). A failure removes the skeleton, keeps any
  painted name rows and the local lists, and shows the existing failure sentence. Every query is
  fresh: no answer is reused (the reuse cache is Step 2).
- Row icons follow the text, exactly like the Explorer popup: the name and path paint immediately
  and the shell icon lands through the one shared schedule (`UI/IconReveal` — 125 ms pause, then
  4 rows per batch, 15 ms apart), so a long Search results list never holds its own paint behind
  shell lookups. Curated Favourites/History/Recent/My lists/Folder aliases folder rows keep their
  defined coloured glyph and never ask the shell (owner request 2026-11-15; the per-kind colour
  rule is the 2026-11-17 decision above).
- Disk query: every word must appear in the name, files and folders both, no `parent:` scope,
  wildcards `*`/`?` passed through, at most 8 words, limit `globalSearch.maxResults`
  (default 20, range 5–100 — **separate** from the Explorer popup's own `maxResults`,
  so moving one never moves the other). The shared
  folder keyword appends Everything's `folder:` macro, the shared file keyword appends `file:`; no
  keyword appends neither; both keywords send no query and show
  `Use folder: or file:, not both.` A keyword alone lists that whole kind. File rows hide the two
  folder lists. Full contract: `docs/Global-Search-Files-Logic.md`.
- Path matching (`docs/Global-Search-Path-Logic.md`): **path matching is the default**
  (owner decision 2026-11-15) — every word may match anywhere in the row's full path
  (name and parent folders). A `~` anywhere in the box turns the **whole** disk query
  to the row's own NAME only; the marker itself is never matched. Name matches still
  rank above path-only matches, and inside the path band the match nearest the row's
  name wins. That path band is the engine's whole answer up to the 50,000-row ceiling,
  never a name-sorted sample: a smaller cut can end before the nearest row (owner report
  2026-11-17: `vsr papa office` never listed the `VSR` folder itself). Pinned/History
  keep matching the full path as today. A box with only `~`
  behaves as empty (no disk query).
- Disk rows are ranked by the existing `SearchResultRanker` (name exact → prefix →
  word boundary → contains → all words; then path-only rows by proximity, alphabetical
  inside), paths the owner already opened from Global Search come first, and any path
  already visible in Favourites/History is removed from Search results.
- A newer keystroke cancels/supersedes the older disk request; stale rows never paint.
- Command words (`docs/Search-Commands-Logic.md`): when the WHOLE box is one of
  `snippets`, `mylists`, `myaliases`, `favourites` or `excluded` (capitals and
  surrounding spaces ignored), one row paints in a `Commands` section above
  everything, highlighted first, while the ordinary search still runs below
  unchanged. The four Global Search pages open in place through their existing
  open methods; `snippets` closes Global Search first and then opens the
  Snippets window, which owns the next focus. Back returns to the search list
  with the word still in the box (a Manage…-opened page still returns to
  settings). The row is a row of the same list — counted in the `N matches`
  line — but is not a search hit: it never enters Favourites/History/Recent,
  adds no open count, is unfiltered by the keywords, and has no action menu.
  Commands are built in (nothing saved, nothing reserved) and Global Search
  only.
- Pins and History are shown even when the disk query is still running or fails.
- `@recent` as the first word is a closed list, not a search: Favourites and History are hidden,
  any in-flight disk answer is cancelled, and no disk query is sent (Everything may be stopped).
  Rows are the remembered files and folders, count-first then newest-first then path A→Z; words
  after the token narrow by every-word full-path match, and `folder:`/`file:` keep one kind.
  Missing paths are hidden but keep their count. Full contract: `docs/Recent-Logic.md`.

### Opening

- Enter/click on a row: bring forward the Explorer window already showing exactly that folder
  (single tab only); otherwise open a new Explorer window at that folder
  (`docs/Open-Folder-Focus-Logic.md`). Never `/select`, never a file launch.
- The opened folder is recorded in History (newest first, cap 20) and in Recent (count +1,
  last-open now), then Global Search closes. A file opens with its default app, is recorded in
  Recent, and leaves History untouched. Copy, reveal, properties, pin, and failed opens never
  record.
- Enter on a `Folder not found` pin paints `That folder was not found.` and Global Search stays open.

### Pins

- The sliders **Manage favourites** button in the Favourites header opens the Favourites page
  (same page as the folder panel): type/paste a path, Add or Enter appends, Esc clears then goes
  back, invalid path shows a plain message, duplicates ignored, forward slashes accepted.
- The page lists every favourite with **PANEL ON/OFF**, **SEARCH ON/OFF**, ▲/▼ and ×.
  Changes save immediately and every other surface repaints on its next paint.
- The normal list rows only open the folder; management lives on the page.

### Settings

Existing nested object keeps the lists (upgrade-safe):

```json
"folderPanel": {
  "enabled": false,
  "favourites": ["D:\\Work\\Clients"],
  "favouriteDisplay": {
    "D:\\Work\\Clients": { "panel": true, "globalSearch": false }
  },
  "history": ["D:\\Work\\Audit FY25-26"]
}
```

New nested object:

```json
"globalSearch": {
  "enabled": true,
  "shortcut": "double-ctrl",
  "showHistory": true
}
```

Recent list (root level; omitted while empty so an untouched file stays byte-identical):

```json
"globalSearchRecent": [
  { "path": "C:\\Work\\GST", "isFolder": true, "opens": 3, "lastOpenedMs": 1763100000000 }
]
```

Shared keyword pair (root level, used by Global Search **and** the Explorer popup):

```json
"searchKeywords": {
  "folder": "folder:",
  "file": "file:"
}
```

- `searchKeywords` defaults to `folder:` / `file:` when missing; the factory pair is omitted so an
  untouched file stays byte-identical. Each word is one run of 1–12 letters/numbers plus the
  trailing colon; the colon is added automatically; the two words must differ; an invalid pair
  falls back to the factory words.

- `globalSearch.showHistory` defaults to `true` when missing; an entry missing from `favouriteDisplay` is shown
  in both surfaces, so an existing file looks exactly as it does today. An old section-level
  `showFavourites` is read once and applied to the existing entries, then never written again.
  An old `folderPanel.showHistory` key is ignored: the Open/Save folder panel always shows History
  while the panel feature is ON, and the key is dropped on the next save (owner decision 2026-11-14).
- `globalSearchRecent` is the `@recent` list. Its settings page has a **Recent** group and a
  **Clear recent** row: with items it reads `Forget the files and folders remembered by @recent.
  History stays.`; empty it reads `Nothing is remembered by @recent. History stays.` and the button
  is disabled. Clear empties only this array and saves at once — never History, Favourites,
  aliases, exclusions, or any file on disk.
- `globalSearch` defaults to on (the owner asked for this feature). The factory-default object is
  NOT written: the `globalSearch` object appears in `settings.json` only once any field differs
  from the factory value, so an untouched file stays byte-identical.
- History records while **either** surface is enabled; with both off nothing is recorded or saved.

### Folder aliases (addendum — full contract in `docs/Folder-Aliases-Logic.md`)

An **@alias** typed as the FIRST word of the box limits the search to that alias's folder.
`@od gst` is recursive; `@od~ gst` is that folder's own files and folders only. Nothing after the
first word is ever read as an alias, so `gst @od` stays an ordinary search.

- The whole typed query turns green (`EngineStatusRunning`) while the first word matches a saved
  alias **and** that folder exists. The box is one plain text field, so the whole text is green.
- An unknown or invalid `@word` is an ordinary search word in the normal colour — never a refusal.
- A saved alias whose folder is gone keeps the scope (Favourites and History stay hidden) but paints
  the card `The folder for @od was not found.`, keeps the normal colour, and sends no query.
- A bare `@od` (or `@od~`) is a jump: green, card `Type what to find in OneDrive, or press Enter to
  open the folder.`, no query; Enter opens the folder like a folder row and closes Global Search.
  A keyword alone is still a real search (`@od file:` lists files under the alias).
- A live scope always hides Favourites and History (including the Favourites manage header).
  `folder:` / `file:`, the standalone `~` name-only marker, exclusions, the disk-query settle, ranking, and
  the visible limit all behave exactly as they do without an alias.
- Aliases are Global Search only: the Explorer popup, the Open/Save dialog search, and the folder
  panel never understand `@od`.
- Management lives at Global Search settings → **Folder aliases** → **Manage…**, on the same page
  chrome as Favourites and Excluded folders (Back returns to settings). Add takes an alias and an
  existing folder; every action saves immediately and applies to the next query.
- An **i** button sits beside **Manage…** on that row: it reveals a compact rules card comparing a
  folder alias with a snippet trigger (starts with `@`, allowed characters, length, case, extra
  `@`, trailing `~`, examples). It is a toggle on the settings page — nothing is saved, and the
  card survives a repaint until it is closed or Global Search closes.
- Persistence: root `folderAliases` array, `[{"alias":"od","path":"D:\\OneDrive"}]`; an empty list
  omits the key, so an untouched file stays byte-identical.
- Nothing about an alias or its folder path is ever logged.

## Four shadow paths

| Path | What the owner sees |
|------|---------------------|
| 1. Happy | Shortcut opens Global Search; pins, History, then disk matches; Enter navigates and closes. |
| 2. Blank input | Empty box shows Favourites + History only; no Everything query is sent. |
| 3. Zero/boundary | No pins, no History, nothing on disk → one card: `No folders yet — click the sliders button to manage favourites.` A single character searches. The 100-row cap (default 20) and 8-word cap hold. |
| 4. Upstream error | Everything stopped/failing → local lists remain, footer says whole-disk search needs Everything. Shortcut unavailable → plain settings message, Global Search still opens from tray/lens. Navigation failure → new Explorer window; if that fails, `Could not open that folder.` |

## Flowchart

```mermaid
flowchart TD
  A[Owner presses the shortcut] --> B{Global Search enabled and shortcut available?}
  B -- No --> Z[Nothing happens; tray/lens still open Global Search]
  B -- Yes --> C{Global Search already open or recorder open?}
  C -- Yes --> D[Ignore]
  C -- No --> E[Close any live Explorer search session]
  E --> F[Show Global Search centred on the mouse monitor]
  F --> G[Search box focused]
  G --> H{Text empty?}
  H -- Yes --> I[Show Favourites then History]
  H -- No --> J[Filter Favourites and History instantly]
  J --> K[Ask Everything for files and folders on the whole disk]
  K --> L[Merge: Favourites, History, Search results without duplicates]
  I --> M{Up/Down + Enter, click, or Esc}
  L --> M
  M -- Enter / click --> N[Open in existing Explorer window, else new window]
  N --> O[Record in History, close Global Search]
  M -- Esc --> R[Close Global Search]
  M -- Click outside / focus loss (plain search screen only; never while settings, the recorder or a management page is open) --> R
  M -- Shortcut again --> R
```

## Walkthrough table (hard-coded expectations — use these literals in tests)

Fixture pins, in this order:
`D:\Work\Clients`, `D:\Work\GST Returns`, `D:\Work\Invoices 2026-27`

Fixture History entries, newest first:
`D:\Work\Audit FY25-26`, `D:\Work\GST Audit 2025-26`, `E:\Compliance\GST Notices`,
`D:\Work\Clients`, `F:\Archive\GST Returns 2025`

| # | Action | Exact expected result |
|---|--------|-----------------------|
| 1 | Fresh install, tap Ctrl twice (second tap within 400 ms) | Global Search opens, 1352 × 858, centred on the mouse monitor; `Favourites · 3`, `History · 5`; 0 disk queries sent. Tap Ctrl twice again: Global Search closes. |
| 2 | Press `Ctrl+C`, then `Ctrl+V` within 300 ms | Global Search does **not** open. |
| 3 | Tap Ctrl, wait 1 s, tap Ctrl | Global Search does **not** open. |
| 4 | Type `gst` | `Favourites · 1` = `GST Returns`; `History · 3` = `GST Audit 2025-26`, `GST Notices`, `GST Returns 2025`. For 150 ms the local lists are already filtered and the whole-disk area shows three grey skeleton rows with `Searching the whole disk…` in the footer; then `Search results` paints its name rows (`E:\Compliance\GST Reconciliation` among them) and any folder-path matches follow under `Also matching folder paths`. No path appears twice. |
| 5 | Press Down 4× then Enter on `E:\Compliance\GST Reconciliation` | If an Explorer window already shows exactly that folder it comes to the front, otherwise a new window opens there; Global Search closes; History becomes `E:\Compliance\GST Reconciliation`, `D:\Work\Audit FY25-26`, … (cap 20). |
| 6 | Open Global Search with no Explorer window in existence, Enter on a row | A new Explorer window opens at that folder. |
| 7 | Manage favourites → type `D:\Work\New Folder` (exists) → Add | `Favourites · 4`, new pin last with `PANEL ON`, `SEARCH ON`; folder panel shows it on its next render. |
| 8 | Manage favourites → type `D:\Nope` → Add | Plain message `That folder was not found.`; count stays 3. |
| 9 | ▲ on the last pin | It moves one row up; order persists after restart. |
| 10 | × on `D:\Work\Clients` | Row disappears; count 2; folder panel loses it too. |
| 11 | `PANEL OFF` on `D:\Work\GST Returns` | Open/Save panel shows `Favourites · 2`; Global Search still shows `Favourites · 3`. |
| 12 | Turn **History in Global Search** off | Global Search hides History; folder panel still shows History. |
| 13 | Settings → Change → press `Ctrl+Alt+Space` | Saved as `ctrl+alt+space`; Ctrl twice no longer opens; `Ctrl+Alt+Space` does. |
| 14 | Settings → Change → press `Ctrl` twice | Saved as `double-ctrl`; the chord stops working. |
| 15 | Settings → Change → press `A` (bare) | Refused: `Add Ctrl, Alt, Shift or Win to that key.` |
| 16 | Everything stopped, type `gst` | Favourites/History still filter; `Search results` section shows `Whole-disk search needs Everything x64 running.` |
| 17 | Delete Global Search switch from `settings.json` | Next start: Global Search on, shortcut `double-ctrl`, both lists shown; every favourite shows in both surfaces. |
| 18 | Corrupt `shortcut` value in `settings.json` | Next start: `double-ctrl`; one log line `Global Search.shortcut ... ok=fallback`. |
| 19 | Type `clients` | Search results include a folder under `D:\Work\Clients` whose own name does not contain `clients`; name matches stay above it, and no path appears twice. Type `~clients`: that path-only row disappears (names only). Type `~` alone: same screen as an empty box, 0 disk queries. |

## Out of scope (this build)

- The real Windows shell context menu (Open with, Send to, Cut, Delete, Rename, shell extensions).
- Ctrl+Shift+Enter (new Explorer window) and Ctrl+D (direct pin hotkey) — not chosen; pinning lives in the action menu.
- File rows in Favourites or History (those lists stay folders only).
- Renaming or moving the shared lists out of `folderPanel` (kept for upgrade safety).
- Windows 11 tab enumeration limits (the existing known issue).
- A second global shortcut.

## Internal AI note — pre-agreed test seams

- `Services/ShortcutGesture.cs` — parse / format / validate / is-refused.
- `Services/DoubleTapDetector.cs` — pure state machine: `Observe(vk, isDown, timestamp)` → fires
  only for a clean double tap within 400 ms, each tap held at most 300 ms; a key swallowed by the
  typing hook counts as a key press.
- `Services/GlobalSearchSettings.cs` — `Read` / `MergeSavedJson` / defaults.
- `Services/GlobalSearchQuery.cs` — `Build(words)` → Everything text (both kinds, keyword macro, no `parent:`).
- `Services/GlobalSearchFilter.cs` — sections, local matches, merge + dedupe, counts, keyword kind.
- `Services/SearchKindWords.cs` — current/saved keyword pair, normalise/validate/apply/read/merge.
- `Services/GlobalSearchController.cs` — fake view + fake search + fake navigator; lifecycle,
  stale guards, history gating, row actions, keyword save.
- `Services/ShellProperties.cs` — native Properties dialog (one Shell call).
- `UI/GlobalSearchWindow.xaml(.cs)` — render only; file glyph and the keyword boxes are
  render-tested; controller tests pin the action-menu entries.

## Slice plan (each ≤ 3 production files)

1. Shortcut gesture + double-tap detector (+ tests).
2. Settings: shared-list switches + `globalSearch` object (+ tests).
3. Global shortcut service (chord via `RegisterHotKey`, double-tap via the private listener
   thread; repair on resume; never swallows keys).
4. Global Search query + filter (pure, + tests).
5. Global Search controller + view interface (+ fake-based tests).
6. Global Search window + theme tokens (+ render tests).
7. Composition: lens row, tray menu, history gate, session hand-off, shortcut recorder.
8. Docs/ledger update + owner click-through on the real Release exe.
