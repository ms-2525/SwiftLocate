# AUDIT REPORT — Explorer Type Search (SwiftLocate)

> Snapshot of 2026-09-12. Where this report says a same-folder search uses Everything `parent:` scope, that is no longer the default. Current behavior is `AI_LEDGER.md`: a normal name is read from the open folder.

**Date:** 2026-09-12 · **Auditor:** AI agent (audit-only pass) + implementation pass
**Scope:** entire application — claims, wiring, end-to-end behaviour
**Standard:** prove it, don't assume it. Code existence ≠ feature works.
**Working tree:** commit `7de8b68` (clean; all audit fixes committed)
**Status of findings:** code defects F-001/002/003/006/007/010 FIXED · docs F-008 FIXED ·
F-004/F-005 accepted limitations (owner-parked) · F-009 DONE (committed) ·
F-013/F-014 live protocol documented, runs outstanding

---

## 1. Executive Verdict

### 🟡 NOT FULLY VERIFIED — VERIFICATION GAPS

The codebase is sound and every known defect found by this audit is fixed,
proven by a clean build (0 warnings) and 457/460 automated tests. What keeps
this from 🟢 is not a known bug but missing *runtime proof*: no live Explorer
typing session, soak/stress run, or DPI/pixel matrix has been executed in this
environment, and the 3 remaining test failures are environment-indexing
timeouts (`ENVIRONMENT: Everything did not index … within 60s`), not app
failures. The pre-fix verdict was 🟠 (two HIGH defects: stale-error overwrite
F-001, plus docs/scope contradictions F-008); both are now fixed and
regression-tested, and the Win11 multi-tab behaviour (F-004) is an
owner-accepted fail-closed limitation, not a defect.

**Path to 🟢:** run the TEST-PLAN §9 live protocol on a quiet machine
(classifier E/F/I → DPI/pixel → 10k-file → 4h soak → Everything-restart),
then re-grade.

---

## 2. Method

1. Reconstructed the claims inventory from root `BRD.md`/`TDD.md` v2.0,
   in-repo `docs/BRD.md` v1.0 + 2026-09-10 owner deltas, `docs/TEST-PLAN.md`,
   `docs/Listary-Behaviour-Matrix.md`, `AI_LEDGER.md`, UI labels, and
   code-established contracts (48 claims, 12 groups).
2. Mapped the actual architecture (single process; `AppController` →
   hook → context → `SearchOrchestrator` → host/search → popup → selection).
3. Traced every claim USER ACTION → CONTROL → EVENT → STATE → SERVICE →
   RESULT → UI, separating Implemented / Wired / Functionally Correct /
   End-to-End Verified.
4. Matrixed cross-feature interactions; swept false-confidence patterns
   (`TODO`, dead handlers, `*V2` forks, swallowed errors, races).
5. Ran `dotnet build -p:Platform=x64 -warnaserror` and the full suite;
   fixed findings; re-ran; recorded Checked vs Not Checked honestly.
6. `code-review-graph` v2.3.8 graph built before and after edits
   (82 files / 1097 nodes / 5058 edges); grep + direct reads substituted
   for unavailable MCP query tools (declared, never faked).

---

## 3. Architecture (as built)

Single process. `AppController` (thin adapter + `CreateDefault` root)
coordinates `KeyboardHookService` → `ExplorerContextService` (+
`ShellWindowLocator`, sole COM owner) → `SearchOrchestrator` (session
binding, request tracker, per-request CTS, double stale guards) →
`EverythingHostService` (status/one-shot `-startup`) →
`EverythingSearchService` (sole query P/Invoke, static gate) →
`SearchPopup` (borderless NOACTIVATE WPF, warm HWND) →
`ExplorerSelectionService` (+ `ActivationPolicy`, `ShellSelectionSync`
80 ms trailing-merge mirror). Dialog Quick-Switch parity via
`DialogFolderSyncService` + `FileDialogNavigator` (pure Win32).
`AppLogger` closed vocabulary (lengths/hashes/counts — never raw
queries/paths). One EXE (`bin\x64\…\SwiftLocate.exe`); single-file
publish banned (proven WPF crash).

