# 03 — Folder panel re-placed after resume, unlock or display change; mouse hook re-arm proven (audit E4, M10)

**What to build:** After sleep/resume, unlock, or a resolution or DPI change, the folder panel at once looks at the window in front again and re-parks beside its picker. It no longer waits for the next foreground change. The code for this already exists in the working tree. This ticket proves it, and proves that the mouse hook is re-armed on the same events.

**Blocked by:** 01

**Status:** ready-for-agent

- [ ] Through the app-controller builder, a test fires the system-attention resync while a picker is in front, and asserts that the panel controller observes that window.
- [ ] Our own process's windows still go through the own-window rule. Other programs' windows go through the normal picker gate. A test covers each.
- [ ] A test proves the mouse hook restart happens on resync.
- [ ] Mutation proofs, each recorded:
  - removing the re-observe line turns the panel test red;
  - removing the mouse restart (M10) turns its test red.
- [ ] The full gate is green.
