# 12 — Global Search keyboard focus, accessible toggles, honest failure wording (new B#3, B#4, B#5, B#6, B#8)

**What to build:**

- After Esc or Back from a Global Search settings or list page, the search box has keyboard focus. Verify the current behaviour first, and record it.
- Every toggle and action "border" on Global Search pages can be reached with Tab and switched with Space or Enter, and has an accessible name.
- A disk-search failure shows the "needs Everything" sentence only when Everything is actually missing or not running. Other failures show a short general failure sentence.
- Opening a settings page does not skip the activation recovery that a normal open runs.

**Blocked by:** 02, 06

**Status:** ready-for-agent

- [ ] A render test: after Back, focus is in the search box.
- [ ] A render test: each toggle is focusable, Space and Enter flip it, and it has an automation name.
- [ ] A controller test: a host-missing error gives the Everything sentence; an IOException gives the general sentence. The literal texts are asserted.
- [ ] `docs/Global-Search-Spec.md` is updated for any wording change.
- [ ] The full gate is green.
