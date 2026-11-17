# 16 — Folder panel and dialog small fixes (audit E11, E14, F10, C16; new E-D2, E-D3, E-D6)

**What to build:**

- Clicking a favourite whose folder is gone says so, instead of doing nothing (E11).
- Panel dialogs are owned correctly (E14).
- The Features card closes on Esc (F10).
- Browse in the list settings can pick a folder, not only a file (C16).
- A restored panel never lands off screen (E-D2).
- Legacy dialogs get a correct DPI fallback (E-D3).
- The panel's z-order is pinned by a test (E-D6). From bottom to top: the panel, the file window, then the list.

**Blocked by:** 03, 12

**Status:** ready-for-agent

- [ ] One test per item at the panel-controller or render seam, with literal expectations.
- [ ] The wording of the dead-favourite sentence is added to `docs/Favourites-Logic.md`.
- [ ] The full gate is green.
