# 03 — Individually targetable, accessibly named results

**What to build:** every visible result row is individually addressable by automation and announces its real filename to assistive technology, so tests and screen readers see files instead of internal object text.

**Blocked by:** None — can start immediately.

**Status:** ready-for-agent

- [ ] Each result row exposes a stable per-item automation identity that survives re-query
- [ ] Each row's accessible name is the real filename (never internal object text)
- [ ] Selection state remains exactly-one-selected and visually obvious
- [ ] Inspection demo: automation tree shows popup, query text, results list, and numbered result items with correct names
- [ ] Existing unit suite passes with zero new warnings
