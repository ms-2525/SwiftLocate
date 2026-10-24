# FULL APPLICATION — CLAIMS, WIRING & END-TO-END AUDIT

> Snapshot of 2026-09-13. Where this audit says search is Everything `parent:` only, that is no longer the default. Current behavior is `AI_LEDGER.md`: a normal name is read from the open folder.

**Product:** SwiftLocate (Explorer Type Search)  
**Date:** 2026-09-13  
**Scope:** Entire current application, including uncommitted working-tree files  
**Standard:** Prove it, don’t assume it. Code existence ≠ feature works.  
**Mode:** AUDIT ONLY — no application code was modified.

**Working tree:** commit `08a5838` plus uncommitted dialog-follow work (`FileDialogPickerKind`, `FileDialogNavigator`, `AppController`, `NativeMethods`, `AppLogger`, tests).  
**Context engine:** `code-review-graph` 2.3.8 — project graph **missing** at start; built this session (`95 files / 1490 nodes / 7212 edges`). Graph MCP query tools were **not** connected; CLI `architecture` / `communities` / `large-functions` / `dead-code` / `query` / `detect-changes` were used, then source was read. No Graft.

---

# 1. Executive Verdict

### 🟡 NOT FULLY VERIFIED — VERIFICATION GAPS

The **core type-to-search product is implemented and wired**. Keyboard → classifier → session → Everything `parent:` query → stale-guarded render → activation is a real connected path, not a pile of unused classes. This session’s automated suite is **630/630** with a clean x64 build.

That is **not** the same as “the whole application is proven ready.”

What keeps this from 🟢:

1. **Interactive Explorer typing was not driven in this audit.** A SwiftLocate process and a warm popup HWND were observed running; that does not prove “type `invoice` in Explorer and the list is right.”
2. **The in-app Features window over-claims two behaviours** the code does not actually do in the way the user is told.
3. **Release-blocking live work from the test plan is still outstanding** (classifier E/F/I rerun, DPI/pixel matrix, 10k-file, 4h soak, Everything-restart, hook latency).
4. **Stale documents still contradict the shipped app** (README recursive search; BRD §3.1 recursive + path lines; BRD §16 “not V1” items that shipped; match highlight “red” vs blue token).

There is **no proven P0 “search is broken” defect** in the current code. There **are** user-visible claim defects and verification gaps.

---

# 2. Application Architecture

## What actually exists

Single Windows process. Product name in chrome: **SwiftLocate**. Entry: `App.OnStartup` → single-instance mutex → `AppController.CreateDefault` → `Start()`. Tray-only (`ShutdownMode.OnExplicitShutdown`). No DI container. One of each service for the process life.

```text
WH_KEYBOARD_LL (capture + enqueue only)
        ↓ DispatcherPriority.Send
   AppController.HandleKey
        ↓ FileList gate (primed cache or UIA+COM)
   KeyDispatchPolicy → SearchOrchestrator
        ↓
   EverythingHostService (status / one-shot -startup)
   EverythingSearchService (SDK query, static gate)
   EverythingQueryBuilder (parent:"folder\" + words)
   SearchResultRanker → SearchPopup (NOACTIVATE, warm HWND)
        ↓ Enter / double-click
   ActivationPolicy → ExplorerSelectionService
        ↓
   ShellSelectionSync (80 ms trailing mirror)

EVENT_SYSTEM_FOREGROUND (ungated)
        ↓
   SessionDismissalPolicy  AND  DialogFolderSyncService
        ↓ idle then thread-pool
   FileDialogPickerKind → FileDialogNavigator (Win32 address bar)
```

## Ownership (sources of truth)

| Concern | Owner |
|---|---|
| Session HWND + folder + query + request IDs + CTS | `SearchOrchestrator` |
| Key routing | `KeyDispatchPolicy` (controller executes) |
| Key swallow | `KeyOwnershipPolicy` on the hook thread |
| Dismissal | `SessionDismissalPolicy` + controller own-chrome guards |
| Match mode / max results / popup scale | `SearchSettings` (`%LocalAppData%\SwiftLocate\settings.json`) |
| Start on login | `SwiftLocate.lnk` in Startup folder — **not** settings.json |
| Everything process/IPC | `EverythingHostService` |
| Query text construction | `EverythingQueryBuilder` |
| Ranking | `SearchResultRanker` |
| Highlight split | `MatchHighlighter` |
| Dialog last-folder / per-dialog pin | `DialogFolderSyncService` |
| Open vs Save vs not-a-picker | `FileDialogPickerKind` |
| Dialog address-bar keys | `FileDialogNavigator` |
| Popup pixels / lens / Features HWND | `SearchPopup` |
| Closed-vocab logs | `AppLogger` |

## Competing copies (not always bugs)

