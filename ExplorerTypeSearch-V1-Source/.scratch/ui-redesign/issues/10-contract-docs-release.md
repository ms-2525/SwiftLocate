# 10 — Contract, docs, ledger and release

Read first: `docs/UI-Redesign-Plan.md` §5 (Slice 9) and §8.

**What to build:** The design system becomes the documented, checkable source of truth for any agent, and the work ships: the contract lists every token in both directions, the ledger and current state are updated, the user guide gains one plain-English paragraph, and Release and Dev are published without anything being started.

**Blocked by:** 09.

**Status:** ready-for-agent

- [ ] `docs/DESIGN-SYSTEM.md` lists every token, the four radii, the three lines, the six type sizes, the five buttons, the motion rules, the triage rule, the "add a control" and "add a surface" recipes, and the anti-patterns.
- [ ] The doc test passes in both directions: every token documented, and every documented token exists.
- [ ] `AI_LEDGER.md` lists the new owners in §4 and carries the redesign bullet.
- [ ] `CURRENT_STATE.md` records what changed, the proof numbers, the owner click-through and the limits.
- [ ] `USER_GUIDE.md` has one short paragraph in Bucket 3 tone: the app has a light, consistent surface and follows the Windows animation setting.
- [ ] The release version decision is recorded; the default is to publish under the current version unless the owner asks for 14.0.0.
- [ ] `scripts\Rebuild-SwiftLocate.ps1` runs: non-live gate green, Release and Dev published, shortcut retargeted, stale copies removed, both zips written, **nothing started**.
- [ ] The owner click-through from the plan is included in the hand-over, with the exact path to the Release executable.
- [ ] Global Search Step 2 (reuse cache) is still not started.