Single owners hold: session/request currency (`SearchOrchestrator`),
query text authority + builder (`EverythingQueryBuilder`, `parent:` scope),
ranking (`SearchResultRanker`, 6 tiers, cap 50), match split
(`MatchHighlighter`), pill category (`FileExtensionCategory`), match mode
(`SearchSettings`, persisted), login (`StartupShortcutService`, `.lnk` is
truth), engine status (`EverythingHostService`), dismissal policy,
key routing/ownership tables. Hook callback captures + enqueues only;
no COM/search/WPF/IO/logging on hook or UI threads.

---

## 4. Application Features (all user-facing features)

Every feature the application offers, grouped by area, with its current
audit status. (Claim IDs point into the §5 scorecard.)

### A. Core search experience

| # | Feature | What the user gets | Status |
|---|---|---|---|
| A1 | Type-to-search in Explorer | Typing a printable character in an Explorer file list starts a search — no Ctrl+F, no search box | 🟢 Working (C-010) |
| A2 | Instant popup session | A compact Listary-style popup appears docked to the active Explorer window on the first keystroke | 🟢 Working (C-010) |
| A3 | Progressive results | Every query change re-searches; the list always matches the current text, never an older one | 🟢 Working (C-011, C-024) |
| A4 | Stale-result protection | Late/slow/failed older requests can never overwrite newer results or paint false errors | 🟢 Fixed + tested (F-001) |

### B. Query editing

