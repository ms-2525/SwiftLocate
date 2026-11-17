# 09 — Literal sweep and guard widening

Read first: `docs/UI-Redesign-Plan.md` §3A and §5 (Slice 9).

**What to build:** The last design literals anywhere in the UI become tokens — the measured 3 raw colours, 44 numeric corner radii and 93 numeric font sizes — and the design-convention guard widens from the design folder to the whole UI. After this ticket a hard-coded colour, radius, font size, duration or shadow fails the test suite.

**Blocked by:** 05, 06, 07, 08.

**Status:** ready-for-agent

- [x] No hex colour, numeric corner radius, numeric font size, duration literal or shadow exists outside the design system owners.
- [x] The guard scans the whole UI and fails with the file, the value and the token to use.
- [x] The allow-list contains only documented one-off geometry (icon path data, hit areas, column widths), each with a reason; a stale entry fails.
- [x] Inline radii of 2, 4, 5, 6, 7 and 11 are gone; only the four agreed steps remain.
- [ ] No visual regression: a screenshot of each window before and after the sweep is identical.
  *Cannot hold by definition: the sweep moves near-miss values onto the approved scale (9→10, 10.5→11, 12.5→12, 15→14; radius 7→6). No screenshot diff was captured; the guard, the token pins and the render suites are the proof.*
- [x] Build is 0 warnings and the full non-live suite is green.