- Settings JSON vs popup fields vs orchestrator live-read (controller copies both ways).
- Start-on-login file vs tray tick vs lens ON/OFF (re-read on open).
- Everything host vs orchestrator `_engineDown` vs lens paint vs empty-card sentence (card is **always** “Need x64” per FR-006).
- Orchestrator `_query` vs popup `QueryText` (push-only).
- `_sessionActive` vs `IsSessionVisible` vs WPF `IsVisible` (warm HWND is off-screen, not a user session).
- Dialog last folder vs remembered Explorer HWND.

## God files (production)

`SearchPopup.xaml.cs` ~1286, `SearchPopup.xaml` ~1112, `AppController.cs` ~997, `SearchOrchestrator.cs` ~832, `FileDialogNavigator.cs` ~702, `AppLogger.cs` ~693.

Graph communities (directory-based): tests, services, UI, async, interop. High test↔service coupling is expected, not a defect.

---

# 3. Complete Claims Inventory

Claims reconstructed from `docs/BRD.md` (+ 2026-09-10 owner deltas), `docs/TDD.md`, `docs/TEST-PLAN.md`, `AI_LEDGER.md`, Features window, lens/tray labels, tests, and code contracts. Root v2.0 docs are superseded context.

**Classification key:** Explicit / Strongly implied / Implementation contract / Inferred.

