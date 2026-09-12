# Explorer Type Search — Business Requirements Document (BRD)

**Document version:** 2.0  
**Status:** Baseline for implementation  
**Date:** 2026-09-09  
**Product:** Explorer Type Search  
**Target OS:** Windows 10 and Windows 11, x64  
**Primary reference product:** Listary Type-to-Search UX  
**Mandatory search engine:** Everything

> **Authority note (2026-09-12):** the implementation contracts are `ExplorerTypeSearch-V1-Source/docs/BRD.md` (+ 2026-09-10 owner deltas), `docs/TDD.md`, and `docs/TEST-PLAN.md`. This v2.0 file is background context; where it differs, shipped behaviour wins — e.g. search scope is current-folder direct-children-only via `parent:` (owner decision 2026-09-10), not recursive.

---

## 1. Executive Summary

Explorer Type Search is a lightweight Windows utility that adds a Listary-style **type-to-search experience to Windows File Explorer**.

When the user is working inside a File Explorer folder and begins typing, the utility captures the intended search input, determines the active Explorer window and its current folder, queries the mandatory Everything search engine, and presents a compact floating result popup visually and behaviourally inspired by Listary.

The product is deliberately narrow in scope. It is **not** a general launcher, replacement for Explorer, custom indexing engine, content-search engine, clipboard manager, or Listary clone.

The core product proposition is:

> **Open any Explorer folder → start typing → instantly find matching files/folders in that folder → navigate/select/open them using the keyboard or mouse.**

The implementation must be designed from the beginning for autonomous AI-agent development and testing. The AI coding agent must be able to build, launch, inspect, operate, screenshot, diagnose, modify, rebuild and regression-test the application on a real Windows machine.

---

## 2. Product Vision

Make file navigation inside Windows Explorer feel as immediate as Listary's Type-to-Search feature while keeping the implementation small, fast, reliable and maintainable.

The application should feel like an invisible enhancement to Explorer rather than a separate application.

---

## 3. Goals

### G1 — Instant type-to-search
Typing in an eligible Explorer context should initiate a search without requiring Ctrl+F or manually opening a search box.

### G2 — Current-folder relevance
Searches must be scoped to the folder currently displayed by the active Explorer window according to the defined V1 scope.

### G3 — Everything-powered search
Everything is a mandatory prerequisite and the application's search layer must use the official Everything SDK/IPC rather than implementing its own index.

### G4 — Listary-like interaction
The visual presentation, popup behaviour, keyboard interaction, timing and result interaction should be based on observed Listary behaviour.

### G5 — Minimal footprint
The application should run continuously in the background with low CPU, memory and handle usage.

### G6 — Safe keyboard interception
The utility must not interfere with normal typing in other applications and must avoid interfering with Explorer controls where the feature is not intended to operate.

### G7 — Full AI testability
All critical application behaviour must be automatable and observable by an AI coding agent using Windows UI Automation, `winapp ui`, application diagnostics and deterministic automated tests.

---

## 4. Non-Goals

V1 must not include:

- global application launcher
- web search
- clipboard manager
- command palette
- custom file indexer
- file-content/full-text indexing
- OCR
- PDF text indexing
- application search
- email search
- cloud search
- custom database of all files
- Explorer replacement
- Explorer shell replacement
- synchronization service
- telemetry service
- account/login system

Any such feature requires a new approved scope decision.

---

## 5. Target Users

Primary user:

- Windows power user who frequently navigates folders in File Explorer.
- Wants Listary-like type-to-search without installing or using the rest of Listary.
- Already has Everything installed or is willing to install it.

The product is designed to be usable without technical knowledge.

---

## 6. Primary User Journey

1. User launches Explorer Type Search.
2. Application starts in the Windows notification area/system tray.
3. User opens a folder in File Explorer.
4. User begins typing.
5. Application determines that the foreground window is an eligible Explorer context.
6. Application determines the current Explorer folder.
7. A search session starts.
8. A compact popup appears in the intended Listary-like position.
9. The typed query is displayed.
10. Results are queried from Everything, restricted to the active folder.
11. Results appear progressively/quickly without blocking Explorer.
12. User can continue typing, backspace, navigate, cancel, or activate a result.
13. On activation, the expected file/folder action occurs in Explorer.
14. The popup closes when the session ends.
15. Explorer remains responsive throughout.

