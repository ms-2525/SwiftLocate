# Explorer Type Search — Technical Design Document (TDD)

**Document version:** 2.0  
**Status:** Implementation baseline  
**Date:** 2026-09-09  
**Runtime:** .NET 10 LTS  
**UI:** WPF  
**Architecture:** Native Windows desktop + Everything SDK  
**Testability:** Windows UI Automation + winapp ui + automated test harness

---

## 1. Technical Objective

Implement a small, background Windows utility that integrates with File Explorer and provides a Listary-style type-to-search experience using Everything as the mandatory search engine.

The architecture must prioritise:

1. responsiveness
2. Explorer safety
3. deterministic behaviour
4. minimal complexity
5. full AI-agent testability
6. diagnosability
7. graceful recovery

---

## 2. Technology Stack

| Layer | Technology |
|---|---|
| Language | C# |
| Runtime | .NET 10 LTS |
| Desktop UI | WPF |
| Target | Windows 10/11 x64 |
| Explorer integration | Win32 + Shell COM |
| Keyboard interception | Win32 low-level keyboard hook |
| Search | Everything SDK/IPC |
| UI automation | Windows UI Automation |
| AI UI interaction | Windows `winapp ui` |
| Automated tests | xUnit |
| Optional deterministic UI helper | FlaUI UIA3 |
| Scripts | PowerShell |
| Logging | Microsoft.Extensions.Logging or equivalent lightweight structured logger |
| Configuration | JSON/local settings |
| Packaging | Self-contained x64 publish / installer added later |
| Source control | Git |

.NET 10 is the current LTS line as of 2026-09-09, with support through 2028-11-14. citeturn2search12

WPF is a Windows-only desktop UI framework on modern .NET and remains appropriate for the custom popup required here. citeturn2search5

---

## 3. High-Level Architecture

```text
┌───────────────────────────────────────────────────────────┐
│                     AI TEST AGENT                         │
│  Build → Launch → Inspect → Act → Screenshot → Assert    │
└────────────────────────────┬──────────────────────────────┘
                             │
                    Windows UI Automation
                             │
        ┌────────────────────▼────────────────────┐
        │       Explorer Type Search Process      │
        │                                         │
        │  AppController                          │
        │       │                                 │
        │       ├── ExplorerContextService        │
        │       ├── KeyboardHookService           │
        │       ├── SearchSessionController       │
        │       ├── EverythingSearchService       │
        │       ├── ResultCoordinator              │
        │       ├── PopupPositioningService       │
        │       ├── ExplorerSelectionService      │
        │       └── DiagnosticsService            │
        │                                         │
        │                 WPF Popup               │
        └───────────────┬─────────────────────────┘
                        │
                 Everything SDK/IPC
                        │
                        ▼
                  Everything.exe
                        │
                        ▼
                Windows file index
```

---

## 4. Process Model

Prefer a single process for V1 unless a proven isolation requirement emerges.

Main process responsibilities:

- tray/background lifetime
- keyboard hook
- Explorer context
- search orchestration
- popup UI
- Everything SDK calls
- diagnostics

Do not introduce Windows services, drivers, helper processes or elevated processes without a demonstrated requirement.

---

## 5. Threading Model

### UI thread

Responsible only for:

- WPF popup
- UI state
- UI rendering
- UI-bound collections

### Hook callback thread

Responsible only for:

- quickly reading the keyboard event
- filtering obviously irrelevant events
- queueing an application-level input event
- returning immediately

Never perform inside the hook callback:

- Everything SDK calls
- COM navigation queries
- filesystem operations
- WPF manipulation
- logging that can block
- network operations
- waits

### Background search execution

Responsible for:

- current search request
- Everything SDK call
- result extraction
- cancellation/version checks

### Context resolution

COM/Shell work must be isolated from the WPF UI thread where practical.

---

## 6. Core Components

### 6.1 AppController

Responsibilities:

- application lifecycle
- service startup/shutdown
- tray integration
- global error boundary
- coordination

Must not contain detailed search logic.

---

### 6.2 KeyboardHookService

Responsibilities:

