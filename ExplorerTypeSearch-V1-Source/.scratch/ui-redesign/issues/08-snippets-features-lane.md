# 08 — Snippets and Features lane

Read first: `docs/UI-Redesign-Plan.md` §2 and §3, then `docs/DESIGN-SYSTEM.md`.

**What to build:** The two small windows — the Snippets card and the Features card — join the system: shared type, key chips, the five button variants, the tooltip material, the opening motion and the panel depth, with their remaining literals migrated. Their card layout and wording stay readable and unchanged in structure.

**Blocked by:** 03, 04.

**Status:** ready-for-agent

- [ ] Both windows use the shared type and button variants; every action keeps its tooltip and its enabled state.
- [ ] Both windows fade and rise 10 px on first show.
- [ ] Both show the panel shadow and the top sheen.
- [ ] Neither window staggers rows (they are cards, not lists).
- [ ] The Features card's long explanatory sentences still wrap fully and are not clipped.
- [ ] Snippets editing, saving and the expander behaviour are untouched.
- [ ] No design literal remains in either window's own files.
- [ ] Reduced motion turns the entrance off.
- [ ] Existing Snippets and Features tests pass; build is 0 warnings and the non-live suite is green.
