# 10 — SwiftLocate starts at login after an upgrade, or says why (new F#1)

**What to build:**

- After the owner upgrades to a new folder or version, Start-on-login runs the new copy. Today a stale shortcut can start the old exe, which holds the single-instance lock, so the new exe exits silently.
- When another SwiftLocate copy already holds the lock, the starting copy tells the owner which copy is running, and does not just vanish.
- When the shortcut points to a missing exe, the "Start on login" setting does not claim to be on.

**Blocked by:** 03

**Status:** ready-for-agent

- [ ] At start, a Start-on-login shortcut that points to a different exe is re-pointed to the running exe. This is covered by a test using a temp shortcut folder seam; the real Startup folder is never touched by tests.
- [ ] The "Start on login" state is true only when the shortcut exists AND its target exists.
- [ ] A second instance whose exe path differs from the running one shows a notice naming the running path, then exits. A test proves this through the instance-gate seam.
- [ ] `docs/USER_GUIDE.md` explains the notice in one plain sentence.
- [ ] The full gate is green.
