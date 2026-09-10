# 05 — Reliable session teardown and sanitized failure reporting

**What to build:** cancelling, switching folders, and search failures always leave a clean state: no leaked handles, no silent failures, no unobserved crashes, no personal paths in logs or on screen, and Explorer-context failures are diagnosable from logs.

**Blocked by:** None — can start immediately.

**Status:** ready-for-agent

- [ ] Repeated start/cancel/switch stress leaves no handle or task growth and the popup always hides via the single hide path
- [ ] Failure-injection demo: failed search shows a generic error state, logs carry only codes and categories, never raw queries or paths
- [ ] Fire-and-forget dispatch paths cannot lose exceptions silently
- [ ] Previously silent context-resolution and activation failures emit debug-gated diagnostics (kind plus window identity only)
- [ ] Full unit suite passes with zero new warnings
