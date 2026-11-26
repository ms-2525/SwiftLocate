# Feature: Path Matching in Global Search (default) and the `~` name-only marker

**Tool Mode:** Office Workflow (folder search)
**Status:** BUILT — shipped 2026-11-15 (marker inverted by owner decision 2026-11-15)
**Captured:** 2026-11-12 as a `~`-turns-path-on feature; **inverted 2026-11-15**:
path matching is now the DEFAULT and `~` turns it OFF (names only). Pinned/recent
behaviour unchanged.

## 0. Settled Domain Terms (synced to `docs/GLOSSARY.md`)

- **Folder name:** the last segment of a folder path (`Clients` in `D:\Work\Clients`).
- **Full path:** the whole folder path, including the folder name.
- **Path matching:** the disk query matches every typed word anywhere in the row's
  full path (its own name and every parent folder segment). This is the **default**
  for Global Search.
- **Name-only marker (`~`):** a `~` anywhere in the Global Search box switches the
  **whole** typed query to the row's own NAME only. The `~` itself is only the marker
  and is never matched.

## 1. Inputs & Triggers

- **Surface (owner decision 2026-11-12):** the Global Search window only. The Explorer
  type-to-search popup and the Open/Save folder panel are unchanged.
- **Who / what triggers this:** the owner typing in the Global Search box.
- **Required inputs:** none — path matching needs no marker.
- **Marker:** `~` anywhere in the box turns the whole query name-only. Multiple `~` are
  allowed and all are ignored.
- **Unchanged limits:** 8 words, `Max results`, the disk-query settle window, files and
  folders unless a kind word is typed.

## 2. Core Business Rules & 4-Path Data Flow

1. **Path matching is the default.** With no marker, every typed word may match
   anywhere in the row's full path — its own name or any parent folder segment.
2. **`~` is a whole-query name-only marker.** It turns path matching off for the
   whole query, not for the one word it touches.
3. **The marker is never matched.** Every `~` is removed before matching; a word that
   becomes empty is dropped. A box containing only `~` (or `~` plus spaces) behaves
   exactly like an empty box.
4. **Words keep AND semantics.** Every typed word must be found somewhere the query
   allows. A word may land in the name or in any parent folder segment (default), or
   in the name only (`~`).
