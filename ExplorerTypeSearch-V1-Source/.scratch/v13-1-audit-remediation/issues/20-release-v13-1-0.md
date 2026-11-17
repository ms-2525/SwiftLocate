# 20 — Release v13.1.0 as a new GitHub release

**What to build:** The owner can download v13.1.0 from a new GitHub release. Both zips are built from the clean, tagged tree, and v13.0.0 is untouched.

**Blocked by:** 19

**Status:** ready-for-agent

- [ ] Version 13.1.0 and FileVersion 13.1.0.0 in the project file.
- [ ] Every SwiftLocate copy is stopped. The full gate is green: build with `-p:Platform=x64 -warnaserror`, then the full test run. Record the counts.
- [ ] Commit, tag `v13.1.0`, push. Never move, delete or re-upload `v13.0.0`, and never publish another v13.0.0.
- [ ] Rebuild from the clean tree with the release rebuild script. Never use PublishSingleFile or AnyCPU. The rebuild starts nothing.
- [ ] Both publish folders (Release and Dev) are checked:
  - the exe ProductVersion is 13.1.0;
  - the user guide, the third-party notes and the font licence are present;
  - no pdb, `log.md` or `settings.json`.
- [ ] Both zips are checked:
  - their entry counts match their folders;
  - the same inclusions and exclusions as the folders;
  - no `.zip.partial` is left behind.
- [ ] `gh release create v13.1.0` with both zips. A `gh release view v13.1.0` confirms both assets are uploaded with matching sizes.
- [ ] The paths, sizes, SHA256 digests, ProductVersion and release URL are recorded in `AI_LEDGER.md`, `CURRENT_STATE.md` and the audit report. Then commit and push those records.
- [ ] Temporary git worktrees left by earlier agents are removed with `git worktree remove`.
