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
- Single process. `AppController` (thin adapter + `CreateDefault` composition root) coordinates: `KeyboardHookService` → `ExplorerContextService` → `SearchOrchestrator` → `EverythingSearchService` → `UI/SearchPopup` → `ExplorerSelectionService`. `Start` queues one ApplicationIdle warmup (transparent popup Show/Hide + COM + screens + common icons) so the first keystroke skips the 500-800ms cold bills.
- Boundaries (do not cross): no Everything P/Invoke in WPF; no COM in popup; hook callback captures vk + modifiers + enqueues and returns (session-owned keys swallowed per `KeyOwnershipPolicy`, everything else passes); no blocking work on the WPF UI thread.
- `SearchOrchestrator` owns session binding (HWND+folder+query), request tracker, per-request CTS, both stale guards; seams `ISearchService` / `ISearchPopup` / `IUiInvoker` behave identically in prod and tests. TDD §6 rebind: FileList keystroke in a new HWND/folder ends the old session (`context`). OR-mode fan-out (one single-word SDK call per word, merged distinct by path, ranked globally — same guards; no OR-query syntax is ever emitted); mode read live from `SearchSettings` per dispatch, toggle re-runs via `RefreshAsync`.
- Everything SDK is process-global: one STATIC serialized gate; `EverythingLive` xUnit collection never runs parallel; monotonic request IDs, stale results never render.
- Build: `RuntimeIdentifier=win-x64` → `bin\x64\...`; always `-p:Platform=x64`; `dotnet build -warnaserror` + `dotnet test` must pass. Release ships as self-contained FOLDER publish via `scripts/Build-Release.ps1`; `PublishSingleFile` is `false` in the csproj (single-file banned: deterministic startup crash in WPF HwndSubclass, proven 2026-09-10).

