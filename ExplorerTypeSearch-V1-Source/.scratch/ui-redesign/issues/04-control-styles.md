# 04 — Control styles (buttons, tooltips, chips, badges, focus)

Read first: `docs/UI-Redesign-Plan.md` §3A, and the "Controls and tooltips" facts.

**What to build:** The shared visual kit every lane will use: five button variants (primary, secondary, ghost, icon, danger) with one geometry; one tooltip material; a borderless key chip; the six-pair type-badge mapping; panel, row, section and empty-state styles; and a visible keyboard focus ring. The key chip and the tooltip are implicit, so they change on screen in this ticket; the buttons are opt-in and get wired by the lanes.

**Blocked by:** 02.

**Status:** ready-for-agent

- [x] Five button variants exist, with 30px height for labelled buttons, 26×26 for icon buttons, radius 6, 13px medium label, and a 38% disabled state with no hover.
- [x] Exactly one variant is the bright "confirming action" of a page; danger is red text and border with a red wash only on hover.
- [x] Every settings action can adopt a variant while keeping its automation id, tooltip, enabled state and the click-swallowing that stops the row underneath from opening.
- [x] The tooltip is the raised surface with a hairline, sans text, radius 9, no shadow, and keeps its ClearType hints and native positioning.
- [ ] Key chips are borderless, 18px tall, monospace 10px, with a faint bottom edge; the arrow, Enter and Esc glyphs stay vector.
  *Landed at the plan's approved label token `KeyCapLabelSize` 9 (not 10). Borderless, 18px tall, monospace and vector glyphs all hold.*
- [x] The badge mapping returns one of six pairs for any file kind, with a neutral fallback.
- [x] Empty states have a style with no bordered card.
- [x] The focus ring is 2px at 70%, offset 2, and only appears in windows that accept focus.
- [x] Style tests pin all of the above; build and non-live suite are green.
