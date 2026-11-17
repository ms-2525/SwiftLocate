# 08 — Snippets and Features lane

Read first: `docs/UI-Redesign-Plan.md` §2 and §3, then `docs/DESIGN-SYSTEM.md`.

**What to build:** The two small windows — the Snippets card and the Features card — join the system: shared type, key chips, the five button variants, the tooltip material, the opening motion and the panel depth, with their remaining literals migrated. Their card layout and wording stay readable and unchanged in structure.

**Blocked by:** 03, 04.

**Status:** ready-for-agent

- [ ] Both windows use the shared type and button variants; every action keeps its tooltip and its enabled state.
  *Type, tooltips and enabled states are shared; the buttons are still hand-built Borders (same reason as ticket 06).*
- [x] Both windows fade and rise 10 px on first show.
- [x] Both show the panel shadow and the top sheen.
- [x] Neither window staggers rows (they are cards, not lists).
- [x] The Features card's long explanatory sentences still wrap fully and are not clipped.
- [x] Snippets editing, saving and the expander behaviour are untouched.
- [x] No design literal remains in either window's own files.
- [x] Reduced motion turns the entrance off.
- [x] Existing Snippets and Features tests pass; build is 0 warnings and the non-live suite is green.
