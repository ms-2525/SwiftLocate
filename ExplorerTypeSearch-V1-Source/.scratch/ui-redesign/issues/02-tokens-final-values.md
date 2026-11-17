# 02 — Tokens at their final values

Read first: `docs/UI-Redesign-Plan.md` §3, then `docs/DESIGN-SYSTEM.md`.

**What to build:** The app adopts the approved visual language at token level, everywhere at once: Inter for names, paths and UI words; monospace only on shortcut chips, type badges and counts; upright result paths; a 19px query; one flat graphite panel with a 12% edge and a 1px top sheen instead of the diagonal gradient; a four-step grey text ramp; four corner radii; three line colours; quiet scrollbars. No window is restructured in this ticket — only the values and the global styles change.

**Blocked by:** 01.

**Status:** ready-for-agent

- [ ] All five windows render their text in Inter without a per-window font declaration.
- [ ] Monospace appears only on key chips, type badges and counts.
- [ ] Result paths are upright everywhere.
- [ ] The query is 19px in both the popup and Global Search.
- [ ] No window paints a gradient surface; the panel is flat with the 12% edge and the top sheen.
- [ ] The corner-radius values in use are exactly the four agreed steps; the old 7 and 11 no longer appear.
- [ ] Six type-badge colours remain in the token file; the eleven long-tail colours are deleted.
- [ ] Curated list colours, folder-panel colours, the SwiftLocate badge, dead-row red, engine green/red and the real Explorer icons are unchanged.
- [ ] Token tests pin every value; build and non-live suite are green.
- [ ] The Inter licence is filed in `THIRD-PARTY-NOTES.md` and shipped with the font.
