# Explorer Type Search — Test Strategy and Test Plan

**Version:** 2.0  
**Date:** 2026-09-09  
**Purpose:** Autonomous AI-agent validation on a real Windows machine

---

## 1. Test Philosophy

Testing is part of implementation, not a final phase.

The AI agent must be able to:

- build
- launch
- inspect
- interact
- observe
- assert
- capture evidence
- diagnose
- fix
- rebuild
- rerun

The application is not considered complete until the complete regression suite passes.

---

## 2. Test Pyramid

```text
                 E2E / Real Explorer
                ─────────────────────
              UI + Visual + Recovery
             ─────────────────────────
             Integration / Everything
           ─────────────────────────────
                  Unit Tests
```

---

## 3. Test Environment

Required:

- Windows 10/11 x64
- .NET 10 SDK/runtime
- Everything installed and running
- Everything SDK DLL
- interactive desktop session
- Windows UI Automation
- `winapp ui`
- PowerShell
- test fixture directory

The Microsoft `winapp ui` tooling supports WPF/Win32 UI inspection and interaction, screenshots, keyboard input and CI patterns. citeturn0search0

---

## 4. Test Data

Create:

```text
C:\ExplorerTypeSearch-Test\
├── Alpha.txt
├── Alpha Report.pdf
├── Annual Report 2026.pdf
├── Invoice March.pdf
├── Invoice April.pdf
├── invoice-final.pdf
├── Notes.txt
├── 12345.txt
├── file with spaces.txt
├── Unicode-टेस्ट.txt
├── Project X\
│   ├── README.txt
│   └── invoice.docx
└── Empty Folder\
```

---

## 5. Environment Tests

### ENV-001
Everything process exists.

### ENV-002
Everything SDK DLL exists and architecture matches.

### ENV-003
Everything responds to SDK query.

### ENV-004
Test folder is indexed.

### ENV-005
Expected fixture files are returned.

### ENV-006
`winapp ui` is installed and functional.

### ENV-007
Interactive desktop is available.

### ENV-008
No stale application instance is running.

---

## 6. Unit Tests

### Query builder

- simple query
- spaces
- punctuation
- Unicode
- wildcard characters
- quotes
- path separators
- empty query
- very long query

### Search session

- start
- append
- backspace
- cancel
- activate
- Explorer loss
- stale request
- repeated query

### Keyboard policy

- printable character
- Backspace
- Escape
- Enter
- arrows
- modifiers
- excluded controls

### Popup state

- show
- hide
- update
- selection
- empty result
- loading state

### Positioning

- normal monitor
- second monitor
- maximized Explorer
- windowed Explorer
- edge conditions
- DPI scale

---

## 7. Integration Tests

### INT-001
Everything client connects.

### INT-002
Everything query returns known fixture.

### INT-003
Folder restriction works.

### INT-004
File/folder distinction is correct.

### INT-005
Result metadata is correct.

### INT-006
Everything unavailable is handled.

### INT-007
Everything restarts and application recovers.

### INT-008
Explorer context resolver finds current folder.

### INT-009
Multiple Explorer windows resolve independently.

---

## 8. UI Automation Tests

Every test must inspect the accessibility tree where useful.

### UI-001 Popup appears
Expected:

```text
ExplorerTypeSearch.Popup
```

exists and is visible.

### UI-002 Query
`QueryText` contains expected query.

### UI-003 Results
`ResultsList` contains expected result items.

### UI-004 Selection
Exactly one result is selected.

### UI-005 Navigation
Down/Up changes selected result.

### UI-006 Escape
Popup disappears.

### UI-007 Screenshot
Capture approved visual state.

### UI-008 Accessibility
Required names, roles and AutomationIds exist.

---

## 9. End-to-End Tests

### E2E-001 Basic search

1. Reset fixture.
2. Open Explorer.
3. Navigate to fixture.
4. Focus file list.
5. Type `invoice`.
6. Verify popup.
7. Verify results.
8. Verify selection.
9. Capture screenshot.
10. Escape.
11. Verify popup closed.

### E2E-002 Progressive query

Type:

```text
i
in
inv
invo
invoi
invoice
```

Verify results change correctly and stale results never overwrite current results.

### E2E-003 Backspace

