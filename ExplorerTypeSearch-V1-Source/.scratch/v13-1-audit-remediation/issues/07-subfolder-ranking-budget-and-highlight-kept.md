# 07 — Subfolder search ranks before it cuts; the highlight stays on its row (new A-N1, A-N2)

**What to build:**

- With subfolder search ON in a big folder tree, the best deeper matches are shown. Today only the first 100 names in A–Z order are ranked, so a strong match whose name sorts late is cut.
- When results repaint for the same query, the highlight stays on the row the owner chose, if that row is still there. Today it jumps back to row 1, which compounds the Delete risk.

**Blocked by:** 04

**Status:** ready-for-agent

- [ ] The decorator test: 300 deeper candidates, where the best match sorts last by name. That match appears in the shown rows.
- [ ] The candidate work stays bounded (state the bound in a comment).
- [ ] The orchestrator test: highlight row 3, a repaint arrives for the same query, and row 3 (same path) is still highlighted.
- [ ] The orchestrator test: a new query highlights row 1.
- [ ] Mutation proofs for both rules, recorded.
- [ ] The full gate is green.
