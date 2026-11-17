# 15 — Remove dead code; decide the Escape gate (audit G3, C8, B8, F18; new I-N1, I-N2, I-N4)

**What to build:** Code with no production caller is removed, so tests stop proving things the app never does. This covers:

- the four dead members confirmed in G3: the VkKeyScan and GetDlgItem imports, the underline decoration, and the test-only "activate selected" hook;
- the list alias length constant and the alias-sameness helper that only tests use (C8);
- the screen-point helper, and the unused popup height default;
- the dead branches B8 and F18.

For the file-picker Escape-swallowing gate, which is tested but never called:

- if the folder-panel or file-dialog spec requires Escape to be swallowed, wire it in and test the real path;
- otherwise delete it and its test, and write the reason in the ledger.

**Blocked by:** 14

**Status:** ready-for-agent

- [ ] Each removal compiles with 0 warnings. No production behaviour changes.
- [ ] The Escape gate decision is recorded in `AI_LEDGER.md`, with the spec line that drove it.
- [ ] The full gate is green.
