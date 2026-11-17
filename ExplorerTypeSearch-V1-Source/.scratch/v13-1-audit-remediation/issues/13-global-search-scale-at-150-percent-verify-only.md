# 13 — Global Search scale on a 150 % screen: verify only, change nothing visible (new B#1)

**What to build:** A written answer to one question: on the owner's 150 % screen (AppliedDPI 0x90), what scale does the screen probe report for Global Search, given that it reads the tray app's main window handle, which may be zero?

The approved window size must not change. If the scale is wrong but the approved size depends on it, record that and stop.

**Blocked by:** 01

**Status:** ready-for-agent

- [ ] A unit test pins what the probe returns when the main window handle is zero.
- [ ] A short note in `docs/Milestone-Audit-Verification-2026-11-17.md` states the result and the decision: "no change, size approved as is", or "fix behind a test that proves the on-screen size is identical at 150 %".
- [ ] No change to window dimensions is committed without that identical-size proof.