---

## 7. Functional Requirements

### FR-001 — Background operation
The application shall run primarily as a background/tray utility.

### FR-002 — Explorer detection
The application shall identify the current foreground window and determine whether it is an eligible Windows File Explorer window.

### FR-003 — Active Explorer context
The application shall resolve the current navigation location/folder for the active Explorer window.

### FR-004 — Search session initiation
A printable character typed in an eligible Explorer file-list context shall be capable of starting a search session.

The exact eligible contexts and exclusions shall be defined through reference observation and acceptance tests.

### FR-005 — Query editing
The search session shall support, subject to the final Listary-reference behaviour:

- printable characters
- spaces
- digits
- punctuation where supported
- Backspace
- Escape
- Enter
- arrow-key navigation
- other explicitly approved navigation shortcuts

### FR-006 — Search cancellation
Escape shall cancel the active search session and close the popup.

### FR-007 — Query update
Every meaningful query change shall cause the displayed results to be updated.

### FR-008 — Search cancellation/versioning
If a newer query is issued before an earlier search completes, stale results must never replace newer results.

### FR-009 — Everything integration
All production searches shall be executed through the official Everything SDK/IPC.

### FR-010 — Everything prerequisite
The application shall detect whether Everything is available and operational.

If Everything is unavailable, the application shall fail gracefully and explain the prerequisite without crashing Explorer.

### FR-011 — Folder restriction
The search query shall be restricted to the active Explorer folder according to the approved V1 search-scope rule.

### FR-012 — Result presentation
The popup shall display matching files/folders with sufficient information to distinguish them.

Minimum result information:

- item name
- item type/icon
- relevant path/context where required
- selection state

### FR-013 — Result navigation
The user shall be able to navigate results using keyboard controls defined by the reference behaviour.

### FR-014 — Result activation
The user shall be able to activate the selected result.

The exact action for files and folders shall be established from the reference behaviour and documented in the UX specification.

### FR-015 — Mouse interaction
The popup shall support appropriate mouse selection and activation without requiring keyboard-only operation.

### FR-016 — Popup positioning
The popup shall be positioned relative to the active Explorer window rather than blindly relative to the entire desktop.

### FR-017 — Multi-monitor support
The popup shall remain within visible work-area boundaries and correctly follow the Explorer window across monitors.

### FR-018 — DPI support
The UI shall behave correctly under common Windows display scaling settings.

### FR-019 — Explorer switching
Switching between Explorer windows shall immediately update the application context.

### FR-020 — Explorer closure/restart
If Explorer closes or restarts, the application shall recover without requiring a reboot or application restart.

### FR-021 — Everything restart/recovery
If Everything temporarily becomes unavailable, the application shall detect the condition, stop issuing invalid calls, recover when possible, and remain stable.

### FR-022 — No interference outside Explorer
Typing in unrelated applications shall remain unaffected.

### FR-023 — No unintended interference
The application shall not activate search while the user is in excluded Explorer controls such as an address bar, native search box, rename operation, dialog or other context where the feature would conflict with normal input, unless the reference behaviour explicitly requires it.

### FR-024 — Logging
The application shall maintain structured diagnostic logs sufficient to diagnose:

- Explorer detection
- current folder resolution
- search-session transitions
- query IDs
- Everything availability
- search duration
- result count
- popup state
- exceptions
- recovery events

### FR-025 — Diagnostics
A test/debug mode shall expose non-sensitive internal state needed by automated tests.

---

## 8. UX Requirements

### UX-001 — Reference-first
The screenshot supplied by the product owner and the installed Listary implementation are behavioural/visual references.

The agent must observe the real reference product rather than inventing behaviour.

### UX-002 — No conventional main window
Normal operation shall not require a large application window.

