# 04 — Modifier-key fidelity plus destructive-key decision

**What to build:** keyboard shortcuts always keep their native meaning. Ctrl/Alt/Win combinations (properties, copy, parent navigation, start menu) are never hijacked mid-session, and the one destructive-adjacent key while a session is open has an explicitly signed-off behavior.

**Blocked by:** None — can start immediately.

**Status:** ready-for-agent

- [ ] Modifier state is captured once at press time and used consistently through dispatch (no live re-read race)
- [ ] Exhaustive contract holds: only the two documented unmodified session keys are ever swallowed; everything modified passes through
- [ ] Behavior of the destructive-adjacent key mid-session is explicitly recorded as an owner-approved decision, not a silent default
- [ ] Live demo: modified-Enter and modified navigation leave the session untouched with zero stray activations
- [ ] Full unit suite passes with zero new warnings
