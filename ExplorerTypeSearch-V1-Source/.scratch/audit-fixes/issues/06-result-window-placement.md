# 06 — Predictable result window and popup placement

**What to build:** the popup always shows a bounded, predictable number of results and stays fully visible and attached to the active Explorer window across window sizes, screen edges, multiple monitors, and display scaling.

**Blocked by:** 03 — Individually targetable, accessibly named results (placement and selection assertions need stable result identity).

**Status:** ready-for-agent

- [ ] Result count limit is declared in exactly one place and pinned by a test
- [ ] Placement demo passes: normal, maximized, edge-docked, second monitor, and scaled display all keep the popup onscreen and attached to the active Explorer window
- [ ] Behavior on Explorer move or resize mid-session is defined, implemented, and demoed (follows or cleanly ends — no orphaned popup)
- [ ] Keyboard navigation still wraps predictably at the ends of the bounded list
- [ ] Full unit suite passes with zero new warnings