- install/uninstall keyboard hook
- receive low-level keyboard events
- convert relevant events to application input events
- never block

Output example:

```text
KeyboardInputEvent
{
    Key
    IsKeyDown
    ScanCode
    Timestamp
    ModifierState
}
```

The service must be disposable and must guarantee hook removal on shutdown.

---

### 6.3 ExplorerContextService

Responsibilities:

- identify foreground Explorer window
- identify HWND
- determine whether context is eligible
- resolve current folder
- expose Explorer window bounds
- track context changes

Interface concept:

```csharp
interface IExplorerContextService
{
    ExplorerContext? GetCurrentContext();
}
```

`ExplorerContext` should contain:

```text
WindowHandle
ProcessId
FolderPath
WindowBounds
IsEligible
FocusedElementClassification
```

The implementation must account for:

- multiple Explorer windows
- Explorer tabs where supported
- navigation changes
- Explorer restart
- non-file-system Shell locations

---

## 7. Explorer Context Eligibility

The application must not assume every Explorer window state is searchable.

Create an explicit classifier:

```text
ExplorerContextKind
    FileList
    AddressBar
    SearchBox
    Rename
    Dialog
    NavigationPane
    Unknown
```

Only approved contexts trigger the type-to-search behaviour.

If the classifier cannot confidently determine eligibility, default to **do not intercept**.

This fail-safe rule is important because false-positive keyboard interception is worse than missing a search trigger.

---

## 8. Search Session State Machine

```text
Inactive
   │
   │ eligible printable key
   ▼
Starting
   │
   ▼
Active
   │
   ├── query changed ──► Searching
   │                         │
   │                         ▼
   │                       Active
   │
   ├── Backspace ───────► Searching
   │
   ├── Escape ──────────► Inactive
   │
   ├── Enter/activate ──► Inactive
   │
   ├── Explorer lost ───► Inactive
   │
   └── invalid context ─► Inactive
```

Every search request gets a monotonically increasing request ID.

Only the latest request can update the UI.

---

## 9. Query Handling

Maintain:

```text
SearchSession
{
    SessionId
    ExplorerHwnd
    FolderPath
    Query
    SelectedIndex
    RequestId
    StartedAt
}
```

A query update should:

1. update query state
2. increment request ID
3. cancel/obsolete prior request
4. issue Everything query asynchronously
5. update results only if request ID is still current

---

## 10. Everything Integration

Use the official Everything SDK.

The official SDK exposes:

- search configuration
- path matching
- result limits/offset
- sorting
- result metadata
- result full paths
- query execution
- connection/database state

The official C# sample uses `Everything64.dll` and APIs such as `Everything_SetSearchW`, `Everything_SetMatchPath`, `Everything_SetMax`, `Everything_QueryW`, and result retrieval methods. citeturn1search0turn1search2

### Required wrapper

Do not scatter P/Invoke calls throughout the application.

Create:

```csharp
interface IEverythingClient
{
    EverythingStatus GetStatus();
    Task<IReadOnlyList<SearchResult>> SearchAsync(
        string query,
        string folder,
        SearchOptions options,
        CancellationToken cancellationToken);
}
```

The production implementation wraps the official DLL.

---

## 11. Everything Search Construction

The folder restriction must be explicit.

The query builder should produce a search that means:

> Find matching names within the current Explorer folder according to the approved scope rule.

Do not concatenate raw user input into undocumented syntax without testing escaping behaviour.

The query builder must have unit tests for:

- spaces
- quotes
- punctuation
- wildcard characters
- brackets
- Unicode
- trailing spaces
- path separators
- very long queries

---

## 12. Everything Error Handling

Detect:

- DLL unavailable
- wrong architecture
- Everything not running
- Everything database not loaded
- query failure
- unexpected result error
- SDK exception
- timeout

Never allow a search failure to crash the application or Explorer.

Error states should be observable through diagnostics.

---

## 13. Search Result Model

```text
SearchResult
{
    FullPath
    FileName
    ParentPath
    IsFile
    IsFolder
    Size
    DateModified
    Extension
}
```