### UX-003 — Floating popup
The result UI shall be a compact floating surface.

### UX-004 — Visual hierarchy
The popup shall make the query and selected result immediately understandable.

### UX-005 — Selection visibility
The selected result must be visually obvious.

### UX-006 — Compactness
The popup must not unnecessarily obscure the Explorer content.

### UX-007 — Keyboard-first operation
A user should be able to complete common searches without touching the mouse.

### UX-008 — Fast appearance
The popup should appear quickly enough to feel attached to the user's typing rather than like a separately launched application.

### UX-009 — No focus theft unless required
The popup should not unnecessarily steal keyboard focus from Explorer. The final mechanism must be validated carefully because keyboard routing is central to the feature.

### UX-010 — Dismissal
The popup shall disappear cleanly when the search session ends.

### UX-011 — Accessibility/testability
All important controls and result items must have stable AutomationIds and meaningful accessible names.

---

## 9. Reference Behaviour Specification Process

Because Listary's implementation is proprietary, the project shall reproduce **observable behaviour**, not copy source code or implementation details.

Before finalising behaviour, the AI agent shall document Listary observations for:

1. first character
2. repeated characters
3. fast typing
4. slow typing
5. Backspace
6. Escape
7. Enter
8. Up/Down
9. Home/End
10. spaces
11. punctuation
12. digits
13. no result
14. one result
15. many results
16. file result
17. folder result
18. hidden item
19. duplicate names
20. long names
21. multiple Explorer windows
22. Explorer tabs
23. address bar focused
24. Explorer search box focused
25. rename mode
26. context menu
27. Explorer navigation during search
28. window movement/resizing
29. multi-monitor
30. DPI scaling
31. Explorer restart
32. Listary popup positioning
33. popup dismissal
34. result activation
35. any visible keyboard shortcuts

Observed behaviour must be captured in a versioned reference matrix.

---

## 10. Search Semantics

### Default V1 intent

The query is a filename/folder-name search constrained to the current Explorer folder.

### Search engine

Everything.

### Search mode

The implementation should use Everything's native search semantics rather than creating a second matching algorithm unless a specific UX requirement requires client-side ranking.

### Ranking

Do not invent a custom ranking algorithm in V1.

First determine what Everything returns under the chosen query/sort configuration and compare it with Listary's observed order.

If ranking parity requires a client-side ranking layer, document and test it explicitly.

### Result limit

Use a bounded result count suitable for the popup, while allowing keyboard navigation to remain predictable.

The exact value shall be configurable internally and validated by testing rather than hard-coded without evidence.

---

## 11. Performance Requirements

The application must feel instantaneous.

### PR-001
Keyboard hook callback must remain extremely short and must not perform search, COM, filesystem or WPF work.

### PR-002
Everything queries must not block the WPF UI thread.

### PR-003
Stale asynchronous search results must be discarded.

### PR-004
The application shall avoid unbounded result materialisation.

### PR-005
Repeated typing shall not cause thread/task accumulation.

### PR-006
Search popup rendering shall not cause visible Explorer lag.

### PR-007
Long-running idle operation must not cause meaningful memory growth.

### PR-008
The agent shall run soak tests and collect CPU, memory, handles and thread counts.

Suggested V1 acceptance targets:

- no visible Explorer freeze during normal operation
- no application UI hang >100 ms caused by our code in normal search
- no sustained high CPU while idle
- no unbounded memory growth during repeated search sessions
- no leaked keyboard hooks or popup windows after shutdown

These are acceptance targets; measured values must be recorded by the agent on the actual test machine.

---

## 12. Reliability Requirements

The application must survive:

- Explorer restart
- Explorer window closure
- Explorer window switching
- Everything restart
- Everything temporary unavailability
- rapid typing
- rapid search cancellation
- repeated open/close cycles
- display/DPI changes where practical
- application restart
- sleep/resume where practical

The application must not crash Explorer.

---

## 13. Security and Privacy

