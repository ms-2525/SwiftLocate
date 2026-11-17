# 18 — Sweep: a decision for every remaining audit item

**What to build:** Every Appendix B ID that `docs/Milestone-Audit-Verification-2026-11-17.md` marks "real and still open", and that no ticket from 02 to 17 names, gets one of three outcomes:

- **FIX** — cheap and safe: fix it with a test;
- **DEFER** — with a reason;
- **DOCUMENT** — intended behaviour, written into the right sheet.

This includes, for example: A5, A6, A10, A11, A12, A15, B2, B4, B5, B6, B7, B9, B10, B11, B13, C6, C11, C15, C18, D5, D6, D8, D15, E5, E6, E7, E9, E12, E15, E20, E21, F6, F7, F8, F11, F13, F14, F15, F16, F19, G2, G5, G6, G9, G11, G13, G14, H9, H14, I5, I13, I14, I15, J4, J5, J6, J8, J9 and J10. It also includes the new core items A-N4 to A-N7: the folder walk not cancellable; a hung Everything blocking the gate; no path tiebreak for name-only ties; and an empty, silent deeper search on mapped or UNC drives.

**Blocked by:** 02, 03, 04, 05, 06, 07, 08, 09, 10, 11, 12, 13, 14, 15, 16, 17

**Status:** ready-for-agent

- [ ] A new appendix, "Appendix C — register and decisions", in `docs/Milestone-Audit-2026-11-17.md`, with one row per ID. Its columns are:
  - ID, track, severity (verified), impact, likelihood, cost;
  - decision (FIX / DEFER / DECIDE-AND-DOCUMENT), reason, ticket or commit.
- [ ] Every ID from A1 to J10 (157 in all) appears exactly once in Appendix C. A small repository test proves no ID is missing.
- [ ] Each FIX lands with a test and a green gate.
- [ ] Known decisions are recorded as DECIDE-AND-DOCUMENT:
  - Home/End move the caret;
  - settings pages never auto-dismiss;
  - list sort is by full path (C11).
- [ ] Known deferrals are recorded as DEFER: G1 (file splits), G8 (bulk empty catches) and C18 (merging the four copies).
