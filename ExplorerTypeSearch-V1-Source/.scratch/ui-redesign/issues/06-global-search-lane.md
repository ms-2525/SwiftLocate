# 06 — Global Search lane

Read first: `docs/UI-Redesign-Plan.md` §2 and §3, then `docs/DESIGN-SYSTEM.md`.

**What to build:** The Ctrl-Ctrl Global Search window gets the full system: key chips, soft selection with the 2 px bar, section labels and counts in the agreed type, the opening rise, row staggering capped at twelve, popping menus, the panel shadow and sheen, and its remaining literals migrated. Its curated list colours and every existing behaviour — run-count circle, Recent ×, folder-alias picker, settings and management pages, Browse picker — keep working.

**Blocked by:** 03, 04.

**Status:** ready-for-agent

- [ ] First show fades and rises 10 px over 160 ms; rows settle with a stagger capped at the first twelve.
- [ ] The lens menu and row context menus pop over 160 ms instead of appearing.
- [ ] Selection is the soft wash with the 2 px bar; hover, pressed and disabled behave as specified.
- [ ] Section labels and counts use the agreed type; curated colours (Favourites, History, Recent, My lists, Folder aliases) and the folder panel's colours are unchanged.
- [ ] Settings and management pages use the five button variants, the tooltip material and the focus ring.
- [ ] The window is still 1352×858 at the pinned position; no placement math changes.
- [ ] The run-count circle, the Recent ×, the folder-alias picker, the Browse picker and the management pages all still work.
- [ ] The empty state has no bordered card.
- [ ] No design literal remains in the window's own files.
- [ ] Reduced motion turns every animation off.
- [ ] Existing Global Search render tests and the new lane tests pass; build is 0 warnings and the non-live suite is green.
- [ ] If one context runs short, split into rows/skeleton first, then motion/depth; both halves must land green.