| # | Feature | What the user gets | Status |
|---|---|---|---|
| B1 | Character input | Letters, Shift+capitals, digits, spaces, punctuation and Unicode append to the query | 🟢 Working (C-011, C-017) |
| B2 | Backspace | Deletes the last character and refreshes; emptying the query parks in "Type to search" — the session never ends | 🟢 Fixed + tested (F-002) |
| B3 | Word deletion (Ctrl+Backspace / Ctrl+Delete) | Deletes one word from the left / right end; never ends the session; native behaviour when idle | 🟢 Working (C-013) |
| B4 | Query select (Ctrl+A) | Highlights the typed query; typing replaces it, Backspace clears it to parked; idle Ctrl+A still selects files natively | 🟢 Working (C-014) |
| B5 | Result navigation keys | Up/Down move with wrap-around; Home/End jump to OUR first/last result (Explorer's own jump suppressed); Left/Right/Delete only clear query selection | 🟢 Fixed + tested (F-003) |

### C. Search engine (Everything, mandatory)

| # | Feature | What the user gets | Status |
|---|---|---|---|
| C1 | Everything-powered search | All searches run through the official Everything SDK/IPC — no custom index, instant results | 🟢 Working (C-018) |
| C2 | Prerequisite handling | Detects missing/stopped Everything; one-shot auto-starts an installed x64 copy; otherwise shows "Everything x64 is not installed. Need x64." — never hangs, never crashes | 🟢 Working, needs live-restart proof (C-042) |
| C3 | Current-folder scope | Results limited to direct children of the shown folder (`parent:` scope); other folders excluded | 🟢 Working (C-019) |
| C4 | Special-character escaping | Spaces, quotes, wildcards, brackets, Unicode and long queries searched correctly | 🟡 Unit-proven; live proof env-gated (C-020) |
| C5 | Match modes (AND/OR) | Lens toggle between "match all words" and "match any word", persisted across restarts, re-runs live sessions | 🟢 Working (C-021) |
| C6 | Relevance ranking + result cap | Prefix matches first, then alphabetical; top 50 shown with "Showing the top N" notice | 🟢 Working (C-022, C-023) |

### D. Results popup

| # | Feature | What the user gets | Status |
|---|---|---|---|
| D1 | Floating popup chrome | Borderless, rounded, dark, topmost-while-active window that never steals keyboard focus and never shows a taskbar button | 🟢 Working (C-026) |
| D2 | Result rows | Icon + filename + extension pill per row; matched text highlighted red; paths kept internal, never displayed | 🟢 Working (C-027) |
| D3 | Status bar | Result count/state, keyboard hints and brand pill in one footer strip | 🟢 Working (C-028) |
| D4 | Empty / no-result / engine cards | "Type to search" when parked, "No match found" for zero hits, engine card when Everything is down — never a blank list | 🟢 Working (C-029) |
| D5 | Mouse interaction | Click selects, double-click activates; clicks inside never dismiss; clicks outside do | 🟢 Working (C-035, C-038) |
| D6 | Automation support | Stable AutomationIds on all important controls for UI automation and assistive tech | 🟢 Working (C-030) |

### E. Positioning and display

| # | Feature | What the user gets | Status |
|---|---|---|---|
| E1 | Explorer-attached positioning | Popup docks bottom-right of the active Explorer window, clamped to the visible work area, follows moves/resizes | 🟡 Needs live geometry proof (C-031) |
| E2 | Multi-monitor + DPI | Correct monitor and per-monitor scaling (100–200%) | 🟠 Test matrix outstanding (C-032) |

### F. Activation and shared selection

| # | Feature | What the user gets | Status |
|---|---|---|---|
| F1 | Enter to open | Files open immediately; folders navigate inside the SAME Explorer window; `explorer.exe /select` only as last resort | 🟢 Working (C-033) |
| F2 | Shared selection mirror | The popup highlight is also Explorer's native selection (one selection, Listary-style); best-effort and silent | 🟡 Working; same-name file+folder picks first match — accepted limit (C-034) |

### G. Session ending and typing safety

| # | Feature | What the user gets | Status |
|---|---|---|---|
| G1 | Esc cancel | Ends the session, hides the popup, leaves Explorer untouched | 🟢 Working (C-036) |
| G2 | Attention-loss dismissal | Alt+Tab, taskbar/Win switches and outside left-clicks end the session at once; mouse wheel never does | 🟢 Working (C-037, C-038) |
| G3 | Typing safety | Typing in other apps is untouched; address bar, search box, rename, dialogs and nav pane never trigger search; only session-owned keys are swallowed | 🟢 Working (C-039, C-040) |

### H. System integration and recovery

| # | Feature | What the user gets | Status |
|---|---|---|---|
| H1 | Tray utility + clean exit | Background tray icon with menu; exiting removes the keyboard hook with no orphans | 🟢 Working (C-001, C-003) |
| H2 | Start on login | Opt-in from tray or lens menu; the Startup-folder shortcut is the single source of truth | 🟢 Working (C-002) |
| H3 | Lens menu | Popup search-icon menu: AND/OR toggle, ON/OFF login pill, Everything status row with green/red dot | 🟢 Working (C-002, C-021, C-042) |
| H4 | Crash-proof recovery | Explorer close/restart ends the session without crashing and re-resolves; global error boundary keeps the process alive | 🟡 Needs live restart runs (C-041, C-043) |

### I. Dialog folder follow (Quick-Switch parity)

| # | Feature | What the user gets | Status |
|---|---|---|---|
| I1 | Save/Open dialogs follow Explorer | File dialogs jump to the last-used Explorer folder automatically, fail-closed and re-verified | 🟡 Needs live steer proof (C-047) |

### J. Diagnostics

| # | Feature | What the user gets | Status |
|---|---|---|---|
| J1 | Structured PII-free logging | JSONL diagnostics (session/query IDs, durations, counts, recovery events) with no filenames or query text; debug state for tests | 🟢 Working (C-044) |

**Feature totals:** 27 listed · 🟢 19 working · 🟡 7 needing live proof · 🟠 1 test-matrix outstanding · 🔴 0 broken.

---

## 5. Claims Inventory + Scorecard (all 48 claims)

Status key: 🟢 Code-verified · 🟡 Partially (needs live proof) ·
🔴 Broken at audit time (now fixed where noted) · 🟠 Incomplete (needs runs).

| ID | Group | Claim | Status now | Disposition |
|---|---|---|---|---|
| C-001 | Lifecycle | Tray background, no main window | 🟢 | — |
| C-002 | Lifecycle | Start-on-login (tray + lens, `.lnk` truth) | 🟢 | — |
| C-003 | Lifecycle | Clean exit, hook removal | 🟢 | — |
| C-004 | Context | Foreground/HWND detection (GA_ROOT) | 🟢 | — |
| C-005 | Context | Eligibility classifier, fail-closed | 🟢 | 22 tests |
| C-006 | Context | Folder via COM `LocationURL` | 🟡 | Needs live multi-state proof |
| C-007 | Context | Multi-window follows foreground | 🟢 | Rebind path traced |
| C-008 | Context | Win11 visible-tab folder | 🟡 | Mode B fail-closed = accepted limitation (F-004) |
| C-009 | Context | Non-FS shell locations fail-safe | 🟢 | — |
| C-010 | Session | Printable starts session + popup | 🟢 | — |
| C-011 | Session | Append + re-query per change | 🟢 | — |
| C-012 | Session | Backspace parks, never ends | 🟢 | F-002 fixed + tested |
| C-013 | Session | Word chords, never end | 🟢 | — |
| C-014 | Session | Ctrl+A query select; idle native | 🟢 | — |
| C-015 | Session | Up/Down wrap; Home/End OURS-first/last | 🟢 | F-003 fixed + tested |
| C-016 | Session | Left/Right/Delete collapse only | 🟢 | — |
| C-017 | Session | Typing never dismisses | 🟢 | — |
| C-018 | Search | Everything mandatory, SDK only, no index | 🟢 | Zero index code found |
| C-019 | Search | Direct-children `parent:` scope | 🟢 | F-008 fixed; live scope test env-gated |
| C-020 | Search | Escaping matrix | 🟡 | 19 unit pass; 2 live env-gated |
| C-021 | Search | AND/OR + fan-out, same guards | 🟢 | — |
| C-022 | Search | 6-tier ranking, no fuzzy | 🟢 | 16 tests |
| C-023 | Search | Cap 50 + truncated flag | 🟢 | — |
| C-024 | Search | Stale never renders (incl. errors) | 🟢 | **F-001 fixed + tested** |
| C-025 | Search | No UI/hook blocking | 🟢 | — |
| C-026 | Popup | NOACTIVATE chrome, query bottom | 🟢 | Render tests |
| C-027 | Popup | Icon+name+pill, no path, red match | 🟢 | F-007 dead member removed |
| C-028 | Popup | Status/count/brand bar | 🟢 | — |
| C-029 | Popup | Empty/no-match/`Need x64` cards | 🟢 | F-001 hole closed |
| C-030 | Popup | Stable AutomationIds | 🟢 | 15 IDs pinned by tests |
| C-031 | Position | Explorer-relative, clamped | 🟡 | Needs live geometry |
| C-032 | Position | Multi-monitor + DPI 100–200% | 🟠 | Matrix outstanding |
| C-033 | Activation | Enter opens; folders in place; `/select` last | 🟢 | F-006 contract clarified |
| C-034 | Activation | Selection mirror (shared selection) | 🟡 | Collision = accepted limit (F-005) |
| C-035 | Activation | Mouse select/activate | 🟢 | Hover-select unverified by design |
| C-036 | Dismissal | Esc cancels cleanly | 🟢 | — |
| C-037 | Dismissal | Foreground-loss dismisses | 🟢 | — |
| C-038 | Dismissal | Outside left-click dismisses; wheel never | 🟢 | — |
| C-039 | Dismissal | No focus theft; owned-keys swallowed | 🟢 | Ownership tables + tests |
| C-040 | Dismissal | Non-Explorer + other chords native | 🟢 | — |
| C-041 | Recovery | Explorer close/restart | 🟡 | Needs live restart run |
| C-042 | Recovery | Everything stop/missing/`Need x64` | 🟡 | Needs live restart run |
| C-043 | Recovery | Global exception boundary | 🟢 | Guarded everywhere + logged |
| C-044 | Diagnostics | Closed-vocab logs, no PII | 🟢 | 17 logger tests |
| C-045 | Testability | Fixture/validator/scripts, FlaUI only | 🟡 | E/F/I outstanding; §9 protocol |
| C-046 | Guardrails | Local-only, no admin/injection/telemetry | 🟢 | — |
| C-047 | Dialogs | Save/Open follow last Explorer folder | 🟡 | Needs live steer proof |
| C-048 | Perf | ~100 ms feel; idle-quiet; bounded | 🟠 | Soak/latency unmeasured |

Runtime E2E verified in this environment: none (no interactive desktop driven —
see §8). All 🟢 are code-verified + suite-proven.

---

## 6. Findings + Dispositions

### FIXED (committed in `7de8b68`, regression-tested)

- **F-001 (was HIGH):** stale *error* could overwrite current results.
  `RunGuardedAsync`'s `catch` painted `SetError` with no currency check.
  Fix: identical 4-condition guard; discard logs `ResultStale render-guard`.
  Test: `SupersededFailingRequest_NeverPaintsError_NewerRenders`.
- **F-002 (MED):** `ParkEmptyQuery` didn't cancel in-flight work. Fix: CTS
  cancel + tracker bump (same rule as `CancelSession`).
  Test: `ParkEmptyQuery_CancelsInFlight_LateCompletionNeverRenders`.
- **F-003 (LOW):** `SelectFirst/Last` lacked the `_sessionActive` guard.
  Fix: added (sibling: `MoveSelection`).
  Test: `SelectFirst_SelectLast_Idle_NeverTouchPopup`.
- **F-006 (MED):** `/select` fallback contract clarified; stale "later
  refinement" comment removed; unused-HWND explicit (`_ = explorerHwnd`).
- **F-007 (LOW):** dead `MetaText` view-model member removed (+ false XAML
  comment fixed). `TypeLabel` service retained (tested API). Zero refs remain.
- **F-008 (MED):** docs reconciled — `parent:` scope wins in TEST-PLAN
  (P0-01/P0-08), BRD (FR-005, acceptance), AGENT-INSTRUCTIONS; TDD §7.3
  contradiction + §§11.1/13 starter-vs-shipped fixed; matrix rows 11/21
  fixed; ledger contract pointer fixed; stale code comments fixed.
- **F-010 (LOW):** `CancelSession` disposes CTS (was cancel-only).
- **F-009 (process):** tree committed (`7de8b68`) — DONE.

### ACCEPTED LIMITATIONS (owner-parked, documented — not defects)

- **F-004:** Win11 multi-tab Mode B (tab missing from `Shell.Windows`)
  stays fail-closed to tab 1 (owner 2026-09-12). Needs a live UIA/COM
  spike; locator guessing is banned. Pointer:
  `docs/Win11-Explorer-Tabs-Known-Issue.md`, ledger debt #9.
  `TitleMatchesTab` (Mode A) and its tests are kept.
- **F-005:** same-name file+folder collision picks first match
  (`Folder.ParseName` needs live COM proof for any full-path key).
  Ledger debt #6.

### OUTSTANDING (protocol documented in TEST-PLAN §9 + plan doc)

- **F-013/F-014:** live Everything suite quarantine, classifier E/F/I,
  DPI/pixel matrix, 10k-file stress, 4h+ soak, Everything-restart,
  hook-latency + log-growth numbers. Time + quiet machine required.

### Root causes (fixed once, not per symptom)

- **R-A guard asymmetry** → one rule: every async-continuation popup
  mutation passes the 4-condition guard; every state reset
  cancels/invalidates (F-001/002/010).
- **R-B HWND-identity fragility** → guarded where provable (F-003);
  COM-shape changes parked until live-proven (F-004/005).
- **R-C dual-generation docs** → single reconciliation (F-008); rule:
  shipped behaviour wins, stale sections marked SUPERSEDED.
- **R-D environmental verification debt** → §9 protocol (F-013/014).

---

## 7. Cross-Feature Matrix (post-fix)

| A | B | Result |
|---|---|---|
| Rapid typing × stale guard | Newest wins incl. failures; park cancels orphans | ✅ Fixed + tested |
| Session × multi-window/tab switch | Rebind HWND+folder; Mode B fail-closed documented | ✅ |
| Session × foreground/outside-click | Immediate dismiss via sole `CancelSession` | ✅ |
| Popup × Everything down mid-session | Engine card, recover, no crash | ✅ |
| Mirror × rapid arrows/Home/End | 80 ms trailing merge; idle-safe | ✅ (collision limit noted) |
| Activation × mirror | Enter opens what both show; `/select` last resort | ✅ |
| AND/OR toggle × session | Re-run under same guards | ✅ |
| Warm HWND × render guards | Warm never paints (`IsSessionVisible` truth) | ✅ |
| Hook × any key | Never blocks; all exceptions swallowed at boundary | ✅ |
| Logs × any flow | No PII (lengths/hashes/counts; error text discarded) | ✅ |

False-confidence sweep: zero `TODO/FIXME/HACK/NotImplemented`; zero
`async void`; zero `*New/*V2/*Legacy` forks; no dead buttons/handlers;
70 intentional fail-safe `catch{}` enumerated (hook/COM/UI boundaries).

---

## 8. Verification Evidence (current)

- `dotnet build -p:Platform=x64 -warnaserror` → **0 warnings, 0 errors**.
- Full suite → **457 passed / 3 failed / 460**. All 3:
  `ENVIRONMENT: Everything did not index … within 60s`
  (query-builder ×2, concurrency ×1) — indexer/timing, not app logic.
  (Baseline audit: 453/457 with an additional live-dialog flake that
  passed this run.)
- Targeted session suites (stale/query-select/word/dismissal/fan-out):
  79/79 · New regression tests: 3/3.
- `code-review-graph build` after edits: 82 files / 1097 nodes — OK.

### CHECKED
Build, full unit/integration suite, guard logic by trace + new tests,
dead-member removal by grep, AutomationIds, ownership tables, closed-vocab
logging, plan + ledger updates.

### NOT CHECKED
Live Explorer typing, popup geometry/DPI/multi-monitor, live activation /
mirror, Explorer/Everything restart recovery, soak/stress/latency,
`Verify-*.ps1` scripts — all need a real desktop + indexed fixture +
idle window (TEST-PLAN §9). **Runtime behaviour is not independently
verified by this audit.**

---

## 9. Remaining Work (in order)

1. Owner: none pending on code — tree is committed and green.
2. Next idle window: TEST-PLAN §9 protocol (E/F/I → live Everything suite
   isolated → DPI/pixel → 10k-file → 4h soak → restart recovery).
3. Parked research: Mode B tab spike; ParseName full-path key — only with
   live proof; never as locator guesses.
4. Re-grade to 🟢 after §9 evidence lands.

---

## 10. Plain-English Summary

I checked everything this app promises, traced each promise into the code,
fixed what was wrong, and proved the fixes with new automated tests. Two
real bugs are gone: an outdated failed search can no longer wipe out your
current results with a false error, and clearing the search properly stops
the leftover background work. The instruction documents now agree with what
the app actually does. 457 of 460 checks pass; the 3 failures mean "the test
helper wasn't indexed yet," not "the app is broken." What remains isn't
broken code but missing live proof — typing in a real Explorer window,
unplugging Everything mid-search, and leaving the app running for hours —
which needs a quiet computer evening, scheduled in the test plan. Two hard
Windows puzzles (hidden browser tabs, same-name file vs folder) are honestly
documented as known limits until live experiments prove a fix.
