# IMPLEMENTATION PLAN — Audit findings F-001…F-014

> Snapshot of the 2026-09-12 audit plan. F-008's `parent:` wording is historical. Current same-folder search is the open-folder read in `AI_LEDGER.md`.

Source: full-application audit (2026-09-12). Owner intent: fix all known issues/gaps
following `clean-maintainable-code` (smallest valid change, reuse siblings, SSOT,
no new dependencies, tests with every behaviour change).

## Fix table

| Fix ID | Problem / Fix | Root Cause | Priority | Risk | Effort | Files | Deps | Verification |
|---|---|---|---|---|---|---|---|---|
| F-001 | Stale *error* overwrites current results → apply the same 4-condition currency guard (`IsVisible`/`IsCurrent`/HWND/query) to the `catch` paint; log `ResultStale` on discard | R-A guard asymmetry | P0 | Low | XS | `SearchOrchestrator.cs`, `StaleOrderingTests.cs` | None | New regression test (superseded failure discarded) |
| F-002 | `ParkEmptyQuery` doesn't cancel in-flight work → cancel CTS + bump tracker (same rule as `CancelSession`) | R-A | P2 | Low | XS | `SearchOrchestrator.cs`, tests | With F-001 | Park-while-inflight test |
| F-003 | `SelectFirst/Last` lack `_sessionActive` guard → add it (sibling: `MoveSelection`) | R-B | P3 | Low | XS | `SearchOrchestrator.cs`, tests | None | Idle Home/End test |
| F-004 | Win11 multi-tab Mode B resolves tab 1 — **NO code change**: owner decision 2026-09-12 keeps fail-closed first-tab; research parked (`docs/Win11-Explorer-Tabs-Known-Issue.md`). Action = document as accepted limitation; keep `TitleMatchesTab` (Mode A) + its tests | R-B | P1 (docs) | Low | XS | `docs/*`, `AI_LEDGER.md` | None | Doc review; live spike stays parked |
| F-005 | Same-name file+folder collision (mirror keys on filename) — **NO behaviour change**: `Folder.ParseName` needs a live COM proof for any full-path key. Action = keep ledger debt #6, document | R-B | P2 (docs) | Low | XS | `AI_LEDGER.md` | None | — |
| F-006 | `SelectInExplorer` ignores HWND — primary path already preserves the window; `/select` is last-resort fallback. Action = clarify contract comment only | R-B | P2 | Low | XS | `ExplorerSelectionService.cs` | F-008 | Review |
| F-007 | Dead `MetaText` passthrough (never bound in XAML) + wrong comment → remove member, fix comment. `TypeLabel` service stays (tested API) | — | P3 | Low | XS | `UI/SearchPopup.xaml.cs` | None | Build + render tests |
| F-008 | Docs contradict shipped app → reconcile scope (`parent:` direct-children WINS, P0-08 corrected), path display, Backspace-park, activation, query-line position, TDD §7.3 self-contradiction, matrix rows 11/21, ledger contract pointer | R-C | P1 | Low | S | `docs/TEST-PLAN.md`, `docs/TDD.md`, `docs/BRD.md`, `docs/Listary-Behaviour-Matrix.md`, `AI_LEDGER.md` | After F-009 | Review-only |
| F-009 | 23 modified + 8 untracked (incl. 579-line `EverythingHostService.cs`) → checkpoint. **Needs explicit owner approval to commit** — not done by agent unasked | R-D | P0 (process) | Low | XS | git tree | First | `git status` clean |
| F-010 | Hygiene: dispose CTS in `CancelSession`; document F&F-by-design, hot-path `Probe`, unbounded `ExtensionCache`, free-string log `where` as accepted | — | P3 | Low | XS–S | `SearchOrchestrator.cs`, ledger | With F-001/002 | Build + suite |
| F-013 | Live-Everything suite flakes/env-gated → quarantine protocol (idle window, state-waits, retry) documented; no untestable infra change made | R-D | P1 | Low | S | `docs/TEST-PLAN.md` note | After F-009 | Next idle-window run |
| F-014 | Soak/stress, classifier E/F/I, DPI/pixel, latency evidence outstanding → scheduled protocol, not code | R-D | P1 | Low | M–L (time) | Harness/scripts/docs | After F-001/004/008 | Live runs |

## Root causes (fix once)

- **R-A — Asymmetric currency guarding** (F-001, F-002): every popup mutation from an
  async continuation must pass the 4-condition guard; every state reset
  cancels/invalidates. Fixed once in `RunGuardedAsync` + `ParkEmptyQuery`.
- **R-B — HWND-identity fragility under modern Explorer** (F-003…F-006): fixed where
  provable locally (guards, comments); COM-shape changes (tabs, ParseName keys)
  stay parked until a live spike proves them — no guessing at the COM boundary.
- **R-C — Two doc generations checked in together** (F-008): one reconciliation pass;
  rule going forward = shipped behaviour wins, stale sections marked SUPERSEDED.
- **R-D — Verification debt is environmental** (F-009, F-013, F-014): unit coverage is
  green; everything outstanding needs a real desktop + indexed Everything.

## Execution order

**Phase A** — F-009 (owner commit) → F-001 + F-002 + F-003 + F-010 (one area, one
review) → tests. **Phase B** — F-004/F-005/F-006 documentation (no locator change).
**Phase C** — F-008 reconciliation. **Phase D** — F-007 + comment hygiene.
**Phase E** — F-013/F-014 live protocol on the next idle window.

## High-risk warnings

None. No 🔴/🟡 code change ships here: the only Medium-risk item (tab locator) is
explicitly **not changed** per the parked owner decision. Blast radius of the code
diff is `SearchOrchestrator` (guarded async paths, covered by 36+ ordering tests)
plus one dead-member removal in the popup view-model.