5. **Name matches rank first (strict AND).** Every typed word must match
   somewhere the query allows. Rows whose **own name** holds every word rank
   above every row reached only through a parent folder. Inside the name band
   the order is: name equals the phrase → name starts with it → the phrase
   starts a word (after a space, `-`, `_`, `.`, or a camel hump) → the phrase
   is contained → every word in order → every word in any order (owner change
   2026-11-16: no `some-words` tier — `swift .exe` no longer keeps
   `Rebuild-SwiftLocate.cmd`). Inside one tier the **earliest match
   wins**: the file actually called `X` sits above a file with `X` buried in
   the middle of its name (owner report 2026-11-16: `MonitorManager.exe` was
   painted under `…_Everything_monitormanager.exe_-_Everything.png`), then the
   **clean name**: when one name is the other plus trailing noise, the short
   one leads — the real folder `FinancialStatementsApp` above
   `.grok\…\financialstatementsapp-01a84ce0` (owner report 2026-11-25). That
   key fires **only** on a prefix chain, so unrelated names keep plain
   alphabetical order (raw name *length* was rejected: it reorders
   `publish.cmd` under `Publishing` and the documented GST tables). For
   `globalSearch.order` = `shortestPath`, the total path length then replaces
   the alphabetical fallback; and only
   then alphabetical. Inside the path band the order is
   phrase → same order → any order, and then the match **nearest the row's own
   name** wins (fzf's `pathname` tiebreak: `…\ShareX\Screenshots` beats
   `…\ShareX\Screenshots\2026-03`), then the earliest match position, then
   alphabetical with a full-path tiebreak. **Closeness is a numeric ladder**
   (owner definition 2026-11-22), the count of folder separators between the
   end of the matched text and the end of the row's path:
   **0** = the match is inside the row's own name (also what a folder row
   scores when the match IS its name), **1** = the immediate parent folder,
   **2** = the grandparent, and one more per level further up
   (`…\Report\Sub\Deeper\file` scores 3). It measures the distance from the
   match to the NAME, not the absolute depth of the row, so `C:\A\Report\file`
   and `C:\A\B\C\Report\file` both score 1; the extra folders sit before the
   match and are not counted. A trailing separator is ignored, so
   `…\Report\` and `…\Report` are the same row and the cosmetic backslash never
   costs a rank. A multi-word match is graded by the LAST word found. The path
   band is fetched as the
   engine's **whole answer** (the same 50,000-row ceiling as the name band), not
   a multiple of the visible rows: Everything returns it name-sorted, so a
   smaller cut can end before the nearest-to-name row (owner report 2026-11-17:
   `vsr papa office` hid the `VSR` folder itself under 340 alphabetically
   earlier descendants such as `01…`, `.git` and `2025-26`). The same
   whole-answer rule applies to a `~` name-only box and an `@alias` scope: their
   one engine call is the band the ranker orders. Only a keyword-only box
   (`file:` / `folder:` with no word) keeps the 4 × visible fetch, because its
   answer is already alphabetical and nothing is re-ordered after it.
6. **Used rows lead their band (owner decision 2026-11-15).** Inside the name
   band: the rows whose path the owner already opened from Global Search (the
   ranked Recent list, count → newest → path) come first, then the name matches
   he has never opened in relevance order. Inside the path band: exactly the
   same rule — opened the most, then most recently opened, then the normal path
   order. The bands themselves never mix: no row that matches only through its
   folder path can rise above a row whose own name matches (owner confirmed
   2026-11-15). A used path is also always put in the candidate pool, because the
   disk answer is alphabetical and truncated — a buried name would otherwise
   never reach the ranker at all (owner report 2026-11-15: their own
   `publish.cmd` was invisible under hundreds of `publish` folders); see
   `docs/Recent-Logic.md` rule 16.
7. **Pinned & History stay as today.** They already match over the full path; they
   receive the marker-stripped text, so `~` never becomes a literal character there.
8. **A scoped alias keeps its own scope.** `@od gst` is recursive and the word may
   match a folder name underneath `D:\OneDrive`; `@od ~gst` is that same scope with
   names only. `@od~` (direct-only) is always name-only, because the scope path can
   never satisfy a word. The scope folder's own name is never a match.
9. **No duplicate rows.** The existing favourites/recent/disk de-duplication is
   unchanged; a path-only disk match never repeats a visible pinned or history row.
10. **Wildcards stay Everything-owned.** `*` and `?` pass through in both modes; the
    client never re-implements globbing.
11. **Discoverability.** The empty-box placeholder reads
    `Search files and folders… · ~ matches names only`, and the Features card says
    "every word also matches the folders in a row's path. Put ~ anywhere in the box to
    match names only."
12. **No new logging.** Query text and folder paths are still never logged.

### 4-Path Shadow Data Check

- **Path 1 (Normal):** typing `clients` finds `D:\Work\Clients\2025 Returns` (folder
  name `2025 Returns`) below every name match; typing `~clients` shows only rows whose
  own name contains `clients`.
- **Path 2 (Blank):** empty box unchanged. `~` alone = empty box: no disk query, the
  two local lists unfiltered.
- **Path 3 (Zero / boundary):** 8 words with repeated `~`; `~gst*` (wildcard word);
  nothing matches → the existing empty card, never an error. Caps still hold.
- **Path 4 (Upstream error):** Everything stopped or the query fails → the local
  lists still filter and the footer keeps today's message. The marker affects only the
  disk section, never a local row.

## 3. Materiality Filter

- **Bucket 1 — Hard Enforce (code + tests):**
  - `~` is never matched literally, in any of the three sections.
  - With no marker the disk section matches the full path; with `~` it is name-only.
  - Name matches always rank above path-only matches.
  - A scoped alias never matches the scope folder's own path.
  - No duplicate rows; the 50-row and 8-word caps hold.
  - Global Search OFF stays inert (the box never exists, no query is sent).
  - No query text or folder path in the log.
- **Bucket 2 — Soft Warning:** none needed for this feature.
- **Bucket 3 — Owner responsibility (guide only):**
  - When to use `~` (a name-only search) versus leaving it out (the default path
    search).
  - Spelling of path segments (partial segments behave like every other contains-match).
  - `~` does **not** mean the Windows home folder.

## 4. Out of Scope (not built in this task)

- The Explorer type-to-search popup and the Open/Save folder panel (owner decision
  2026-11-12). The folder panel already matches the full path; Explorer search stays
  folder-scoped and is unchanged. `~` is a Global Search marker only.
- Per-word path qualification (`gst ~2025` meaning only `2025` searches the name).
- Home-folder expansion (`~/Documents`).
- Regex, content search, a new settings toggle, search history, or path-match
  highlighting.
- Changing the pinned/history/recent matching rule (owner confirmed: keep as today).

## 5. Workflow Diagram

```mermaid
flowchart TD
    Start(["Owner types in Global Search"]) --> Marker{"Does the box contain ~ ?"}
    Marker -- "No (default)" --> Path["Disk search: words match the full path<br/>(name or any parent folder)"]
    Marker -- "Yes" --> Strip["Remove every ~ ; drop empty words"]
    Strip --> Empty{"Any words left?"}
    Empty -- "No" --> Blank["Same as empty box: local lists only, no disk query"]
    Empty -- "Yes" --> Name["Disk search: NAME only"]
    Path --> Rank["Name matches first, then path-only rows<br/>nearest-name match first; used rows on top"]
    Name --> Rank
    Local["Pinned/History: filter over full path with stripped text"] --> Rank
    Rank --> Done(["Sections: Favourites, History, Search results (no duplicates)"])
