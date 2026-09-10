# AI LEDGER & ARCHITECTURE SOURCE OF TRUTH

> **AI DIRECTIVE:** You MUST read this file before modifying the codebase.
>
> **Sources of truth:** Root `BRD.md` / `TDD.md` / `TEST-STRATEGY.md` (v2.0) are the product contracts.
> Snapshot of current truth — not a change log (history lives in git).

## Stack
- C#, .NET 10 LTS, WPF, Win32 + Shell COM, Everything SDK (`Everything64.dll`, mandatory search engine, validated baseline 1.4.1.1030); xUnit + FlaUI UIA3 (tests; no `winapp ui` per owner decision)
- Product: Listary-style type-to-search inside Windows File Explorer; current-folder DIRECT CHILDREN ONLY (`parent:` scope — the old recursive bare scope is banned); prefix matches first, then alphabetical; Enter opens immediately (`ShellExecute`, `explorer.exe /select` fallback only). No custom index/launcher/content search.
- Standing constraints: Everything mandatory (upgrade only if SDK requires); no automation framework beyond FlaUI UIA3 without owner approval; Augment-only agent setup, no MCP wiring (owner decision 2026-09-10).

## Architecture (1 line per module)
- Single process. `AppController` (thin adapter + `CreateDefault` composition root) coordinates: `KeyboardHookService` → `ExplorerContextService` → `SearchOrchestrator` → `EverythingSearchService` → `UI/SearchPopup` → `ExplorerSelectionService`.
- Boundaries (do not cross): no Everything P/Invoke in WPF; no COM in popup; hook callback captures vk + modifiers + enqueues and returns (session-owned keys swallowed per `KeyOwnershipPolicy`, everything else passes); no blocking work on the WPF UI thread.
- `SearchOrchestrator` owns session binding (HWND+folder+query), request tracker, per-request CTS, both stale guards; seams `ISearchService` / `ISearchPopup` / `IUiInvoker` behave identically in prod and tests. TDD §6 rebind: FileList keystroke in a new HWND/folder ends the old session (`context`).
- Everything SDK is process-global: one STATIC serialized gate; `EverythingLive` xUnit collection never runs parallel; monotonic request IDs, stale results never render.
- Build: `RuntimeIdentifier=win-x64` → `bin\x64\...`; always `-p:Platform=x64`; `dotnet build -warnaserror` + `dotnet test` must pass.

## Shared/Reusable modules (name — purpose — location)
- SearchPopup — borderless NOACTIVATE popup, query line at BOTTOM — `UI/SearchPopup.xaml(.cs)` (AutomationIds: `.Popup/.QueryText/.ResultsList/.Status`; rows carry none by design)
- EverythingSearchService — sole P/Invoke owner, STATIC gate; query text ONLY from builder — `Services/EverythingSearchService.cs` (`Everything64.dll` `<Link>`-flattened to output root)
- EverythingQueryBuilder — sole query owner (`parent:"<folder>\"` + `NormalizeText` shared with ranker; fail-fast on empty/`"`-in-folder) — `Services/EverythingQueryBuilder.cs`
- SearchResultRanker — sole relevance owner (name-contains ground truth, prefix-first, capped; service over-fetches 100) — `Services/SearchResultRanker.cs`
- MatchHighlighter — sole match-split owner (first case-insensitive occurrence → Before/Match/After; view binds 3 Runs) — `Services/MatchHighlighter.cs`
- ExplorerSelectionService — `OpenPath` primary (files), `TryNavigateExistingWindow` primary (folders), `/select` last resort; `TrySyncSelection` mirrors via `ISelectionSync` — `Services/ExplorerSelectionService.cs`
- ShellWindowLocator — sole Shell-COM window lookup (`UseSessionWindow`, fail-closed) — `Services/ShellWindowLocator.cs`
- GlobalHook — shared hook install/uninstall core for keyboard/mouse (foreground watcher excluded: different contract) — `Services/GlobalHook.cs`
- Interop.NativeMethods — sole generic window P/Invoke (`GetRootWindow` GA_ROOT rule, rect/DPI/ex-styles/`GetKeyState`) — `Interop/NativeMethods.cs`
- KeyDispatchPolicy / KeyOwnershipPolicy — pure routing / swallow tables; controller executes — `Services/KeyDispatchPolicy.cs`, `Services/KeyOwnershipPolicy.cs`
- SessionDismissalPolicy — sole attention-loss decider (foreground-move / outside-click end it; idle never; no keystroke does) — `Services/SessionDismissalPolicy.cs`
- SessionWindowBinding — HWND+title+focus-class triple, per-keystroke fast path (any mismatch → slow verified path) — `Services/ExplorerContext.cs`
- AppLogger / AppLogFileSink — closed vocab, no free-text PII slots (counts/timings/hashes only); JSONL sink, hook stays log-free — `Services/AppLogger.cs`, `Services/AppLogFileSink.cs`

## State ownership (what lives where)
- `SearchOrchestrator`: session binding, `_query`/`_querySelected`, request tracker, per-request CTS (volatile active flag read by hook thread; render-guard re-checks on UI thread). `CancelSession` is the sole popup-hide path, silent when idle.
- Ephemeral view state (list contents, highlight, status text) lives in `SearchPopup`; shareable session state never duplicates into the view.

## Known conventions (naming, styling, folder structure)
- Smallest valid change; reuse the gold-standard sibling; never delete/weaken a test; never swallow errors (fail-safe/fail-closed with rationale only); fix root causes.
- Folders: `src/ExplorerTypeSearch/` (`Services/`, `UI/`, `Interop/`), `tests/`, `scripts/`, `docs/`; one concept = one owner file, no `*New/*V2` duplicates.
- Theme: colors/type/spacing/radii live as `App.xaml` tokens (popup geometry, selection/hover/match colors, font + spacing scales); never hard-code chrome. Stable `AutomationId`s, never renamed without updating tests.
- Session editing (FR-011/FR-011a/FR-021/FR-013): Backspace/word-chords/Left/Right/Delete NEVER end a session — empty parks as "Type to search"; Ctrl+Backspace/Delete eat one word from opposite ends (no caret); Ctrl+A selects query (append replaces); Home/End jump first/last OUR result. Result rows show icon + name only (paths internal).
- No sleeps as synchronization (state-based waits); no blocking work on UI/hook threads; `SetResults(results, query)` carries the rendering query so superseded lists can't mis-tint.
- Scroll-to-top verdict (proven live 2026-09-10, keep unless owner approves otherwise): `SelectItem` position flags are inert on Win11 DirectUIHWND — ENSUREVISIBLE stands, no placebo flags.

## Active tech debt (numbered, max 10)
1. E2E classifier E/F/I (+ provisional E menu path) outstanding — rerun `Verify-Classifier -Include E,F,I` in a quiet idle window.
2. Foreground E2E needs a Bitdefender exception for build folder/DLL/harness (user decision; never change AV autonomously) + idle box (hook+SendKeys harness trips heuristics; scripts gate with `ENVIRONMENT-BLOCKED` exit 2).
3. Soak/stress (4h+, 10k-file, Everything-restart) not completed — blocks production release.
4. Hook latency instrumentally unmeasured (owner feel-check); Debug-trace volume + log growth under soak untested.
5. ~7% intermittent 1-test failure under investigation (fast-fail signature, name never captured).
6. Same-name file+folder collision picks first match (TDD §7.5).
7. MSBuild incremental staleness after external file restore — build `--no-incremental` then.
8. Live-pixel confirmation outstanding for row states / red highlight / geometry tokens (owner walkthrough P1-10).

## Last verified: 2026-09-10
