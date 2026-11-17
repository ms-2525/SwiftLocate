# 02 — Tokens at their final values

Read first: `docs/UI-Redesign-Plan.md` §3, then `docs/DESIGN-SYSTEM.md`.

**What to build:** The app adopts the approved visual language at token level, everywhere at once: Inter for names, paths and UI words; monospace only on shortcut chips, type badges and counts; upright result paths; a 19px query; one flat graphite panel with a 12% edge and a 1px top sheen instead of the diagonal gradient; a four-step grey text ramp; four corner radii; three line colours; quiet scrollbars. No window is restructured in this ticket — only the values and the global styles change.

**Blocked by:** 01.

**Status:** ready-for-agent

- [ ] All five windows render their text in Inter without a per-window font declaration.
  *Overridden by the owner on 18/11 after seeing it on screen: the app keeps its previous monospaced face (JetBrains Mono) everywhere and Inter was removed.*
- [ ] Monospace appears only on key chips, type badges and counts.
  *Overridden with the line above: monospace is the app-wide font.*
- [x] Result paths are upright everywhere.
- [x] The query is 19px in both the popup and Global Search.
- [x] No window paints a gradient surface; the panel is flat with the 12% edge and the top sheen.
- [x] The corner-radius values in use are exactly the four agreed steps; the old 7 and 11 no longer appear.
- [x] Six type-badge colours remain in the token file; the eleven long-tail colours are deleted.
- [x] Curated list colours, folder-panel colours, the SwiftLocate badge, dead-row red, engine green/red and the real Explorer icons are unchanged.
- [x] Token tests pin every value; build and non-live suite are green.
- [ ] The Inter licence is filed in `THIRD-PARTY-NOTES.md` and shipped with the font.
  *Not applicable after the override: Inter and its licence were removed from the tree and the zip; JetBrains Mono's OFL remains.*
