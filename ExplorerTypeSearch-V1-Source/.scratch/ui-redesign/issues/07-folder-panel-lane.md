# 07 — Folder panel lane

Read first: `docs/UI-Redesign-Plan.md` §2 and §3, then `docs/DESIGN-SYSTEM.md`.

**What to build:** The Open/Save folder panel joins the same system: key chips, soft selection with the 2 px bar, the opening motion, the panel shadow and sheen, and its remaining literals migrated. Its own colour language — Open yellow, Favourites pink, History grey — and the Favourites management page stay exactly as they are.

**Blocked by:** 03, 04.

**Status:** ready-for-agent

- [x] The panel uses the shared type, chips and selection treatment.
- [x] First show fades and rises 10 px; rows settle with the stagger cap.
- [x] The panel shows the shadow and the top sheen.
- [x] The panel is still 448×473 and keeps its bottom-left placement and its owner-window ordering.
- [x] Open yellow, Favourites pink and History grey are unchanged; the Favourites page and its "N of M" line still work.
- [x] Its keyboard ownership, the hand-back to the picker, and the "Folder not found" behaviour are untouched.
- [x] No design literal remains in the panel's own files.
- [x] Reduced motion turns every animation off.
- [x] Existing folder-panel render tests and the new lane tests pass; build is 0 warnings and the non-live suite is green.