Do not load unnecessary metadata for the initial popup.

Prefer the smallest Everything request that supplies the UI requirements.

---

## 14. Result Ordering

V1 should first rely on Everything's ordering/search semantics.

Do not introduce fuzzy ranking unless reference testing proves it necessary.

If client-side ranking is later introduced, isolate it:

```csharp
interface IResultRanker
{
    IReadOnlyList<SearchResult> Rank(
        IReadOnlyList<SearchResult> results,
        string query);
}
```

This keeps search retrieval independent from presentation ranking.

---

## 15. Popup Architecture

Use a borderless WPF `Window`.

Required characteristics:

- no standard chrome
- no taskbar button
- topmost only while active as required
- transparent/rounded visual surface
- compact dimensions
- no unnecessary focus theft
- explicit owner/positioning strategy
- UIA automation metadata

Suggested logical structure:

```text
SearchPopup
├── QueryHeader
│   └── QueryText
├── ResultsList
│   ├── ResultItem
│   ├── ResultItem
│   └── ...
└── OptionalStatus
```

---

## 16. AutomationIds

Every important element must have a stable AutomationId.

Example:

```text
ExplorerTypeSearch.Popup
ExplorerTypeSearch.QueryText
ExplorerTypeSearch.ResultsList
ExplorerTypeSearch.ResultItem.0
ExplorerTypeSearch.ResultItem.1
ExplorerTypeSearch.Status
```

For dynamic results, stable automation names should also expose the actual filename.

Microsoft's current AI-assisted Windows testing guidance specifically recommends AutomationIds for reliable UI targeting, and `winapp ui` can inspect and search the accessibility tree. citeturn0search1

---

## 17. Popup Positioning

Position relative to the active Explorer HWND.

Inputs:

- Explorer window rectangle
- monitor work area
- DPI
- popup desired size
- Explorer state

Algorithm:

1. obtain Explorer rectangle
2. identify monitor/work area
3. calculate preferred Listary-like location
4. clamp to work area
5. account for taskbar/work-area exclusion
6. update popup position

Do not position using only primary-screen coordinates.

---

## 18. Explorer Selection/Activation

Create a dedicated service:

```csharp
interface IExplorerSelectionService
{
    Task SelectAsync(SearchResult result);
    Task ActivateAsync(SearchResult result);
}
```

The service must be responsible for:

- selecting an item in the active Explorer window
- activating/opening it according to defined behaviour
- restoring/maintaining the intended Explorer context

Do not implement this through brittle mouse-coordinate clicking unless no stable Windows Shell/UIA route exists.

---

## 19. Keyboard Behaviour

Define all key behaviour in one component:

```text
SearchInputPolicy
```

It decides:

- whether a key starts search
- whether a key modifies query
- whether a key navigates results
- whether a key cancels
- whether a key activates

This prevents keyboard behaviour from being scattered across hook, popup and controller code.

---

## 20. Focus Strategy

This is a high-risk area.

The popup must not cause:

- typed characters to go to the wrong window
- duplicated characters
- Explorer losing intended selection
- keyboard shortcuts being swallowed
- Ctrl/Alt/Shift combinations being corrupted

The agent must explicitly test:

- normal typing
- Ctrl combinations
- Alt combinations
- Windows key
- function keys
- IME/Unicode scenarios where practical
- rename mode
- address bar
- Explorer search box

---

## 21. UI Automation / AI-Agent Test Architecture

Use three complementary levels.

### Level A — Deterministic tests

xUnit and application-level tests.

### Level B — Windows UI Automation

Use `winapp ui` for:

- inspect
- search
- invoke
- click
- send-keys
- screenshot
- wait-for/assertions

The current Microsoft tooling supports WPF, WinForms, Win32, Electron and WinUI 3 and can target by application, PID or HWND. citeturn0search0

### Level C — Real end-to-end workflow

Exercise:

```text
Real Explorer
   ↓
Real keyboard input
   ↓
Real application hook
   ↓
Real Everything
   ↓
Real popup
   ↓
Real result activation
```

---

## 22. Testability Instrumentation