## Shared/Reusable modules (name — purpose — location)
- SearchPopup — borderless NOACTIVATE popup, dark preview theme (640x450), icon tile + name + meta + pill rows, query line at BOTTOM + status/hints bar — `UI/SearchPopup.xaml(.cs)` (AutomationIds: `.Popup/.QueryText/.ResultsList/.Status`; rows carry none by design)
- EverythingSearchService — sole P/Invoke owner, STATIC gate; query text ONLY from builder — `Services/EverythingSearchService.cs` (`Everything64.dll` `<Link>`-flattened to output root)
- EverythingQueryBuilder — sole query owner (`parent:"<folder>\"` + per-word AND join; `Tokenize` single word source for SDK/rank/highlight; fail-fast on empty/`"`-in-folder; words capped at 8) — `Services/EverythingQueryBuilder.cs`
- SearchResultRanker — sole relevance owner (name-contains ground truth; tiers: phrase-prefix → phrase → same-order → any-order → first-word → other-word, AND/OR; `VisibleCap` 50 + `Cap` truncated flag; service over-fetches 100) — `Services/SearchResultRanker.cs`
- MatchHighlighter — sole match-split owner (per-word gap/match `NamePart`s via `MultiSplit`, longest-win; view builds Runs via behavior) — `Services/MatchHighlighter.cs`
- FileExtensionCategory — sole extension→pill-category owner (`Classify`/`PillText`/`TypeLabel`; folder wins, `.url`→Shortcut, `.html`→Web; pill shows the extension WITHOUT its dot: `PDF`, `FILE`/`FOLDER` unchanged) — `Services/FileExtensionCategory.cs`
- SearchSettings / SearchMatchMode — persisted AND/OR preference (`%LocalAppData%\ExplorerTypeSearch\settings.json`, fail-soft to AND) — `Services/SearchSettings.cs`, `Services/SearchMatchMode.cs`
- HighlightPartsBehavior — parts→Runs wiring inside one TextBlock (whole-name ellipsis intact; brushes from `App.xaml` tokens) — `UI/HighlightPartsBehavior.cs`
- ExplorerSelectionService — `OpenPath` primary (files), `TryNavigateExistingWindow` primary (folders), `/select` last resort; `TrySyncSelection` mirrors via `ISelectionSync` — `Services/ExplorerSelectionService.cs` (`ShellSelectionSync` trailing-merges bursts: O(1) accept + one COM mirror ~80ms after last move, so held arrows can't queue seconds of blocked UI)
- ShellWindowLocator — sole Shell-COM window lookup (`UseSessionWindow`, fail-closed; `Warmup` spins the COM server at idle) — `Services/ShellWindowLocator.cs`
- GlobalHook — shared hook install/uninstall core for keyboard/mouse (foreground watcher excluded: different contract) — `Services/GlobalHook.cs`
- Interop.NativeMethods — sole generic window P/Invoke (`GetRootWindow` GA_ROOT rule, rect/DPI/ex-styles/`GetKeyState`, dialog-follow `SendMessageTimeout` commit + `GetParent` + child-lookup/text `EnumChildWindows`/`GetDlgCtrlID`/`SendMessageText` + dialog control IDs) — `Interop/NativeMethods.cs`
- KeyDispatchPolicy / KeyOwnershipPolicy — pure routing / swallow tables; controller executes — `Services/KeyDispatchPolicy.cs`, `Services/KeyOwnershipPolicy.cs`
- SessionDismissalPolicy — sole attention-loss decider (foreground-move / outside-click end it; idle never; no keystroke does) — `Services/SessionDismissalPolicy.cs` (controller executes two extra guards the policy cannot see: tray/lens menu open, and LEFT-button-only dismissal — right-click opens menus, notably the tray's own, and must never end the session)
- SessionWindowBinding — HWND+title+focus-class triple, per-keystroke fast path (any mismatch → slow verified path) — `Services/ExplorerContext.cs`
- DialogFolderSyncService — Listary Quick Switch parity: last-Explorer-folder + per-dialog return/synced state (sequence-versioned, capped at 64); pure decisions in `DialogFolderSyncPolicy`, navigation via `IFileDialogNavigator`/`FileDialogNavigator` (pure Win32: Edit-1148 + empty-only + CBN_EDITCHANGE notify + IDOK commit with timeout ceiling — bare SETTEXT reverts, posted Enter ignored, proven live; post-commit address-fingerprint verify; UIA proven blind to the dialog bottom pane — never use it here; Save dialogs with typed filenames never touched) — `Services/DialogFolderSyncService.cs`
- AppLogger / AppLogFileSink — closed vocab, no free-text PII slots (counts/timings/hashes only); JSONL sink, hook stays log-free — `Services/AppLogger.cs`, `Services/AppLogFileSink.cs`

## State ownership (what lives where)
- `SearchOrchestrator`: session binding, `_query`/`_querySelected`, request tracker, per-request CTS (volatile active flag read by hook thread; render-guard re-checks on UI thread). `CancelSession` is the sole popup-hide path, silent when idle.
- Match mode lives in `SearchSettings` (app-level, persisted); orchestrator reads it per dispatch, never caches it. Lens-menu clicks are suppressed from outside-click dismissal while the menu is open (`SearchPopup.IsMenuOpen`).
- Ephemeral view state (list contents, highlight, status text) lives in `SearchPopup`; shareable session state never duplicates into the view.
- Dialog-follow state lives in `DialogFolderSyncService` (last folder + per-dialog first-seen pin/synced folder); the controller feeds it from foreground changes + FileList keystrokes and executes deferred idle navigation (re-verified foreground, fail-closed).

## Known conventions (naming, styling, folder structure)
- Smallest valid change; reuse the gold-standard sibling; never delete/weaken a test; never swallow errors (fail-safe/fail-closed with rationale only); fix root causes.
- Folders: `src/ExplorerTypeSearch/` (`Services/`, `UI/`, `Interop/`), `tests/`, `scripts/`, `docs/`; one concept = one owner file, no `*New/*V2` duplicates.
- Theme: colors/type/spacing/radii live as `App.xaml` tokens (popup geometry, selection/hover/match/pill colors, font + spacing scales); never hard-code chrome. Token TYPE must match the property (`ColumnDefinition.Width` takes `GridLength`, not `Double` — mistyped tokens compile but crash first render; pinned by `SearchPopupRenderTests`). Stable `AutomationId`s, never renamed without updating tests.
- Session editing (FR-011/FR-011a/FR-021/FR-013): Backspace/word-chords/Left/Right/Delete NEVER end a session — empty parks as "Type to search"; Ctrl+Backspace/Delete eat one word from opposite ends (no caret); Ctrl+A selects query (append replaces); Home/End jump first/last OUR result. Result rows show icon + name + type meta + extension pill (paths internal). Status bar shows result count / state + keyboard hints; count digits are `StatusCountFontWeight` (Bold), the " result(s)" label is not; more-than-cap uses the same slot/bold digits as "Showing the top N" (`truncated` is passed in, never inferred from length 50); the hint strip is vertically centered between the query bar and the popup bottom border (`StatusBarMargin` top = `PopupPadding`, bottom 0 so padding is not double-counted — pinned by `SearchPopupRenderTests`).
- No sleeps as synchronization (state-based waits); no blocking work on UI/hook threads; `SetResults(results, query, truncated)` carries the rendering query so superseded lists can't mis-tint.
- Scroll-to-top verdict (proven live 2026-09-10, keep unless owner approves otherwise): `SelectItem` position flags are inert on Win11 DirectUIHWND — ENSUREVISIBLE stands, no placebo flags.

## Active tech debt (numbered, max 10)
1. E2E classifier E/F/I (+ provisional E menu path) outstanding — rerun `Verify-Classifier -Include E,F,I` in a quiet idle window.
2. Foreground E2E needs a Bitdefender exception for build folder/DLL/harness (user decision; never change AV autonomously) + idle box (hook+SendKeys harness trips heuristics; scripts gate with `ENVIRONMENT-BLOCKED` exit 2).
3. Soak/stress (4h+, 10k-file, Everything-restart) not completed — blocks production release.
4. Hook latency instrumentally unmeasured (owner feel-check); Debug-trace volume + log growth under soak untested.
5. Live-Everything tests flake intermittently in-suite (~10%; pass in isolation — live-indexer timing): captured 2026-09-10 as `EverythingConcurrencyTests.ConcurrentScopedSearchesStayInTheirOwnFolder` and `EverythingQueryBuilderLiveTests.EscapedQueries_MatchLive` — still under investigation.
6. Same-name file+folder collision picks first match (TDD §7.5).
7. MSBuild incremental staleness after external file restore — build `--no-incremental` then.
8. Live-pixel confirmation outstanding for row states / match highlight / geometry tokens (owner walkthrough P1-10).

## Last verified: 2026-09-11
