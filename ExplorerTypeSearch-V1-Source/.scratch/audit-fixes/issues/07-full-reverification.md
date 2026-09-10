# 07 — Full re-verification in a quiet window

**What to build:** a trustworthy green run proving all audit fixes hold together on the real machine: build, units, and the real Explorer plus real search-engine end-to-end scripts, with environment blocks reported distinctly from app failures.

**Blocked by:** 01 — Hygiene; 02 — Safe query construction; 03 — Result identity; 04 — Modifier fidelity; 05 — Teardown and failures; 06 — Result window and placement.

**Status:** ready-for-agent

- [ ] Build passes with zero warnings
- [ ] Full unit suite passes consecutively with no flakes attributed to shared logging state
- [ ] Foreground scripts pass in a quiet window: slice, classifier, activation, key-ownership, stale-ordering (environment blocks reported as environment, never claimed as app passes)
- [ ] Architecture log updated only for genuine contract changes (builder ownership, item identity, modifier contract, teardown guarantees, placement rule)
- [ ] Completion report states what was verified live vs by unit proof, with remaining risks listed honestly