Debug/test builds shall expose a local diagnostics interface or equivalent in-process state.

Minimum diagnostics:

```text
ApplicationState
ExplorerHwnd
ExplorerFolder
ExplorerContextKind
EverythingState
SearchSessionState
CurrentQuery
CurrentRequestId
ResultCount
SelectedIndex
PopupVisible
LastSearchDuration
LastError
```

The diagnostics interface must not expose sensitive information unnecessarily in production builds.

---

## 23. Test Fixture

Create:

```text
C:\ExplorerTypeSearch-Test\
```

with deterministic content:

```text
Alpha.txt
Alpha Report.pdf
Annual Report 2026.pdf
Invoice March.pdf
Invoice April.pdf
invoice-final.pdf
Notes.txt
Project X\
    README.txt
    invoice.docx
Empty Folder\
```

The fixture manager shall:

- create/reset files
- ensure known timestamps where required
- wait for Everything indexing
- verify expected Everything results before E2E tests
- clean up after tests

---

## 24. Environment Validator

Before E2E:

```text
Windows version supported?
.NET runtime/SDK available?
Everything process running?
Everything SDK available?
Everything database loaded?
Test folder indexed?
winapp CLI available?
Interactive desktop session available?
No conflicting test instance running?
```

Environment failures must be reported separately.

---

## 25. AI Test Loop

The agent shall follow:

```text
1. Read BRD
2. Read TDD
3. Read test strategy
4. Inspect current code
5. Build
6. Start application
7. Validate environment
8. Run smoke tests
9. Run functional tests
10. Run E2E tests
11. Inspect UI tree
12. Capture screenshots
13. Compare against expected state
14. Inspect logs/diagnostics
15. Identify root cause
16. Modify code
17. Rebuild
18. Re-run failed test
19. Run affected regression tests
20. Run full regression suite
21. Run stress/soak tests
22. Repeat until acceptance criteria pass
```

The agent must never stop merely because `dotnet build` succeeds.

---

## 26. `winapp ui` Integration

Recommended commands include:

```powershell
winapp ui list-windows
winapp ui inspect -w <HWND>
winapp ui search "ExplorerTypeSearch.ResultsList" -w <HWND>
winapp ui screenshot -w <HWND> -o <file>
winapp ui send-keys <keys> -w <HWND>
winapp ui wait-for <selector> -w <HWND>
```

Exact command syntax must be verified against the installed version on the test machine.

Microsoft documents `winapp ui` as supporting UI inspection, screenshots, selectors, interactions and CI usage, including assertions through `wait-for`. citeturn0search0

---

## 27. Test Categories

### Unit
Pure logic.

### Integration
Everything SDK, Explorer context resolution, Shell operations.

### UI
Popup automation and accessibility tree.

### E2E
Complete user journey.

### Visual
Screenshot/reference inspection.

### Performance
Latency, CPU, memory, handles.

### Recovery
Explorer/Everything restart.

### Soak
Long-running repeated operation.

---

## 28. Logging

Use structured event names:

```text
App.Started
Explorer.ContextChanged
Search.Started
Search.Completed
Search.Cancelled
Search.StaleResultDiscarded
Popup.Shown
Popup.Hidden
Result.Selected
Result.Activated
Everything.Connected
Everything.Disconnected
Everything.QueryFailed
Explorer.RestartDetected
Unhandled.Exception
```

Every search event should include a request/session ID.

---

## 29. Performance Telemetry

Capture:

- key-to-session-start latency
- query dispatch duration
- Everything query duration
- result materialisation duration
- UI update duration
- end-to-end perceived latency
- CPU
- private memory
- working set
- thread count
- handle count

Performance results must be recorded during stress tests.

---

## 30. Failure Recovery

### Explorer disappears
End session, hide popup, wait for next valid Explorer context.

### Explorer restarts
Re-resolve context automatically.

### Everything unavailable
Do not crash; report unavailable state and recover.

### Popup fails
Close/recreate popup safely.

### Hook fails
Attempt controlled reinstall once; if unsuccessful, surface diagnostic state rather than repeatedly spinning.

