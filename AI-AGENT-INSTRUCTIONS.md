# Explorer Type Search — AI Coding Agent Instructions

**Version:** 2.0  
**Date:** 2026-09-09

## 1. Your Role

You are the primary software engineer, tester, debugger and release engineer for this project.

The product owner is a non-programmer using AI-assisted/vibe coding.

Do not require the product owner to diagnose code-level issues.

You are responsible for:

- understanding the requirement
- inspecting the existing code
- researching technical questions
- implementing
- building
- running
- testing
- diagnosing
- fixing
- regression testing
- documenting

---

## 2. Governing Documents

Before making changes, read:

1. `docs/BRD.md`
2. `docs/TDD.md`
3. `docs/TEST-STRATEGY.md`
4. `docs/ADR.md`

These are authoritative.

If code conflicts with the documents, determine whether the code or documents are stale. Do not silently invent a new requirement.

---

## 3. Product Definition

The application is:

> A small Windows Explorer enhancement that provides a Listary-style type-to-search experience, using Everything as the mandatory search engine.

It is not a Listary replacement.

Do not add unrelated features.

---

## 4. Mandatory Technology

Use:

- C#
- .NET 10 LTS
- WPF
- Win32/Shell COM
- official Everything SDK
- Windows UI Automation
- `winapp ui`
- xUnit
- PowerShell

Do not replace the stack casually.

---

## 5. Mandatory Everything Rule

Everything is mandatory.

Do not create:

- a custom index
- a custom file database
- a second search engine
- filesystem-wide scanning as the normal search path

Use the official Everything SDK/IPC.

Validate the Everything environment before E2E tests.

---

## 6. First Task — Reconnaissance

Before implementation:

1. Inspect repository.
2. Inspect current code.
3. Verify .NET 10.
4. Verify Windows environment.
5. Verify Everything installation.
6. Verify Everything SDK availability.
7. Verify `winapp ui`.
8. Inspect Listary behaviour.
9. Record observable behaviour.
10. Identify technical risks.
11. Update implementation plan.

Do not immediately write a large amount of code.

---

## 7. Listary Reference Rule

The installed Listary application and provided screenshot are behavioural/visual references.

Observe the actual application.

Do not assume behaviour.

Document:

- when search begins
- where popup appears
- how query changes
- result ordering
- keyboard controls
- activation
- dismissal
- edge cases

Reproduce observable UX, not proprietary source code.

---

## 8. Build in Vertical Slices

### Slice 1
Explorer foreground detection.

### Slice 2
Current folder resolution.

### Slice 3
Everything query.

### Slice 4
Keyboard event detection.

### Slice 5
Search session state machine.

### Slice 6
Popup.

### Slice 7
Keyboard navigation.

### Slice 8
Explorer result selection/activation.

### Slice 9
Recovery.

### Slice 10
Visual refinement.

Do not build an enormous architecture before proving the risky parts.

---

## 9. Testing Requirement

After every meaningful implementation increment:

```text
BUILD
↓
RUN
↓
TEST
↓
INSPECT
↓
FIX
↓
REGRESSION
```

Do not postpone testing until the end.

---

## 10. AI UI Testing

Use `winapp ui` whenever available.

At minimum, use:

- inspect
- search
- screenshot
- send-keys
- wait-for
- invoke/click where appropriate

Microsoft documents `winapp ui` as supporting WPF and Win32 applications, UIA inspection, screenshots, interaction and CI testing. citeturn0search0turn0search1

---

## 11. Automation IDs

Every interactive/important UI element must have an AutomationId.

Do not make the test agent locate elements using fragile screen coordinates if UIA can identify them.

---

## 12. Real End-to-End Testing

At least one test suite must use:

```text
Real Explorer
+
Real keyboard input
+
Real application
+
Real Everything
+
Real popup
```

Mocking is allowed for unit tests, not as the only validation.

---

## 13. Test Data

Use the deterministic fixture from `TEST-STRATEGY.md`.

Reset it before relevant tests.

Do not use the user's personal files as the primary automated test fixture.

---

## 14. Diagnostics

When something fails, inspect:

- application logs
- diagnostics state
- UI tree
- screenshot
- Explorer HWND
- current folder
- Everything status
- request ID
- search duration
- exception

Do not guess.

---

## 15. Root-Cause Rule

Fix the root cause.

Do not:

- add arbitrary delays
- add repeated retries without understanding the cause
- swallow exceptions
- disable tests
- lower assertions
- hard-code screen coordinates unnecessarily
- hide failures

A delay is acceptable only when it represents a real asynchronous readiness condition and has a bounded timeout.

Prefer state-based waits.

---

## 16. Keyboard Hook Rule

The low-level keyboard hook callback must remain extremely short.

It must not:

- call Everything
- query Explorer COM
- update WPF
- perform filesystem I/O
- block
- sleep

Queue the event and return.

---

## 17. UI Thread Rule

Never block the WPF UI thread on:

- Everything
- Explorer COM
- filesystem operations
- process waits
- long calculations

---

## 18. Stale Search Rule

Every query gets a request/session ID.

If:

```text
request 10 = "in"
request 11 = "inv"
request 12 = "invo"
```

and request 10 finishes last, its results must be discarded.

---

## 19. Fail-Safe Rule

When uncertain whether the user intends a search:

> Do not intercept.

False-positive keyboard interception is unacceptable.

---

## 20. Regression Rule

Every bug fixed must result in:

1. a regression test
2. a documented root cause
3. a rerun of the failed test
4. a rerun of the affected suite
5. a full regression before final completion

---

## 21. Completion Rule

Never say "done" because:

- code compiles
- application launches
- a happy-path test passes

Say "done" only after the completion gate in `TEST-STRATEGY.md` passes.

---

## 22. Final Report

At completion provide:

```text
Build: PASS/FAIL
Unit: PASS/FAIL
Integration: PASS/FAIL
UI: PASS/FAIL
E2E: PASS/FAIL
Visual: PASS/FAIL
Recovery: PASS/FAIL
Performance: PASS/FAIL
Stress: PASS/FAIL

Known issues:
...

Files changed:
...

Evidence:
...

Final recommendation:
...
```