```

## 6. Concrete Walkthrough Table (hard-coded expectations — use these literals in tests)

Fixture pins, in this order:
`D:\Work\Clients`, `D:\Work\GST Returns`, `D:\Work\Invoices 2026-27`

Fixture History entries, newest first:
`D:\Work\Audit FY25-26`, `D:\Work\GST Audit 2025-26`, `E:\Compliance\GST Notices`,
`D:\Work\Clients`, `F:\Archive\GST Returns 2025`

Extra disk fixture folders:
`E:\Compliance\GST Reconciliation` (name match),
`D:\Work\GST Returns\Notices 2026` (path-only match for `gst`),
`D:\Work\Clients\2025 Returns` (path-only match for `clients`).

| # | Typed | Expected result |
|---|-------|-----------------|
| 1 | `gst` | **Default path search.** Search results show the name match first (`E:\Compliance\GST Reconciliation`), then path-only `D:\Work\GST Returns\Notices 2026`. |
| 2 | `~gst` | **Name-only.** Search results show `E:\Compliance\GST Reconciliation` only; `D:\Work\GST Returns\Notices 2026` does **not** appear. |
| 3 | `clients` | Search results include `D:\Work\Clients\2025 Returns` even though its folder name is `2025 Returns`. The pinned `D:\Work\Clients` row still appears exactly once. |
| 4 | `~` | Same screen as an empty box: `Favourites · 3`, `History · 5`; 0 disk queries sent. |
| 5 | `work 2025` | Only rows whose full path contains both `work` and `2025` (e.g. `D:\Work\Clients\2025 Returns`). A path containing only one of the words does not appear. |
| 6 | `GST` | Same rows as `gst` (case-insensitive). |
| 7 | `~gst*` | The wildcard word is passed to Everything and is not re-globbed client-side, exactly as today, and the query is name-only. |
| 8 | `gst~2025` | The marker is stripped inside the word → the literal word `gst2025` is searched in names only (documented boundary). |
| 9 | `@od gst` | Recursive scope, path matching: a row under `D:\OneDrive\GST Folder` is a hit even when its own name has no `gst`. |
| 10 | `@od ~gst` | Same scope, names only: that `GST Folder` row disappears. `@od~` stays name-only either way. |

## 7. Internal AI Handoff Contract (owner can ignore)

- **One owner per rule:**
  - `Services/GlobalSearchQuery.cs` — single marker owner: `Parse` → `PathSearch`
    (`true` unless a `~` was typed) + words; `Build` emits the Everything text.
  - `Services/SearchResultRanker.cs` — tiers, path proximity, and the shared
    `NameTierOf`.
  - `Services/EverythingGlobalSearchSource.cs` — two flags: `engineMatchPath` (what
    Everything is told; always false for a scoped alias) and `rankMatchPath` (what the
    ranker may keep), plus the two-band fetch: the name band first (`matchPath: false`),
    then the path band (`matchPath: true`) as the engine's whole answer up to the
    50,000-row ceiling. A ranked single call (`~` / `@alias`) asks for the same whole
    answer; only a keyword-only box keeps `CandidateBudget`'s 4× visible fetch.
  - `Services/SubfolderQueryBuilder.cs` — recursive scope, `pathSearch` true = the word
    may match a folder name, false = name-only (`path:"<root>*"` scope + plain words).
  - `Services/GlobalSearchFilter.cs` — local lists receive the marker-stripped text;
    `usage` puts already-opened paths first.
- **Tests:** `GlobalSearchQueryTests`, `EverythingGlobalSearchSourceTests`,
  `FolderAliasWalkthroughTests`, `SearchResultRankerTests`, `SubfolderRankerTests`,
  `GlobalSearchFilterTests`, `GlobalSearchControllerTests`.
