# Feature: Path Search in Global Search (`~`)

**Tool Mode:** Office Workflow (folder search)
**Status:** DRAFT — Awaiting Owner Approval
**Captured:** 2026-11-12 from the owner request and owner answers (whole-query marker;
pinned/recent behaviour unchanged).

## 0. Settled Domain Terms (synced to `docs/GLOSSARY.md`)

- **Folder name:** the last segment of a folder path (`Clients` in `D:\Work\Clients`).
- **Full path:** the whole folder path, including the folder name.
- **Path search (`~`):** a `~` anywhere in the Global Search box switches the **whole**
  typed query to also match anywhere in the full path. The `~` itself is only the marker
  and is never matched.

## 1. Inputs & Triggers

- **Surface (owner decision 2026-11-12):** the Global Search window only. The Explorer
  type-to-search popup and the Open/Save folder panel are unchanged.
- **Who / what triggers this:** the owner typing in the Global Search box.
- **Required inputs:** none.
- **Marker:** `~` anywhere in the box. Multiple `~` are allowed and all are ignored.
- **Unchanged limits:** 8 words, `Max results`, 300 ms disk debounce, folders only.

## 2. Core Business Rules & 4-Path Data Flow

1. **Whole-query marker.** A `~` anywhere in the box turns path matching on for the
   whole query, not for the one word it touches.
2. **The marker is never matched.** Every `~` is removed before matching; a word that
   becomes empty is dropped. A box containing only `~` (or `~` plus spaces) behaves
   exactly like an empty box.
3. **Words keep AND semantics.** Every typed word must be found somewhere in the
   folder's full path. A word may land in the name or in any parent folder segment.
4. **Name matches rank first.** Rows whose folder name matches keep today's ranking
   tiers. Folders matched only through a parent folder sit below every name match,
   then alphabetically (deterministic full-path tiebreak).
5. **Pinned & recent stay as today.** They already match over the full path; they
   receive the marker-stripped text, so `~` never becomes a literal character there.
6. **Without `~`, nothing changes.** The whole-disk Search results section stays
   folder-name-only.
7. **No duplicate rows.** The existing favourites/recent/disk de-duplication is
   unchanged; a path-only disk match never repeats a visible pinned or recent row.
8. **Wildcards stay Everything-owned.** `*` and `?` pass through in both modes; the
   client never re-implements globbing.
9. **Discoverability (proposed copy).** The empty-box placeholder becomes
   `Search folders… · ~ also matches the path`.
10. **No new logging.** Query text and folder paths are still never logged.

### 4-Path Shadow Data Check

- **Path 1 (Normal):** typing `~clients` finds `D:\Work\Clients\2025 Returns`
  (folder name `2025 Returns`) below any name match; typing `gst` behaves exactly as
  today.
- **Path 2 (Blank):** empty box unchanged. `~` alone = empty box: no disk query, the
  two local lists unfiltered.
- **Path 3 (Zero / boundary):** 8 words with repeated `~`; `~gst*` (wildcard word);
  nothing matches → the existing empty card, never an error. Caps still hold.
- **Path 4 (Upstream error):** Everything stopped or the query fails → the local
  lists still filter and the footer keeps today's message. `~` affects only the disk
  section, never a local row.

## 3. Materiality Filter

- **Bucket 1 — Hard Enforce (code + tests):**
  - `~` is never matched literally, in any of the three sections.
  - Without `~`, the disk section stays name-only.
  - Name matches always rank above path-only matches.
  - No duplicate rows; the 50-row and 8-word caps hold.
  - Global Search OFF stays inert (the box never exists, no query is sent).
  - No query text or folder path in the log.
- **Bucket 2 — Soft Warning:** none needed for this feature.
- **Bucket 3 — Owner responsibility (guide only):**
  - When to use `~` versus a folder-name word.
  - Spelling of path segments (partial segments behave like every other contains-match).
  - `~` does **not** mean the Windows home folder.

## 4. Out of Scope (not built in this task)

- The Explorer type-to-search popup and the Open/Save folder panel (owner decision
  2026-11-12). The folder panel already matches the full path; Explorer search stays
  folder-scoped and name-only. `~` is a Global Search marker only.
- Per-word path qualification (`gst ~2025` meaning only `2025` searches the path).
- Home-folder expansion (`~/Documents`).
- Regex, content search, a new settings toggle, search history, or path-match
  highlighting.
- Changing the pinned/recent matching rule (owner confirmed: keep as today).

## 5. Workflow Diagram

```mermaid
flowchart TD
    Start(["Owner types in Global Search"]) --> Marker{"Does the box contain ~ ?"}
    Marker -- "No" --> Name["Disk search: folder name only (today)"]
    Marker -- "Yes" --> Strip["Remove every ~ ; drop empty words"]
    Strip --> Empty{"Any words left?"}
    Empty -- "No" --> Blank["Same as empty box: local lists only, no disk query"]
    Empty -- "Yes" --> Local["Pinned/Recent: filter over full path with stripped text"]
    Local --> Disk["Everything: folders only, match full path, AND across words"]
    Disk --> Rank["Name matches first, path-only matches below, alphabetical"]
    Name --> Rank
    Rank --> Done(["Sections: Favourites, Recent, Search results (no duplicates)"])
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
| 1 | `gst` | Unchanged. Search results are name-only: `E:\Compliance\GST Reconciliation` appears; `D:\Work\GST Returns\Notices 2026` does **not**. |
| 2 | `~gst` | Search results show name matches first (`E:\Compliance\GST Reconciliation`), then path-only `D:\Work\GST Returns\Notices 2026`. No row appears twice. |
| 3 | `~clients` | Search results include `D:\Work\Clients\2025 Returns` even though its folder name is `2025 Returns`. The pinned `D:\Work\Clients` row still appears exactly once. |
| 4 | `~` | Same screen as an empty box: `Favourites · 3`, `History · 5`; 0 disk queries sent. |
| 5 | `~work 2025` | Only folders whose full path contains both `work` and `2025` (e.g. `D:\Work\Clients\2025 Returns`). A path containing only one of the words does not appear. |
| 6 | `~GST` | Same rows as `~gst` (case-insensitive). |
| 7 | `~gst*` | The wildcard word is passed to Everything and is not re-globbed client-side, exactly as today. |
| 8 | `gst~2025` | The marker is stripped inside the word → the literal word `gst2025` is searched in paths (documented boundary). |

## 7. Internal AI Handoff Contract (owner can ignore)

- **Pre-agreed test seams:**
  - `Services/GlobalSearchQuery.cs` — single marker owner: `Parse` → path mode + words;
    `Build` emits the Everything text from the stripped words.
  - `Services/SearchResultRanker.cs` — path-aware tiers: name tiers unchanged; path-only
    rows after them.
  - `Services/GlobalSearchFilter.cs` — local lists receive the marker-stripped text.
  - `Services/EverythingGlobalSearchSource.cs` — passes `matchPath` from the parsed
    query.
- **Planned vertical slices (≤ 3 production files each):**
  1. `GlobalSearchQuery` marker owner + tests.
  2. `SearchResultRanker` path tiers + tests.
  3. Disk source `matchPath` + controller/filter stripped text + tests.
  4. Docs (`Global-Search-Spec.md`, `AI_LEDGER.md`, `CURRENT_STATE.md`) + full gate.