| ID | Feature Group | Claim | Evidence | Classification | Confidence |
|---|---|---|---|---|---|
| C-001 | Lifecycle | Runs as tray background utility; no normal main window | BRD FR-001; `ShutdownMode.OnExplicitShutdown`; tray `NotifyIcon` | Explicit | High |
| C-002 | Lifecycle | Second launch exits before hooks/tray/popup | `SingleInstanceGuard`; `App.xaml.cs` | Implementation contract | High |
| C-003 | Lifecycle | Start on login from tray **and** lens; `.lnk` is truth | BRD FR-022; tray + lens rows | Explicit | High |
| C-004 | Lifecycle | Clean exit removes hook, cancels session, disposes tray | TDD §5; `AppController.Dispose` | Explicit | High |
| C-005 | Context | Identify Explorer by class (`CabinetWClass` / `ExploreWClass`), not title | BRD FR-003; TDD §8.1 | Explicit | High |
| C-006 | Context | Activate only in FileList; address/search/rename/dialog/nav/other apps never start search | BRD FR-002/019; US-08; classifier | Explicit | High |
| C-007 | Context | Folder from Shell `LocationURL`, never from title | TDD §8.3 | Explicit | High |
| C-008 | Context | Multiple Explorer windows: search the active one | US-07; TDD §6 rebind | Explicit | High |
| C-009 | Context | Win11 Mode A: visible tab when `Shell.Windows` has HWND siblings (`TitleMatchesTab`) | `ShellWindowLocator`; ledger | Implementation contract | High |
| C-010 | Context | Win11 Mode B: extra tab missing from COM → tab 1 (accepted limit) | Known-issue doc; Features note; owner 2026-09-12 | Explicit | High |
| C-011 | Context | Non-filesystem shell locations do not activate | TDD §8.4 | Explicit | High |
| C-012 | Session | Printable in FileList starts session and shows popup | FR-009; US-01 | Explicit | High |
| C-013 | Session | Further printables append and re-search | FR-007/010 | Explicit | High |
| C-014 | Session | Backspace edits; empty parks “Type to search”; never ends session | FR-011 | Explicit | High |
| C-015 | Session | Ctrl+Backspace / Ctrl+Delete eat one word; never end session | FR-011a | Explicit | High |
| C-016 | Session | Ctrl+A selects query; typing replaces; idle Ctrl+A native | FR-021 | Explicit | High |
| C-017 | Session | Up/Down wrap; Home/End jump OUR first/last | FR-013 | Explicit | High |
| C-018 | Session | Left/Right/Delete collapse query selection only | TDD §7.3 | Explicit | High |
| C-019 | Session | No typing keystroke dismisses the session | FR-020 | Explicit | High |
| C-020 | Session | First keystroke of a session passes through Explorer | FR-014a | Explicit | High |
| C-021 | Session | Later session-owned keys are swallowed | FR-014a | Explicit | High |
| C-022 | Search | Everything SDK only; current folder **direct children** via `parent:` | FR-005/006; Features body 1 | Explicit | High |
| C-023 | Search | Special characters escaped; words AND-joined; cap 8 words | Query builder + tests | Implementation contract | High |
| C-024 | Search | Lens AND/OR toggle, persisted, re-runs live session | Lens row; `SearchSettings`; `RefreshAsync` | Explicit (UI) | High |
| C-025 | Search | Prefix-first ranking; visible cap (default 20, 5–50, ceiling 50) | Search behaviour; lens Max results | Explicit | High |
| C-026 | Search | Stale results **and stale errors** never overwrite newer UI | FR-008; F-001 regression tests | Explicit | High |
| C-027 | Search | Extending keystroke paints optimistic narrowed rows instantly | Orchestrator `PaintOptimistic` | Implementation contract | High |
| C-028 | Search | Hook callback never does COM/search/WPF/IO/logging | PER-001; hook code | Explicit | High |
| C-029 | Popup | Borderless NOACTIVATE, no taskbar, query at bottom | UX-001/002; TDD §11 | Explicit | High |
| C-030 | Popup | Rows: icon + name + extension pill; **no path line** | UX-005; Features | Explicit | High |
| C-031 | Popup | Matched query text highlighted | UX-005 says **red**; token is **blue `#72B4FF`** | Explicit / contradictory | High |
| C-032 | Popup | Status/count/hints/brand bar | UX-007/008; XAML | Explicit | High |
| C-033 | Popup | “Type to search” / “No match found” / “Need x64” cards; never a blank list | FR-016/006 | Explicit | High |
| C-034 | Popup | Click selects; double-click activates | FR-015 | Explicit | High |
| C-035 | Popup | Stable AutomationIds on chrome | Ledger; render tests | Implementation contract | High |
| C-036 | Placement | Flush bottom-right of Explorer, work-area clamp | UX-009; `PopupPlacement` | Explicit | High |
| C-037 | Placement | Multi-monitor / per-monitor DPI | UX-010; PER; placement math | Explicit | High |
| C-038 | Settings | Popup size 80/90/100% from lens | Lens; settings. BRD §16 still says not V1 | Explicit (UI) | High |
| C-039 | Settings | Max results slider 5–50 | Lens | Explicit (UI) | High |
| C-040 | Activation | Enter opens files immediately; folders navigate **existing** window; `/select` last resort | FR-014; TDD §13 | Explicit | High |
| C-041 | Activation | Popup highlight mirrored into Explorer selection (best-effort) | FR-014b | Explicit | High |
| C-042 | Dismissal | Esc ends session; Explorer stays usable | FR-012 | Explicit | High |
| C-043 | Dismissal | Foreground loss (Alt+Tab / taskbar / Win / other HWND) ends session at once | FR-020 | Explicit | High |
| C-044 | Dismissal | Outside **left** click ends session; wheel never; right-click does not | FR-020 says any mouse button; ledger/controller left-only | Strongly implied / narrowed | High |
| C-045 | Dismissal | Clicks/focus on own chrome (lens, Features, tray) do not dismiss | Ledger extra guards | Implementation contract | High |
| C-046 | Safety | Non-Explorer typing untouched; text controls pass through | US-08; FR-019 | Explicit | High |
| C-047 | Engine | Missing/stopped Everything: no hang; one-shot x64 start; card “Need x64”; lens green/red; tray icon unchanged | FR-006 | Explicit | High |
| C-048 | Recovery | Explorer close during search: popup gone, no crash | Reliability; P0-14 | Explicit | High |
| C-049 | Recovery | Unhandled exceptions logged; process kept alive where safe | TDD §15; `App.xaml.cs` | Explicit | High |
| C-050 | Diagnostics | Closed-vocab logs; no query/path/PII | Security §12; `AppLogger` | Explicit | High |
| C-051 | Dialogs | Open/Save dialogs follow last Explorer folder (Listary Quick Switch) | Features body 2; ledger; policy is **on-return only** | Explicit (UI) / contradictory vs policy | High |
| C-052 | Dialogs | `?` confirmation boxes are not pickers; filename/IDOK never pressed | Ledger; `FileDialogPickerKind` | Implementation contract | High |
| C-053 | Features | In-app Features & notes describes current folder, dialogs, tabs | Features window | Explicit (UI) | High |
| C-054 | Guardrails | Local only; no admin; no Explorer injection; no telemetry | BRD §12 | Explicit | High |
| C-055 | Perf | Perceived popup ~100 ms; idle quiet; no per-keystroke process | PER-005/006/008 | Explicit | Medium |
| C-056 | Warmup | Off-screen warm HWND so first letter does not rebuild D3D | Ledger; `EnsureWarm` | Implementation contract | High |
| C-057 | Out of scope | No content search, launcher, installer, number shortcuts | BRD §3.2/§16; unused `Number` | Explicit | High |

**UNKNOWN — USER CONFIRMATION REQUIRED**

- Whether Features “dialog appears → jumps” is the **intended** product rule, or the **on-return** policy is the intended rule. Code and tests agree on on-return. The Features window does not.
- Whether match highlight should stay blue (shipped token) or return to red (BRD/ledger wording).

Do **not** treat BRD §3.1 “recursive search” / “path display” as current requirements. FR-005, UX-005, Features, and the query builder supersede them.

---

# 4. Claims Scorecard

