# Explorer Type Search — Architecture Decision Record

**Version:** 2.0  
**Date:** 2026-09-09

## ADR-001 — Use .NET 10 LTS

**Decision:** .NET 10.

**Reason:** Current LTS release with support through November 14, 2028.

**Source:** Microsoft .NET support policy.

---

## ADR-002 — Use WPF

**Decision:** WPF on modern .NET.

**Reason:**
- mature Windows desktop framework
- excellent custom window/popup support
- suitable for borderless overlays
- UI Automation support
- strong .NET tooling

---

## ADR-003 — Everything is mandatory

**Decision:** The application requires Everything to be installed and running.

**Reason:**
- avoids custom indexing
- provides extremely fast indexed filename search
- official SDK exists
- reduces application complexity

The official Everything SDK communicates over IPC and requires Everything to run in the background. It supports search configuration, path matching, result retrieval and x64 SDK use.

---

## ADR-004 — No custom search engine

**Decision:** Do not implement an index.

**Reason:** It duplicates Everything's purpose and creates unnecessary CPU, memory, update and correctness problems.

---

## ADR-005 — Use Windows UI Automation

**Decision:** Make UIA a first-class design constraint.

**Reason:** The application must be testable by an AI agent.

---

## ADR-006 — Use winapp ui

**Decision:** Use Microsoft's current Windows App CLI UI automation tooling where available.

**Reason:** It can inspect Windows application accessibility trees, search by selectors, take screenshots, send keyboard input and run assertions/CI workflows. It supports WPF and Win32.

---

## ADR-007 — Use AutomationIds everywhere

**Decision:** Stable AutomationIds are mandatory.

**Reason:** Text/coordinate-based automation is fragile. AutomationIds provide deterministic targeting.

---

## ADR-008 — Real Everything in E2E

**Decision:** E2E tests use a real Everything instance.

**Reason:** Everything is a production dependency. Mocking it cannot validate the actual IPC/DLL/environment path.

---

## ADR-009 — Separate hook, search and UI threads

**Decision:** Never perform heavy work in the keyboard hook callback or WPF UI thread.

**Reason:** Responsiveness and Explorer safety are core requirements.

---

## ADR-010 — Reference Listary by observable behaviour

**Decision:** Use Listary as a behavioural/visual reference, not as a source-code reference.

**Reason:** The goal is equivalent user experience for one feature, implemented independently.

---

## ADR-011 — Prefer state-based waits

**Decision:** Avoid arbitrary sleeps in tests.

**Reason:** Sleeps hide race conditions and make tests slow/flaky.

Use UI/state readiness checks with bounded timeouts.

---

## ADR-012 — Testability is architecture

**Decision:** Diagnostics, AutomationIds, deterministic test data, UIA and E2E workflows are part of the product architecture.

**Reason:** Autonomous AI development requires the agent to see and verify the real application.