- No cloud service is required.
- No user files are uploaded.
- No file contents are read for V1 search.
- Search requests are local.
- Logs must avoid storing unnecessary personal file paths in production diagnostics.
- Debug logging may expose paths only when explicitly enabled.
- No administrator privilege should be required unless a verified technical requirement arises.
- The application must not install hooks or services beyond what is required for the feature.

---

## 14. AI Testability Requirements

### ATR-001
All interactive WPF elements shall expose stable AutomationIds.

### ATR-002
The application shall provide a deterministic test mode.

### ATR-003
The test harness shall create isolated test folders and known files.

### ATR-004
The test harness shall verify Everything before E2E execution.

### ATR-005
The agent shall be able to inspect the live application through Windows UI Automation.

### ATR-006
The agent shall be able to capture screenshots.

### ATR-007
The agent shall be able to send keyboard input for scenarios UIA cannot directly drive.

### ATR-008
The application shall expose diagnostics/logs for root-cause analysis.

### ATR-009
The test suite shall separate environment failures from application failures.

### ATR-010
The complete E2E path shall be tested against real Explorer and real Everything.

Microsoft's current Windows tooling explicitly supports `winapp ui inspect`, `screenshot`, `search`, `invoke`, `click`, `set-value`, and `send-keys` for Windows UI automation, including WPF and Win32 applications. It also documents CI use and stable targeting by HWND. citeturn0search0turn0search1

---

## 15. Acceptance Criteria

V1 is accepted only when:

1. Everything is detected and used through its SDK.
2. Explorer folder resolution works for supported Explorer states.
3. Typing in an eligible Explorer context starts a search.
4. Search results are scoped correctly.
5. Query updates are responsive.
6. Backspace works.
7. Escape works.
8. Keyboard navigation works.
9. Result activation works.
10. Popup positioning is correct.
11. Multiple Explorer windows work.
12. Explorer restart recovery works.
13. Everything restart/recovery works.
14. Typing in unrelated applications is unaffected.
15. Excluded Explorer controls do not unexpectedly trigger search.
16. No critical exceptions occur during the automated suite.
17. UI Automation can inspect the popup and results.
18. The AI agent can run the E2E suite without manual interaction.
19. Visual regression checks pass against approved reference states.
20. Stress/soak tests pass.
21. The application can run continuously without observable degradation.
22. The AI agent has repeated the build/test/fix/regression loop until all mandatory tests pass.

---

## 16. Definition of Done

A feature is not "done" because it compiles.

Done means:

- implementation complete
- build passes
- unit tests pass
- integration tests pass
- E2E tests pass
- UI automation passes
- screenshots inspected
- performance checks pass
- failure/recovery tests pass
- regression suite passes
- logs reviewed
- no known P0/P1 defects
- documentation updated
- acceptance evidence stored

---

## 17. Future Scope

Only after V1 is stable:

- optional global Everything search
- configurable search scope
- configurable keyboard activation
- richer ranking
- settings UI
- theme options
- startup configuration
- installer/updater
- optional portable mode
- accessibility refinements
- additional Explorer surfaces

No future feature may compromise V1 responsiveness.

---

## 18. Authoritative Decision Log

### D-001 — Everything is mandatory
Decision: Yes.

Reason: eliminates the need to build an indexing/search engine and aligns with the user's existing environment.

Everything's official SDK is an IPC wrapper and requires Everything to be running. It supports search, path matching, result retrieval and x64 DLL usage. citeturn1search0turn1search2

### D-002 — WPF
Decision: Yes.

Reason: mature Windows desktop framework, suitable for a custom borderless popup, and compatible with Windows UI Automation. WPF is supported on modern .NET and .NET 10 includes WPF performance/UI improvements. citeturn2search0turn2search1

### D-003 — .NET 10
Decision: Yes.

Reason: current LTS release as of this document date, supported through November 14, 2028. citeturn2search12

### D-004 — AI-testability is a product requirement
Decision: Mandatory.

Reason: the owner is using autonomous/vibe coding and requires the agent to build and test the product end-to-end.

### D-005 — No custom search index
Decision: Yes.

Reason: Everything already supplies the required search/index capability. citeturn1search0