Type `invoice`, backspace to `invoic`, verify query/results.

### E2E-004 No results

Type impossible query.

Expected:
- popup remains usable
- no crash
- clear no-result state

### E2E-005 Keyboard navigation

Type query, Down/Up, Enter.

Verify intended result action.

### E2E-006 Folder result

Search a folder name and activate/select it.

### E2E-007 Multiple Explorer windows

Open:

```text
Explorer A → fixture
Explorer B → another test folder
```

Switch between them and verify search context follows foreground Explorer.

### E2E-008 Explorer restart

Start search, close/restart Explorer, verify application remains stable.

### E2E-009 Everything restart

Stop Everything, attempt search, restart Everything, verify recovery.

### E2E-010 Non-Explorer application

Focus Notepad/browser/editor and type the same query.

Expected:
- no search popup
- no keystroke corruption

### E2E-011 Address bar

Focus Explorer address bar and type.

Expected:
- application does not unexpectedly intercept input.

### E2E-012 Rename

Enter rename mode and type.

Expected:
- application does not unexpectedly intercept input.

### E2E-013 Explorer search box

Focus native Explorer search box.

Expected:
- no conflict unless reference behaviour explicitly requires it.

---

## 10. Visual Tests

Capture approved states:

1. popup with one result
2. popup with many results
3. selected result
4. no results
5. long filename
6. folder result
7. popup near Explorer edge
8. maximized Explorer
9. second monitor
10. high DPI

Visual validation should use:

- screenshot
- UI tree
- geometry assertions
- image comparison where appropriate
- AI visual inspection

Do not make pixel-perfect comparison the only acceptance mechanism because Windows rendering can vary with DPI/font/theme.

---

## 11. Reference Comparison

Maintain a reference matrix:

| Behaviour | Listary observation | Our result | Pass |
|---|---|---|---|
| Popup position | recorded | measured | |
| First character | recorded | tested | |
| Backspace | recorded | tested | |
| Escape | recorded | tested | |
| Navigation | recorded | tested | |
| Activation | recorded | tested | |
| No results | recorded | tested | |
| Multiple Explorer | recorded | tested | |

The AI agent must not invent reference behaviour.

---

## 12. Performance Tests

Measure:

- hook-to-session latency
- search request latency
- Everything query latency
- popup render latency
- total user-perceived latency
- CPU
- memory
- threads
- handles

Run:

### PERF-001
100 normal searches.

### PERF-002
1,000 query updates.

### PERF-003
Rapid type/backspace.

### PERF-004
Long query.

### PERF-005
Large indexed dataset.

### PERF-006
8-hour soak where feasible.

---

## 13. Stress Tests

Repeatedly:

- open/close Explorer
- switch windows
- navigate folders
- start/cancel searches
- restart Everything
- restart application
- type rapidly
- switch monitors
- sleep/resume where practical

Monitor:

- crashes
- hangs
- memory growth
- CPU growth
- handle growth
- orphaned windows
- orphaned hooks
- stale popup instances

---

## 14. Failure Classification

### P0
Explorer crash, system instability, data corruption.

### P1
Core feature unusable, keyboard corruption, repeated application crash.

### P2
Feature works but significant UX/functional defect.

### P3
Minor cosmetic issue.

P0/P1 defects block completion.

---

## 15. Evidence Requirements

For every failed test, preserve:

- test name
- timestamp
- build/version
- Windows version
- Everything version
- query
- Explorer folder
- logs
- diagnostics
- screenshot
- UI tree if relevant
- exception/stack trace
- reproduction steps

---

## 16. Autonomous Repair Loop

For every failure:

1. Reproduce.
2. Inspect logs.
3. Inspect UI tree.
4. Capture screenshot.
5. Identify root cause.
6. Change the smallest appropriate code.
7. Build.
8. Rerun failed test.
9. Rerun related tests.
10. Rerun full regression.
11. Record outcome.

Never fix a failure by deleting or weakening the test.

---

## 17. Completion Gate

The AI agent may report "V1 complete" only when:

- all mandatory unit tests pass
- all integration tests pass
- all E2E tests pass
- all UI tests pass
- visual checks pass
- recovery tests pass
- performance smoke passes
- no P0/P1 issues remain
- final regression passes twice consecutively
- evidence is stored