Status key: 🟢 PASS — CODE VERIFIED · 🟡 PARTIALLY VERIFIED · 🟠 CODE PRESENT — NOT PROVEN · 🔴 BROKEN / UNWIRED / CONTRADICTORY · ⚪ UNKNOWN

End-to-end verified = **this audit independently drove the live user flow**. Historical `test/*.png` artifacts are **not** counted as this audit’s runtime proof.

| ID | Feature / Claim | Implemented | Wired | Functionally Correct | End-to-End Verified | Works With Related Features | Status | Evidence |
|---|---|---|---|---|---|---|---|---|
| C-001 | Tray background | Yes | Yes | Yes | Partial (process running) | Yes | 🟢 CODE VERIFIED | `App.xaml.cs`, tray ctor; SwiftLocate PID observed |
| C-002 | Single instance | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Guard + tests; second launch not live-tried |
| C-003 | Start on login | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Toggle + file SSOT tests; real Startup folder not toggled |
| C-004 | Clean exit | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Dispose unhooks; not live-watched |
| C-005 | Explorer class detect | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Classifier + `IsExplorerRootClass` |
| C-006 | FileList-only activate | Yes | Yes | Yes | No | Yes | 🟡 PARTIAL | Snapshots + policy; live A–I not rerun |
| C-007 | Folder via LocationURL | Yes | Yes | Yes | No | Yes | 🟡 PARTIAL | Locator; live COM not driven |
| C-008 | Multi-window rebind | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | `IsBoundTo` + ContextLost; `FolderRebind` tests |
| C-009 | Mode A visible tab | Yes | Yes | Likely | No | Partial vs Features copy | 🟡 PARTIAL | `TitleMatchesTab`; live Mode A not proven here |
| C-010 | Mode B → tab 1 | Yes | Yes | Accepted limit | No | Yes | 🟢 CODE VERIFIED | Fail-closed; owner-parked |
| C-011 | Non-FS refuse | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Empty resolve → no FileList |
| C-012 | Type-to-search start | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | HandleKey → StartSession → ShowFor |
| C-013 | Incremental search | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Append + Dispatch |
| C-014 | Backspace park | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | ParkEmpty + tests |
| C-015 | Word delete | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | WordDeletionTests |
| C-016 | Ctrl+A query | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | QuerySelectionTests |
| C-017 | Arrows / Home / End | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Orchestrator + render wrap tests |
| C-018 | Left/Right/Delete | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | ClearQuerySelection |
| C-019 | Typing never dismisses | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Dismissal policy; no keystroke end |
| C-020 | First key pass-through | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Idle ownership always PassThrough |
| C-021 | Later keys swallowed | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Hook predicate + ownership table |
| C-022 | `parent:` children only | Yes | Yes | Yes | Partial (live SDK tests) | Yes | 🟢 CODE VERIFIED | Builder + `ParentScope_ExcludesSubfolders` in 630 suite |
| C-023 | Escaping | Yes | Yes | Yes | Partial | Yes | 🟡 PARTIAL | Unit strong; live flake history |
| C-024 | AND/OR | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Fan-out + Refresh; controller subscription untested |
| C-025 | Rank + cap | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Ranker + cap tests |
| C-026 | Stale never renders | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | StaleOrderingTests incl. stale errors |
| C-027 | Optimistic paint | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | OptimisticRenderTests |
| C-028 | Hook non-blocking | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Callback captures+posts only |
| C-029 | NOACTIVATE chrome | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | ShowActivated false; render tests |
| C-030 | Icon+name+pill | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | XAML + render tests |
| C-031 | Match highlight colour | Yes | Yes | **Blue, not red** | No | Yes | 🔴 CONTRADICTORY | Token `#72B4FF`; BRD/ledger still say red |
| C-032 | Status bar | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Render tests |
| C-033 | Empty / no-match / Need x64 | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Cards pinned; FR-006 sentence intentional |
| C-034 | Mouse activate | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Double-click → ActivateSelected |
| C-035 | AutomationIds | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Render tests |
| C-036 | Placement math | Yes | Yes | Yes | No | Yes | 🟡 PARTIAL | Pure math tests; live geometry outstanding |
| C-037 | Multi-monitor DPI | Yes | Yes | Unknown live | No | Unknown | 🟠 NOT PROVEN | Physical SetWindowPos; matrix outstanding |
| C-038 | Popup size | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Cycle + persist; BRD §16 stale |
| C-039 | Max results | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Slider + RefreshAsync |
| C-040 | Enter activate | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Policy + ActivateResult; live Shell not driven |
| C-041 | Selection mirror | Yes | Yes | Yes | No | Partial (name collision) | 🟡 PARTIAL | Trailing 80 ms; collision accepted |
| C-042 | Esc | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Fast path; AppControllerTests |
| C-043 | Foreground dismiss | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Watcher ungated + policy |
| C-044 | Outside left-click | Yes | Yes | Yes (narrowed) | No | Yes | 🟢 CODE VERIFIED | Left-only by design |
| C-045 | Own chrome keep | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | PID + Features geometry |
| C-046 | Non-Explorer safety | Yes | Yes | Yes | No | Yes | 🟡 PARTIAL | Classifier; live Notepad not driven |
| C-047 | Everything host | Yes | Yes | Yes | No | Yes | 🟡 PARTIAL | Host tests; live stop/restart outstanding |
| C-048 | Explorer close | Yes | Yes | Likely | No | Yes | 🟠 NOT PROVEN | ContextLost path; P0-14 live-only |
| C-049 | Exception boundary | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | Dispatcher + AppDomain handlers |
| C-050 | PII-free logs | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | AppLoggerTests |
| C-051 | Dialog follow | Yes | Yes | **On-return, not first-open** | Partial (live navigator tests in suite) | Partial | 🔴 CONTRADICTORY | Features says “when dialog appears”; policy+test refuse Explorer-then-dialog |
| C-052 | Picker safety | Yes | Yes | Yes | Partial | Yes | 🟢 CODE VERIFIED | Kind + denylist; live Save stays open |
| C-053 | Features copy | Yes | Yes | **Two sentences over-claim** | N/A | No | 🔴 CONTRADICTORY | Dialog first-open; “always first tab” vs Mode A |
| C-054 | Local/no injection | Yes | Yes | Yes | No | Yes | 🟢 CODE VERIFIED | No inject/telemetry code found |
| C-055 | Perf budget | Partial | Yes | Unknown | No | Unknown | 🟠 NOT PROVEN | Warmup/fast path exist; latency unmeasured |
| C-056 | Warm HWND | Yes | Yes | Yes | Partial (HWND listed) | Yes | 🟢 CODE VERIFIED | “Explorer type search popup” window present while idle |
| C-057 | Out of scope held | Yes | N/A | Yes | N/A | Yes | 🟢 CODE VERIFIED | No index/launcher; Number unbound |

