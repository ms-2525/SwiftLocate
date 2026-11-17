# 05 — Explorer popup lane

Read first: `docs/UI-Redesign-Plan.md` §2 and §3, then `docs/DESIGN-SYSTEM.md`.

**What to build:** The Explorer file-list popup becomes a finished surface using the shared kit: key chips, soft selection with the 2px bar, the reshaped skeleton, the opening and row-settling motion, the panel shadow and sheen, and its remaining design literals migrated to tokens. The owner can type in a file list and see a complete, modern window.

**Blocked by:** 03, 04.

**Status:** ready-for-agent

- [x] Typing opens the popup with a 160 ms fade and 10 px rise; results settle with the agreed stagger; Esc still hides instantly.
- [x] The selected row is a soft wash with a 2 px bar; hover fades over 120 ms; pressed and disabled states behave as specified.
- [x] The first-query skeleton has the same row shape as a real result — icon square, name bone, path bone, same height and radius — with no bordered cards, and it breathes.
- [x] The panel shows the shadow and the top sheen.
- [x] The popup's size, its remembered height and its placement are unchanged.
- [x] Reduced motion turns every animation off and lands the final state.
- [x] No design literal remains in the popup's own files; its chrome uses the shared tokens and owners only.
- [x] The no-activate behaviour, the mouse gate, the outside-click dismissal and the keyboard model are untouched.
- [x] Existing popup render tests and the new lane tests pass; build is 0 warnings and the non-live suite is green.
- [x] No size or date column is added; no GIF is produced.
