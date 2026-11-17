# 03 — Behaviour owners (motion, depth, rows, skeleton)

Read first: `docs/UI-Redesign-Plan.md` §3A and the "Owner files" table.

**What to build:** The four shared behaviours the window lanes will call, each with one owner and unit tests: the motion system (three durations, one curve, reduced-motion detection, intro / stagger / pop / pulse), the panel depth layer (a static, childless shadow behind an inset panel), row chrome (selected wash, 2px bar, 120 ms hover fade), and the skeleton bone builder (icon square, name bone, path bone, real-row geometry). Nothing consumes them yet; the ticket is finished when each is proven in isolation.

**Blocked by:** 02.

**Status:** ready-for-agent

- [x] One owner exposes exactly three durations and one easing curve; a test pins the literal numbers.
- [x] Reduced motion is detected from the Windows animation setting; when it is off every helper lands its final state synchronously.
- [x] Intro is capped to the first show, stagger is capped at 12 rows, and both behaviours are proven by tests.
- [x] The depth layer is a single static sibling with no children, inset inside the existing window bounds; a test proves its geometry never changes and that it sits behind the content.
- [x] Row chrome adds the wash and the 2px bar to the selected row only; a test proves the bar is absent elsewhere and that hover lands synchronously when animation is off.
- [x] The skeleton builder produces the agreed bone count and geometry and never produces a border.
- [x] No window consumes any of these owners in this ticket.
- [x] Build and non-live suite are green.
