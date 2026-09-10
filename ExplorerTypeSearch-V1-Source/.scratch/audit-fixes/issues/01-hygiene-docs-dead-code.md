# 01 — Hygiene: dead code, README, and single doc source

**What to build:** a clean tree where the next agent knows exactly which documents are authoritative and how to build. From the user's perspective nothing visibly changes, but every later ticket starts from unambiguous instructions.

**Blocked by:** None — can start immediately.

**Status:** ready-for-agent

- [ ] Dead placeholder concept removed or properly split so one concept has exactly one owner module
- [ ] Build instructions verified end-to-end on a fresh shell (correct platform flag, correct SDK restore step)
- [ ] Search-engine baseline version stated consistently everywhere
- [ ] Exactly one authoritative location for product contracts is declared and all pointers agree (no two competing names for the test contract)
- [ ] Build passes with zero warnings and full unit suite passes after the cleanup