### Unexpected exception
Global boundary logs it and keeps the process alive where safe.

---

## 31. Packaging

V1 development:

- x64
- unpackaged/self-contained acceptable

Production packaging can be added after functional stability.

The application must not silently install Everything.

Everything is a separate mandatory prerequisite.

---

## 32. Architecture Rules for AI Agents

The coding agent must:

- prefer existing Windows APIs over custom implementations
- use the official Everything SDK
- keep components small
- avoid unnecessary abstractions
- avoid blocking UI/hook threads
- avoid global mutable state where possible
- avoid polling when event/state-driven alternatives exist
- avoid arbitrary sleeps as synchronization
- use cancellation/version tokens
- add tests with every non-trivial behaviour change
- preserve existing working behaviour
- make minimal changes when fixing bugs
- never remove a test to make the suite pass

---

## 33. Security Rules

Never:

- execute arbitrary shell commands from user search text
- pass raw query text to `cmd.exe`
- elevate privileges unnecessarily
- transmit search terms/files externally
- write user file contents to logs
- disable Windows security controls

---

## 34. Build Gates

A change is mergeable only if:

```text
Build                  PASS
Unit tests             PASS
Integration tests      PASS
UI tests               PASS
E2E tests              PASS
No new analyzer errors PASS
No critical logs       PASS
Performance smoke      PASS
```

---

## 35. Technical Risks

### R1 — Keyboard interception
Highest risk.

Mitigation:
- minimal hook callback
- explicit eligibility classifier
- extensive real-input testing
- fail-safe behaviour

### R2 — Explorer folder resolution
Mitigation:
- Shell/COM abstraction
- multiple Explorer tests
- navigation/restart tests

### R3 — Popup focus
Mitigation:
- dedicated focus strategy
- real keyboard E2E tests

### R4 — Visual parity
Mitigation:
- reference matrix
- screenshots
- iterative comparison

### R5 — Everything dependency
Mitigation:
- startup validation
- SDK wrapper
- recovery tests

### R6 — DPI/multi-monitor
Mitigation:
- monitor-aware positioning
- multiple scaling test matrix

### R7 — Long-running leaks
Mitigation:
- soak tests
- process metrics
- explicit disposal

---

## 36. Recommended Solution Structure

```text
ExplorerTypeSearch.sln

src/
  ExplorerTypeSearch/
    App.xaml
    App.xaml.cs
    Core/
      SearchSession/
      Models/
      Policies/
    Explorer/
      ExplorerContextService.cs
      ExplorerSelectionService.cs
      ShellInterop/
    Input/
      KeyboardHookService.cs
      KeyboardInputPolicy.cs
    Search/
      IEverythingClient.cs
      EverythingClient.cs
      EverythingQueryBuilder.cs
    UI/
      SearchPopup.xaml
      SearchPopup.xaml.cs
      PopupPositioningService.cs
    Diagnostics/
      DiagnosticsService.cs
      Logging/
    Infrastructure/

tests/
  ExplorerTypeSearch.UnitTests/
  ExplorerTypeSearch.IntegrationTests/
  ExplorerTypeSearch.E2ETests/

test-harness/
  ExplorerTypeSearch.TestHarness/
  TestDataManager/
  EnvironmentValidator/
  ScreenshotManager/

scripts/
  build.ps1
  test.ps1
  test-unit.ps1
  test-integration.ps1
  test-ui.ps1
  test-e2e.ps1
  test-stress.ps1
  test-all.ps1

docs/
  BRD.md
  TDD.md
  TEST-STRATEGY.md
  AI-AGENT-INSTRUCTIONS.md
  ADR.md
```

---

## 37. Required First Implementation Milestone

Do not implement the complete UI first.

First prove:

```text
Explorer active
   ↓
resolve current folder
   ↓
detect keyboard character
   ↓
Everything query
   ↓
obtain matching result
```

Then prove:

```text
result
   ↓
popup
   ↓
UIA inspection
   ↓
keyboard navigation
   ↓
Explorer selection
```

Only after both vertical slices work should visual polishing begin.
