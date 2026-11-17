# 05 — Snippets work on AltGr and dead-key keyboards; the loop guard is proven (new P2-1 to P2-3, M7)

**What to build:** An owner typing on German, French, Indian or other layouts gets correct snippet behaviour:

- AltGr characters do not reset the snippet buffer;
- accent (dead) keys still type correctly while snippets are on;
- triggers are read with the keyboard layout of the window being typed in.

The snippet loop guard (the marker check that stops a snippet triggering itself) gets a test that fails when the guard is broken.

**Blocked by:** 01

**Status:** ready-for-agent

- [ ] Key translation sits behind one new delegate seam: key data in, characters out. Production passes the "do not change keyboard state" flag (4) to ToUnicode, and uses the foreground window thread's layout.
- [ ] Tests with a scripted layout:
  - AltGr+key appends to the buffer and does not clear it;
  - a dead key followed by a vowel yields the accented character and does not break the typed text;
  - a second layout's character is read correctly.
- [ ] Test: the injected text carries the marker, and that text never fires a trigger.
- [ ] Mutation proofs: inverting the marker comparison (M7) goes red; treating AltGr as a reset goes red. Record both.
- [ ] Update `docs/Snippets-Logic.md` if the wording about modifiers changes.
- [ ] The full gate is green.