---

# 5. What Is Actually Verified

Checked in **this** audit:

- `code-review-graph build` (fresh graph).
- `dotnet test -p:Platform=x64` → **Passed 630 / Failed 0 / Skipped 0**.
- Full wiring traces of session, dismissal, host, dialog-follow, lens settings (source + tests).
- Query builder emits `parent:"folder\"` (not recursive bare scope).
- Stale-error overwrite guard is present (`IsCurrentRender` on `SetError`).
- Uncommitted `FileDialogPickerKind` + navigator rewrite is included in the 630 pass.
- Processes observed: `SwiftLocate` from the Debug `win-x64` path, `Everything.exe` under Program Files, Explorer windows, and a warm WPF popup titled “Explorer type search popup”.

---

# 6. What Is Not Verified

- Typing in a real Explorer file list and seeing results (P0-01).
- Address bar / search box / rename / Notepad live safety (P0-09–12).
- Esc/Enter/Backspace against a live Explorer window.
- Alt+Tab / outside click / Explorer close while searching.
- Stopping Everything then typing (P0-15) and Everything-restart recovery (S-05).
- Dual-monitor / 125–200% DPI / flicker / focus-theft (P1 Window).
- 10k-file, 4h soak, hook latency, log growth.
- Classifier E/F/I in a quiet idle window (ledger debt #1).
- Real Startup-folder toggle after a Debug rebuild.
- Full Explorer → Open/Save **first-open** vs **return** on a live dialog (live tests cover navigator mechanics, not Features copy).
- Pixel colours of selected/hover rows.

**Runtime behaviour of type-to-search could not be independently verified by driving Explorer in this audit.**

---

# 7. Broken / Incomplete / Unwired Features

No core search path was found **unwired**.

Confirmed problems:

1. **Features window vs dialog-follow (C-051, C-053)**  
   Features says a file dialog **jumps when it appears**. Policy, service tests, and comments say the opposite: Explorer-then-dialog is **not a return** (`ExplorerFirst_DialogAfter_NotAReturn_NoSync`). Return (dialog already open → visit Explorer → come back) **does** sync.

2. **Features window vs tabs (C-009, C-010, C-053)**  
   Features says **only the first tab is used**. Code Mode A **does** pick the visible tab when `Shell.Windows` has sibling rows. Mode B still falls to tab 1. The window oversimplifies and is wrong for Mode A.

3. **Match highlight colour (C-031)**  
   BRD UX-005 and ledger still say matched text is **red**. Shipped token is **blue** (`#72B4FF`, comment “was red”). Tests pin the token, not redness.

4. **BRD/README still advertise superseded search rules**  
   README: “restricted recursively”. BRD §3.1: recursive + path display. Shipped: `parent:` children, name-only rows.

5. **Controller dialog-follow execution is untested**  
   Policy/service/navigator are tested. `TrackDialogFollow` / idle defer / moved-on / MarkSynced-on-success are **not** driven through `AppController`.

6. **Listary number shortcuts**  
   `SearchResultViewModel.Number` is computed and never bound. Correctly out of scope — leftover, not a shipped feature.

---

# 8. Cross-Feature / Whole-App Problems

| Feature A | Feature B | Expected | Actual path | Verified | Problem |
|---|---|---|---|---|---|
| Rapid typing | Stale guard | Newest wins, including failures | CTS + tracker + `IsCurrentRender` | Code + tests | None found |
| Session | Window/folder change | End old session, rebind | Slow path `IsBoundTo` → ContextLost → StartSession | Code + tests | Fast path skips folder-follow note (same folder, already noted) |
| Session | Dialog open | Search dismisses | Foreground → ForegroundLost | Code | **Race:** session-owned keys can still be swallowed until dismissal dispatcher runs |
| Dialog follow | Search | Independent | Follow runs even with no session | Code | None found |
| Dialog follow | In-window Explorer nav | Live folder refresh | `RefreshExplorerFolder` | Code + service tests | First-open can accidentally look like a return if folder changed |
| AND/OR / max results | Live session | Re-search under same guards | `RefreshAsync` | Code | Controller subscription not asserted |
| Popup scale | Session | Resize, no re-search, stay anchored | `SetPopupScale` + re-anchor | Render tests | Failed scale can swallow after pill moved |
| Features window | Dismissal | Reading does not end session | Own HWND / PID | Render + controller tests | None found |
| Tabs | Search + dialogs | Visible tab folder | Mode A title match; Mode B tab 1 | Code | Features copy says always tab 1 |
| Optimistic rows | “Searching…” footer | Honest state | Optimistic paint then SetSearching true | Code | Footer can say Searching while rows already show — design, not a lie about results |
| Warm HWND | Session visibility | Warm ≠ session | `IsSessionVisible` | Tests | None found |
| Hook | Any key | Never blocks | Capture+post | Code | Latency unmeasured |

---

# 9. Architecture & Maintainability Findings

Against `clean-maintainable-code`:

- **SOLID / SoC:** Domain tables (`KeyDispatchPolicy`, `KeyOwnershipPolicy`, `DialogFolderSyncPolicy`, `FileDialogPickerKind`, `ActivationPolicy`) are clean. `AppController` still executes too many jobs (hooks, tray, classify fast/slow, dialog-follow, activation). `SearchPopup` is a view **and** a settings product (clamp, copy, icon timer, Features lifetime).
- **DRY:** Tokenize/rank/highlight share `EverythingQueryBuilder.Tokenize`. Start-on-login paint is centralized. Empty `catch { }` is copy-pasted fail-soft culture (~systematic, documented).
- **KISS/YAGNI:** Unused `Number`; `TypeLabel` only used by tests.
- **SSOT:** Session query and settings have push copies; dialog HWND vs folder are two related facts with one policy. Acceptable if documented; Features copy is the real SSOT break.
- **UI/logic:** Popup tokenizes for highlight (reuse, OK). Popup owns engine-unavailable sentence (copy, should stay with host constant — it does use `UnavailableSentence`).
- **Security:** No secrets; logs hashed; no injection. Dialog Enter is the highest-risk Win32 surface; denylist is real.
- **A11y:** AutomationIds present; keyboard-first is the product. Number shortcuts not shipped.
- **No `*New/*V2/*Legacy` type forks. No TODO/FIXME/NotImplemented. No `async void`.**
- **Ledger drift:** lens “Explorer tabs” row was replaced by Features; `IconRevealDelayMs` listed as 500 ms, code is **250**.

These are maintainability / docs issues unless they cause wrong user behaviour (Features copy does).

---

# 10. Common Root Causes

**R-A — User-facing copy not updated when behaviour evolved**  
Affects C-031, C-051, C-053, README, BRD §3.1/§16, ledger delay/tabs row.  
Fix the copy (or change the code) **once** per behaviour, not with scattered comment patches.

**R-B — Dual-generation product docs**  
Starter BRD/TDD/README still contain recursive search, path lines, “future” popup size, Quick-save/open out of scope. Shipped FR deltas and Features window already moved on. Same class of issue as previous audit F-008.

**R-C — Dialog-follow controller is an untested adapter**  
Policy/service/navigator are proven in isolation. The idle/pool/moved-on/MarkSynced wiring lives only in `AppController.TrackDialogFollow`.

**R-D — Environmental live-proof debt**  
P0 “open Explorer and type” still depends on a quiet desktop + indexed fixture. Automated 630/630 does not replace TEST-PLAN §9.

**R-E — Fail-soft empty catch**  
Keeps the tray alive (required). Also hides scale/Features/steer failures. Not a feature defect by itself; it is why some UI lies are possible.

---

# 11. Implementation Plan

| Fix ID | Related Claims | Problem / Fix | Root Cause | Priority | Implementation Risk | Effort | Affected Areas | Dependencies | Verification Difficulty |
|---|---|---|---|---|---|---|---|---|---|
| F-001 | C-051, C-053 | Make Features (and any tooltip) match **on-return** dialog-follow, **or** change policy to first-open Listary behaviour after owner confirmation | R-A | **P1** | 🟢 Low if copy-only; 🔴 High if behaviour change | S / L | `FeaturesWindow.xaml`, possibly policy | Owner decision | Low (copy) / High (behaviour) |
| F-002 | C-009, C-010, C-053 | Features tabs sentence: Mode A visible tab when COM has rows; Mode B first tab | R-A | P2 | 🟢 Low | S | FeaturesWindow | None | Low |
| F-003 | C-031 | One colour: update BRD/ledger to blue, or token back to red | R-A | P3 | 🟢 Low | XS | `AI_LEDGER`, BRD, or `App.xaml` | Owner colour preference | Low |
| F-004 | docs | Reconcile README, BRD §3.1/§16, ledger lens-row + icon delay | R-B | P3 | 🟢 Low | S | docs + ledger | After F-001/F-002 wording | Low |
| F-005 | C-051 | Add AppController tests with fake `IFileDialogNavigator` for moved-on, empty HWND remember, MarkSynced-on-success | R-C | P2 | 🟡 Medium | M | AppControllerTests | None | Medium |
| F-006 | Session×dialog | Close session (or stop swallowing) **before** dialog keys can be eaten | integration | P1 | 🟡 Medium | M | HandleForeground / ownership | Careful with hook timing | High (live) |
| F-007 | C-052 | Confirmations without `?` but IDOK “Save” currently classify as Save | kind hole | P2 | 🟡 Medium | S | FileDialogPickerKind | F-001 if first-open enabled | Medium |
| F-008 | debt #10 | Ceiling SETTEXT/GETTEXT with `SendMessageTimeout` | hang risk | P2 | 🟡 Medium | S | NativeMethods | Owner approval (ledger) | Medium |
| F-009 | C-037, C-055, C-006, C-047, C-048 | Run TEST-PLAN §9 live protocol on a quiet machine | R-D | **P0 for release** | 🟢 Low (no code) | L (time) | — | Idle box + Bitdefender exception | High (time) |
| F-010 | maintainability | Split God files only if a later feature requires it | size | P3 | 🔴 High | L | Popup / Controller / Orchestrator | Do **not** do as a cleanup | High |

Do **not** patch Features, README, and BRD with three different tab/dialog stories.

---

# 12. Recommended Implementation Order

## Phase A — Tell the truth (copy / docs)

1. **F-001** — owner: is dialog-follow on-return or first-open? Then one sentence in Features.
2. **F-002** — tabs sentence.
3. **F-003 / F-004** — colour + stale README/BRD/ledger.

## Phase B — Core correctness remaining

4. **F-006** — session-owned keys vs newly focused dialog (if live repro exists).
5. **F-005** — controller dialog-follow tests so the uncommitted navigator cannot regress silently.
6. **F-007** — only if live `?`-less confirmations are in the user’s apps.

## Phase C — Release proof (not a code change)

7. **F-009** — TEST-PLAN §9. This is what actually moves the verdict toward 🟢.

## Phase D — Later

8. **F-008** SETTEXT timeout (owner-gated).
9. **F-010** God-file splits — only with a real feature, never as a rewrite.

---

# 13. High-Risk Change Warnings

### F-001 if implemented as **first-open steer** (not copy)

- **What could break?** Open/Save in every app: focus stolen from the filename box; accidental Save on Enter; confirmation boxes; Office custom titles.
- **Why risky?** Shared Win32 Enter + default-button park; in-flight lock; Explorer folder from Mode B tab 1.
- **Checkpoint:** commit/stash current tree **before** any policy change. Working tree is already dirty.
- **Test before:** live Open empty, live Save with typed name (existing navigator tests).
- **Test after:** Explorer folder A → Ctrl+S in Notepad → dialog shows A; confirmation “Save changes?” never steers; user typing in filename not yanked if they already focused it.
- **Split?** Keep on-return; only add first-open behind the same navigator after Features/owner confirm.

### F-006 session swallow vs dialog

- **What could break?** First letters in a Save dialog while a search popup was up; Enter in the dialog.
- **Why risky?** Hook swallow is on the hook thread; dismissal is dispatcher.
- **Checkpoint:** commit.
- **Test after:** start search, Alt+Tab to a dialog, type immediately.

### F-010 God-file split

- **What could break?** Every session path. Do not do this to “clean up.”

---

# 14. Checked vs Not Checked

## CHECKED

- Product contracts (BRD/TDD/TEST-PLAN/ledger/Features/UI labels).
- Architecture and composition root.
- Session, search, stale, dismissal, host, dialog, settings wiring in source.
- False-confidence sweep (TODO, async void, dead Number, SmokeTests).
- `dotnet test -p:Platform=x64` → **630/630**.
- `code-review-graph` build + architecture/communities/large-functions/dead-code/detect-changes (CLI).
- Process list: SwiftLocate + Everything x64 + Explorer; warm popup HWND name.

## NOT CHECKED

- Interactive type-to-search in Explorer.
- Live dismissal, activation, classifier, DPI, soak, Everything-restart.
- Toggling the user’s real Startup folder.
- Driving a real Open/Save from Explorer to prove Features copy.
- Pixel walkthrough of selected/hover colours.

Scripts `Verify-*.ps1` were **not re-run**. Old `test/*.png` files exist; ledger still treats E/F/I as outstanding.

---

# 15. Final Plain-English Summary

I checked what the application claims to do, traced those promises through the actual code, checked whether the features are properly connected, checked how the features interact with each other, and verified what could actually be verified.

**What is genuinely working (in the code, with a full passing test run):**  
You can treat SwiftLocate as a real tray app, not a mock-up. Typing in an Explorer file list is wired to a Listary-style popup, search is limited to the **current folder’s files and folders only** (not subfolders), results update as you type, old searches cannot overwrite new ones, Backspace does not close the popup, Esc does, Enter is set up to open files and move into folders in the same window, and Everything is the search engine. Settings on the magnifying-glass menu (AND/OR, how many results, popup size, start on login) are connected. File dialogs can be steered **when you return to a dialog after visiting Explorer**, and the navigator is careful not to press Save.

**What is not working as the app itself tells you:**  
The Features window says a Save/Open box **jumps as soon as it appears**. The code is written **not** to do that. It waits until you have gone back to Explorer and then returned to the dialog. The Features window also says **only the first Explorer tab** is used; the code can follow the visible tab in some Windows 11 layouts, and falls back to the first tab in others. The instruction docs still say matched letters are **red**; on screen they are **blue**.

**What is incomplete:**  
Live “open Explorer and type” proof, dual-screen/DPI, hours-long soak, and “stop Everything then type” were not done in this audit. Those are still the release gate.

**What is uncertain:**  
Whether you **want** dialogs to jump on first open (classic Listary) or only on return (what the code does). That is a product decision, not something the code can guess.

**What needs fixing:**  
First, make the Features window tell the truth (or change dialog behaviour after you confirm). Then fix the leftover docs. Then, on a quiet evening, run the real Explorer test list.

**What should be fixed first:**  
The Features window’s two over-claims (dialogs and tabs). They are the only user-facing “the app lies” problems found. They are small to change if we only correct the wording.

**What is risky to change:**  
Turning dialog-follow into first-open Save/Open steering. That touches Enter inside other programs’ dialogs.

**What requires the most effort:**  
Not coding — sitting through the live Explorer / DPI / soak checklist. The suite of 630 tests is strong on logic; it cannot type into Explorer for you.

---

## Self-check (anti-skim)

- Claims reconstructed first? **Yes.**
- Whole application (tray, search, popup, settings, host, dialogs, Features, logs)? **Yes.**
- Related claims grouped? **Yes.**
- Each claim traced into code? **Yes** (scorecard).
- Wiring distinguished from existence? **Yes.**
- Feature interactions? **Yes** (matrix).
- Whole app as one system? **Yes.**
- Async/state/lifecycle? **Yes** (CTS, warm HWND, rebind, dialog idle).
- False-confidence? **Yes** (SmokeTests, CreateDefault, HookLifecycle, snapshots).
- Defects vs debt separated? **Yes.**
- Common root causes? **Yes.**
- Priority ≠ Risk ≠ Effort? **Yes.**
- Fix dependencies? **Yes.**
- High-risk warnings? **Yes.**
- Checked vs Not Checked? **Yes.**
- Application unmodified? **Yes.** (Only this audit markdown was added.)
- `clean-maintainable-code` mapping/graph/ledger/honest verification? **Yes.** Graph MCP tools unavailable; CLI used; never faked.
- Anything skipped? **Live Explorer driving skipped** (user desktop busy: multiple Explorers, Edge, Bitdefender; hook+SendKeys is the known AV trip). Historical screenshots not reused as this audit’s proof.

---

## Before checklist (audit path)

```text
Intent: Full claims/wiring/E2E audit, no fixes
Context engine: code-review-graph 2.3.8; graph missing then built; CLI queried; MCP graph tools not connected
Gold-standard sibling: N/A (audit)
Reuse: N/A
Library decision: none needed
Files: none of the application edited
Risk: Low (read-only) for the audit itself; working tree already dirty
Checkpoint: none taken (no code changes)
Verification: dotnet test 630/630; process list; no interactive Explorer typing
```
