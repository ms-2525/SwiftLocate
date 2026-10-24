# Listary Behaviour Reference Matrix

**Version:** 1.0
**Date:** 2026-09-09
**Status:** Screenshot-only baseline. No live Listary observation has been performed.

## Reference constraints (read first)

- The ONLY Listary reference is `assets/listary-reference.png`: one static frame of an
  Explorer window (`UserData` folder, 6 items, `listary_log.log` selected) with a Listary
  popup visible at the bottom and the query `listary` typed.
- Listary is NOT installed in this environment (owner decision 2026-09-09: do not install).
- This matrix is a UX reference only. It is not a source-code or implementation reference.
- Nothing here is copied from proprietary Listary code or implementation.

## Labels

- **OBSERVED** — directly visible in the screenshot.
- **SPECIFIED** — required by our BRD/TDD v2.0 (not seen in the screenshot).
- **IMPLEMENTATION DECISION** — our own V1 design choice (owner-approved where noted).
- **UNVERIFIED** — cannot currently be established; must not be treated as fact.

## Matrix

| # | Behaviour | Screenshot evidence | BRD/TDD requirement | Label | Our V1 target |
|---|---|---|---|---|---|
| 1 | First character starts search | Popup visible with query `listary`; trigger keystroke itself not visible | FR-004: printable char in eligible file-list context starts session | SPECIFIED (trigger instant UNVERIFIED) | Printable char in file list starts session; exact debounce TBD by testing |
| 2 | Popup docks at bottom of Explorer | Popup spans bottom area of Explorer, overlapping content above status bar | FR-016: positioned relative to active Explorer window | OBSERVED (position) | Bottom-docked to active Explorer rect, clamped to work area |
| 3 | Popup horizontal placement/width | Popup occupies right ~60% of Explorer width, right edge near Explorer right edge | FR-016/FR-017/FR-018 | OBSERVED (one frame only) | Bottom-right of Explorer; exact width rule UNVERIFIED, will measure |
| 4 | Query line at bottom of popup | `listary` text with magnifier icon at popup bottom | UX-004 hierarchy | OBSERVED | Query at bottom (starter currently has it at TOP — must change, Step 12) |
| 5 | Results listed above query | 8 result rows above the query line | FR-012 presentation | OBSERVED | Results above query line |
| 6 | Result row content: icon + name, NO path | Listary shows icon, prominent name, grey truncated path; owner prefers name only | UX-005 (icon, filename; path intentionally hidden) | OWNER OVERRIDE 2026-09-10 | Icon + name only; path still used internally (Enter, selection mirror) but never displayed |
| 7 | Accelerator labels Ctrl+1..Ctrl+9 | Right-aligned `Ctrl+1` … `Ctrl+8` visible per row | Not in BRD/TDD | OBSERVED | UNVERIFIED whether to adopt; V1 keeps Up/Down + Enter, no Ctrl+number commitment |
| 8 | Top result visually selected | First row (`listary_log.log`) highlighted light blue/grey | UX-005 selection visibility | OBSERVED | First result pre-selected and obviously highlighted |
| 9 | Repeated/fast typing | Not visible (single frame) | FR-007/FR-008, PR-003 stale-result rejection | UNVERIFIED | Newest query always wins; stale results discarded (Step 8) |
| 10 | Slow typing / per-key updates | Not visible | FR-007 every query change updates results | SPECIFIED | SPECIFIED; timing targets per PR acceptance list |
| 11 | Backspace edits query | Not visible | FR-005, TEST-PLAN P0-03 | SPECIFIED | Backspace removes last char, refreshes; empty query PARKS in "Type to search", session stays (FR-011 airtight rule, owner 2026-09-10 — SUPERSEDES the pre-2026-09-10 closes-session rule) |
| 12 | Escape cancels/closes | Not visible | FR-006 | SPECIFIED | Esc ends session, hides popup, Explorer untouched |
| 13 | Enter activates | Not visible | FR-014 | IMPLEMENTATION DECISION (owner 2026-09-09) | Enter OPENS the selected item immediately; `/select` fallback only |
| 14 | Up/Down navigation (+wrap) | Not visible | FR-013, TEST-PLAN P0-06 | SPECIFIED | Down/Up moves selection, wraps; Home/End UNVERIFIED |
| 15 | Spaces / digits / punctuation in query | Query `listary` is plain lowercase; nothing else visible | FR-005, query-builder tests (TDD §11) | UNVERIFIED | Supported per TDD escaping matrix; must be tested, not assumed |
| 16 | No-result state | Not visible (8 results shown) | E2E-004: usable, no crash, clear empty state | SPECIFIED | SPECIFIED; visual design UNVERIFIED |
| 17 | One-result state | Not visible | Visual tests (one result) | SPECIFIED | SPECIFIED; visual UNVERIFIED |
| 18 | Many-result state + result limit | 8 rows visible; total count unknown | TDD §10 bounded count, configurable | OBSERVED (8 visible) | Bounded limit (50 visible; status "Showing the top 50" when more exist) |
| 19 | File vs folder result action | Rows include files (`.log`, `.exe`, `.docx`, `.DMP`, hero-screenshot) and one folder (`Listary`); action taken not visible | FR-014; file/folder distinction INT-004 | OBSERVED (icons differ) | Both listed; Enter opens either (folders open in Explorer) |
| 20 | Hidden items | Not visible | Listed in BRD §9 observation set | UNVERIFIED | Hidden files and folders stay out of the list, including Documents' My Music, My Pictures, and My Videos. System-only items stay listed |
| 21 | Duplicate names in different paths | Rows show same-name items (`Listary.Diagnostics.exe` ×3) distinguished by path | FR-012 path/context | OBSERVED (screenshot) | OWNER OVERRIDE 2026-09-10: name-only rows, no path line — duplicates distinguished by icon/pill only; same-name file+folder collision picks first match (known limitation, ledger debt #6) |
| 22 | Long names/paths | One row heavily truncated (`655f6daa…-p-108…`, `D:\output\…`) with ellipsis | P1-09/P1-10 | OBSERVED | Ellipsis truncation, no layout break |
| 23 | Multiple Explorer windows | One Explorer window visible | FR-019, E2E-007 | UNVERIFIED | Context always follows foreground Explorer; stale-window use is a defect |
| 24 | Explorer tabs | Not visible | TDD §6.3 tabs where supported | UNVERIFIED | Resolve visible tab's folder; tab-edge cases tested in hardening |
| 25 | Address bar focused | Address bar visible but not focused; typing target unknown | FR-023, E2E-011: must NOT intercept | SPECIFIED | SPECIFIED (fail-safe: do not intercept) |
| 26 | Native Explorer search box focused | Search box visible (`Search UserData`), not focused | FR-023, E2E-013 | SPECIFIED | SPECIFIED (fail-safe: do not intercept) |
| 27 | Rename mode | No rename in progress | FR-023, E2E-012 | SPECIFIED | SPECIFIED (fail-safe: do not intercept) |
| 28 | Context menu open | None visible | BRD §9 item 26 | UNVERIFIED | Treat as ineligible context (fail-safe) until proven otherwise |
| 29 | Navigation during active search | Not visible (static) | Recovery: Explorer navigation | UNVERIFIED | Re-resolve or end session; must not show stale-folder results |
| 30 | Window move/resize during search | Not visible | P1 window tests | UNVERIFIED | Reposition with Explorer; clamp to work area |
| 31 | Multi-monitor | One monitor visible | FR-017, second monitor at negative coords exists here | UNVERIFIED | Monitor-aware positioning from Explorer HWND (Step 12) |
| 32 | DPI scaling | Unknown (screenshot DPI unknown; this machine is 96 DPI) | FR-018 | UNVERIFIED | Per-monitor DPI awareness + tested at 100/125/150% (Step 12) |
| 33 | Explorer restart during search | Not visible | FR-020, E2E-008 | SPECIFIED | SPECIFIED: end session, hide popup, no crash, auto re-resolve |
| 34 | Everything restart/unavailable | Not visible | FR-006, US-10 | SPECIFIED | A normal open-folder name still lists. The need-x64 card is for a search that needs Everything (subfolders, or a name with * or ?). No crash |
| 35 | Popup dismissal (when it closes) | Popup open; close trigger not visible | UX-010, FR-006 | SPECIFIED (Esc) + UNVERIFIED (focus loss, click-away) | Esc + activation close it; click-away/focus-loss behaviour UNVERIFIED |
| 36 | Result activation target (same vs new window) | Explorer behind shows `listary_log.log` selected AND popup top result is the same file — suggests sync, mechanism unknown | FR-014b | IMPLEMENTATION DECISION (owner 2026-09-10): popup selection mirrored into Explorer native selection via Shell SelectItem (verified live); Enter opens what both sides show |
| 37 | Mouse: hover select / click / double-click | No cursor interaction visible | FR-015 | SPECIFIED (support mouse) + UNVERIFIED (exact gestures) | Single click selects, double click / Enter opens; hover-select UNVERIFIED |
| 38 | Focus theft (does popup take focus?) | Explorer file list still shows selection; popup shows query — focus owner indeterminate from pixels | UX-009: no focus theft unless required | UNVERIFIED | NOACTIVATE popup; Explorer keeps focus; verified by test, not by screenshot |
| 39 | Ranking/order of results | 8 rows in some order; sort key unknown (exact-name file first, then folder, then deep paths — could be match-quality or path-depth) | TDD §9.1a | IMPLEMENTATION DECISION (owner 2026-09-10): prefix match first, then alphabetical; client-side ranker over SDK order |
| 40 | Typing in non-Explorer apps | Not visible | FR-022, E2E-010 | SPECIFIED | SPECIFIED: zero interference (hook ignores non-Explorer foreground) |
| 41 | Query text styling | Lowercase `listary`, dark text on light popup, magnifier glyph at bottom-right of query row | UX-004 | OBSERVED (styling only) | Light popup, dark query text; exact theme TBD in visual pass (Step 12) |

## What this matrix does NOT establish

Timing, keystroke handling, focus ownership, dismissal triggers, ranking, multi-window,
tabs, DPI, and activation mechanics are UNVERIFIED. Where the screenshot is silent, the
BRD/TDD govern; where both are silent, we record an explicit IMPLEMENTATION DECISION and
test it — we do not present guesses as Listary behaviour.
