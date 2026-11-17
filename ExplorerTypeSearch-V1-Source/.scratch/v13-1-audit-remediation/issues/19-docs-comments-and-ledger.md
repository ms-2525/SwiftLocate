# 19 — Docs, code comments and ledger match the app (audit H11, A4 comments, E7, C15, plus every doc change from 02–18)

**What to build:** Anyone reading the repo sees the truth:

- **Stale code comments and test name.** The Home/End code comments (key ownership policy, app controller, orchestrator) and the one key-dispatch test name that still say "jump to first/last" now say "move the caret".
- **Root docs.** The stale documents in the git root are moved into an archive folder, and the root README points to the project README. The stale documents are: the older ledger, BRD, TDD, README, test strategy, ADR, agent instructions, the .docx copies, the agents template and the older "Full Application Claims" audit.
- **User guide.** `docs/USER_GUIDE.md` mentions the tray notice for a refused shortcut, and the startup notice from ticket 10.
- **Panel comment.** The panel z-order comment says, from bottom to top: panel, file window, list.
- **Folder-aliases sheet.**
  - Walkthrough rows 7a and 7b say what the app does today (no "navigates" where it opens).
  - It records rename as supported (C15).
- **Ledger and state.** `AI_LEDGER.md` (Traps, the rule map entry F-003, the Home/End line, the z-order line, Last verified) and `CURRENT_STATE.md` describe v13.1 as built.

**Blocked by:** 18

**Status:** ready-for-agent

- [ ] Repository convention tests pass. The ledger names only paths that exist.
- [ ] A search of code comments for "first/last result" finds only correct uses.
- [ ] No doc refers to anything in the archive folder as current.
- [ ] The full gate is green.
