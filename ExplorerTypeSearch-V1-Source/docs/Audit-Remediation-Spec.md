# Spec: v13.1 — close the 17/11/2026 milestone audit

Status: ready-for-agent. The implementer is DeepSeek. The owner is a
non-coder: never ask them a technical question, and report in plain English.

Read these first, in this order:

1. `AGENTS.md`
2. `AI_LEDGER.md` (Traps)
3. `CURRENT_STATE.md`
4. `docs/Milestone-Audit-Verification-2026-11-17.md` (what is real, what is
   done, mutation results)
5. `docs/Milestone-Audit-2026-11-17.md` Appendix B (the detail for each ID)
6. `.scratch/v13-1-audit-remediation/issues/` (the work: one file per
   ticket, numbered 01–20 in dependency order; each says what blocks it)

## Problem Statement

SwiftLocate v13.0.0 shipped. A milestone audit then listed 157 issues, and a
second, independent check confirmed about 119 of them as real and found
around 50 more. Some hurt the owner in daily use:

- **Global Search.** In Global Search, files that match only through their
  folder name never appeared for a heavy Recent user.
- **Delete.** A second press of Delete could recycle a different file from
  the one highlighted.
- **Settings.** A damaged or briefly locked settings file could silently wipe
  every setting.
- **The × on @list rows.** It does nothing.
- **Typing.** An unplugged network drive in a list or in Recent can freeze
  typing.
- **Snippets.** They misbehave with AltGr and accent (dead) keys.
- **After an upgrade.** The app can fail to start at login with no message.

Other issues hurt trust in the release proof. Nine one-line breaks to
important rules left the whole test suite green, so a green run did not
prove those rules. A few tests could write to the owner's real settings file.

Part of the work is already done and tested, but it is not committed. It
shares the working tree with DeepSeek's step 1 of
`docs/Global-Search-Phased-Loading-Logic.md`, which has not been reviewed.
One release script (`scripts/Rebuild-SwiftLocate.ps1`) was deleted from the
working tree by an unknown step after 21:12 on 17/11/2026. Because of that,
one repository test fails and the owner's double-click rebuild is broken.

## Solution

Ship v13.1.0 as a new GitHub release. Never touch v13.0.0. It will:

- keep every fix already made and tested;
- fix the remaining product issues that a user can notice;
- make each important rule provable by a test that fails when the rule is
  broken;
- bring the docs and code comments in line with what the app actually does;
- record a decision for every remaining audit item: fixed, deferred with a
  reason, or documented as intended behaviour.

The owner sees:

- folder-path matches always shown;
- Delete acting only on the highlighted row;
- settings that survive a bad file;
- a working × on @list rows;
- no freeze from dead network paths;
- correct snippets on international keyboards;
- a clear notice when the Global Search shortcut is refused or startup is
  blocked;
- a download that includes the user guide and licences.

## User Stories

### Global Search

1. As the owner, I want files that match only through their folder name to
   appear in Global Search, so that I find work files whose own names are
   generic.
2. As the owner, I want hidden files never to take a result slot, so that my
   result list is full of files I can see.
3. As the owner, I want the × on a row inside an @list section to remove that
   item from the list, so that I can tidy a list without opening Manage
   Items.
4. As the owner, I want a missing list item to stay greyed with a working ×,
   so that I can remove dead entries.
5. As the owner, I want a refused Global Search shortcut to show a tray
   notice that names the problem, so that I know to pick another shortcut.
6. As the owner, I want typing in Global Search to stay instant when a list
   or Recent holds a path on an unplugged network drive, so that one dead
   share never freezes the app.
7. As the owner, I want the search box to have focus again after Esc or Back
   from a settings page, so that I can keep typing at once.
8. As a keyboard user, I want every toggle on Global Search pages to be
   reachable with Tab and switchable with Space or Enter, so that I never
   need the mouse.
9. As the owner, I want a disk-search failure to say what actually failed,
   so that I am not told to install Everything when it is installed.
10. As the owner, I want `@docs @recent x` to treat the second `@recent` as a
    word, so that the query means what I typed.
11. As the owner, I want name matches shown first and path matches added
    below a divider, as the approved phased-loading sheet says, so that the
    list fills quickly and never jumps.

### Explorer popup and subfolder search

12. As the owner, I want Delete on a deeper subfolder row to recycle that
    file, so that Delete works on every row I can see.
13. As the owner, I want Delete never to act on a different row from the one
    highlighted, so that I never recycle the wrong file.
14. As the owner, I want a look-alike sibling folder (`D:\Work2` beside
    `D:\Work`) still refused, so that Delete never reaches outside the
    folder I am in.
15. As the owner, I want "Showing the top N" when a folder search is cut at
    the limit, with subfolder search ON or OFF, so that I know more matches
    exist.
16. As the owner, I want the best deep matches ranked in subfolder search
    even in big folder trees, so that a good match is not cut because its
    name sorts late.
17. As the owner, I want the highlight to stay on my row when results
    repaint, so that Enter or Delete acts on what I chose.
18. As the owner, I want excluded folders kept out of every answer (folder
    read, Everything list, open-folder paint, popup pre-paint), so that an
    exclusion means the same thing everywhere.
19. As the owner, I want Enter on a folder that is already open to bring
    that Explorer window forward, even when Windows hands over focus a
    moment late, so that I do not get a duplicate window.

### Folder panel and file pickers

20. As the owner, I want the folder panel to show for SwiftLocate's own
    Browse window even when it is slow to finish opening, so that the panel
    behaves the same for every picker.
21. As the owner, I want the panel to place itself again straight after a
    resolution or DPI change, sleep or unlock, so that it is never left off
    screen.
22. As the owner, I want a click on a dead favourite in the panel to say the
    folder is gone, so that the click is never silently ignored.
23. As the owner, I want Esc to close the Features card, so that every card
    closes the same way.
24. As the owner, I want Browse in list settings to let me pick a folder, not
    only type one, so that adding a folder is as easy as adding a file.

### Snippets and typing

25. As an owner with a German, French or Indian keyboard, I want AltGr
    characters not to reset the snippet buffer, so that triggers containing
    them still fire.
26. As the owner, I want accent (dead) keys to type correctly while snippets
    are on, so that SwiftLocate never breaks normal typing.
27. As the owner, I want snippet triggers read with the keyboard layout of
    the window I am typing in, so that a second layout works.
28. As the owner, I want the snippet loop guard (the marker check) proven by
    a test, so that a snippet can never trigger itself.

### Settings, startup and robustness

29. As the owner, I want a damaged settings file copied aside and never
    overwritten, so that I can recover my lists, aliases and snippets.
30. As the owner, I want a settings file that is briefly locked never
    replaced with defaults, so that an antivirus scan cannot wipe my setup.
31. As the owner, I want a failed save logged, so that support can see why a
    change did not stick.
32. As the owner, I want lists over 200 items kept intact on load, so that a
    hand-edited or older file never loses rows.
33. As the owner, I want a path like `C:\\` kept as the drive root, so that
    an exclusion never covers the whole drive by mistake.
34. As the owner, I want SwiftLocate to start at login after an upgrade, or
    tell me why it cannot, so that it is never silently missing.
35. As the owner, I want old logs pruned, so that the log folder does not
    grow without limit.
36. As the owner, I want a crash in background work logged, not lost, so
    that rare failures can be diagnosed.
37. As the owner, I want a crash never to leave a file dialog stuck on top,
    so that my desktop stays usable.

### Release and docs

38. As the owner, I want the download zip to include the user guide, the
    third-party notes and the font licence, so that the download is
    complete.
39. As the owner, I want the double-click rebuild to work again and report
    success or failure correctly, so that I can rebuild without help.
40. As the owner, I want the docs to describe Home/End as caret movement and
    settings pages as staying open, so that the docs match the app.
41. As the owner, I want the stale documents in the git root moved into an
    archive folder, so that nobody follows outdated instructions.
42. As the owner, I want v13.1.0 as a new GitHub release with both zips, and
    v13.0.0 untouched, so that the old download stays available.
43. As a future AI agent, I want `AI_LEDGER.md` and `CURRENT_STATE.md` to
    state what was fixed, what was deferred and why, so that nobody redoes
    or undoes this work.
44. As a future AI agent, I want every important rule backed by a test that
    fails when the rule is broken, so that a green run is real proof.

## Implementation Decisions

**Baseline first.**

- Restore the deleted rebuild script from git. Re-apply its two audit
  changes:
  - the failure message no longer says nothing was changed;
  - the zip is written to `<name>.zip.partial`, read back, its entry count
    compared with the file count, and only then moved into place.
- Do not refactor or rewrite the restored script. Make only those two
  changes; the repository's AGENTS.md describes the build pipeline.
- Commit the audit fixes and DeepSeek's phased-loading step 1 as two
  separate commits.

**Business rules that do not change.** These were decided by the owner and
recorded:

- Home/End move the caret; they do not jump to the first or last result.
- Settings pages never auto-dismiss.
- The approved Global Search size stays as it is. The 150 % scale finding is
  verify-only (T13).
- List sort order stays by full path. Document this as intended.

**List row ×.** The Global Search row builder gives @list section rows the
same × glyph button that Recent rows have. It raises the existing
"list item remove requested" event with the list's alias and the row's
path. The controller's existing handler removes the item and repaints. No
new store method is needed.

**Folder-search limit sentence.** When the shown results are cut at the
popup limit, the folder search (default subfolder OFF, and ON) reports
"Showing the top N", the same footer the other paths use.

**Liveness checks.** One shared, time-limited memo answers "does this path
still exist?" for Recent, lists, favourites and the panel. It reuses the
pattern of the disk source's two-second memo. Dead network roots are
answered from the memo and probed off the UI thread; until an answer
arrives the row is treated as alive. No per-keystroke disk call may run on
the UI thread.

**Subfolder ranking budget.** The deeper-folder candidate set is ranked
before it is cut, so the best matches survive. The repaint keeps the
current selection when that row is still present, and selects the first row
only for a new query.

**Keyboard translation for snippets.**

- Pass the "do not change keyboard state" flag to ToUnicode.
- Use the layout of the foreground window's thread.
- Do not treat AltGr (Ctrl+Alt) as a buffer reset.
- Put the translation behind a delegate seam so tests can supply a scripted
  layout.

**Path normalisation.** One normaliser owns trimming:

- a bare drive keeps its separator (`C:\`);
- rooted paths are made canonical (`..` removed, doubled separators
  collapsed);
- callers that cannot accept an exception get a non-throwing variant.

The four existing normalisers delegate to it.

**Lists on load.** The 200-item cap applies only when adding. Loading keeps
every saved row.

**Startup after an upgrade.**

- At start, if the Start-on-login shortcut points to a different exe from
  the running one, repair it to point at the running exe.
- When the single-instance lock is held by a different exe path, show a tray
  or message notice naming the running copy; never exit silently.

**Robustness.**

- Log unobserved task exceptions once each, under a category name.
- Guard every step of `Dispose` independently.
- Prune logs past a fixed count or age.
- Reset the log writer after an IO error.
- On a crash, release any dialog the panel made topmost.

**Panel after system attention.** The resync after resume, unlock or display
change looks at the foreground window again through the same route as a
normal foreground change. This is already written; T03 adds the test.

**Dead code.** Remove members with no production caller. For
`FilePickerKeyGate.SwallowEscape`:

- if `docs/Folder-Panel-Spec.md` or `docs/File-Dialog-Search-Spec.md`
  requires swallowing Escape, wire it in;
- otherwise delete it and its test, with the reason in the ledger.

**Release.**

- Bump the version to 13.1.0 (FileVersion 13.1.0.0).
- Stop every SwiftLocate copy, run the full gate, then commit, tag v13.1.0
  and push.
- Rebuild from the clean tree. Check both publish folders and both zips:
  the new docs are present; no pdb, `log.md` or `settings.json`.
- Create a new GitHub release with both zips.
- Record the paths, sizes, SHA256 digests, ProductVersion and URL in
  `AI_LEDGER.md`, `CURRENT_STATE.md` and the audit report.

**Hard rules, unchanged from the brief:**

- Always `-p:Platform=x64`; never PublishSingleFile; never AnyCPU.
- Never re-tag, overwrite or delete v13.0.0.
- Never weaken, delete or skip a test to get green. Replacing a test because
  an approved Logic Sheet changed the behaviour is allowed, and the commit
  must name the sheet.
- One writer per file at a time.

## Testing Decisions

A good test drives the highest existing seam and asserts what the owner
would see: a row, a sentence, a file on disk, a tray notice. It never
asserts private fields. It uses literal expected values, never values
recomputed with the production formula.

Every fix for a Bucket 1 rule is mutation-proven:

1. break the rule with a one-line change;
2. run the targeted tests and record the red line;
3. put the change back;
4. run them again and record green.

Record these runs in the verification file's mutation table.

Seams to use, all of them existing (prefer these, in this order):

| Seam | Covers | Prior art |
|---|---|---|
| Global Search controller with the fake view | lists, Recent, liveness memo, the `@recent` reparse, refocus, failure wording, the refused-shortcut event | `GlobalSearchControllerTests`, `GlobalSearchTestDoubles`, `RecentWalkthroughTests` |
| Global Search window render | the list row × button and accessible toggles | `GlobalSearchWindowRenderTests` |
| Global Search disk source with the scripted responder | path band, hidden slots, exclusions on the Everything list path | `EverythingGlobalSearchSourceTests` |
| Search orchestrator with the fake popup and search | Delete, "Showing the top N", highlight kept on repaint | `DeleteSelectedTests` and the orchestrator suites |
| Subfolder decorator with the recording search | the candidate budget, rethrow | `SubfolderSearchDecoratorTests` |
| Folder panel controller with the fake probe, view and recheck queue | E-items, own picker, re-observe | `FolderPanelControllerTests`, `FolderPanelTestDoubles` |
| App controller builder | resume/unlock resync (E4, M10), own-window wiring (M8), exclusions at the open-folder paint and popup pre-paint (M1, M2), startup notices | `AppControllerTests`, `FolderPanelAppRoutingTests` |
| Snippet expander plus a new key-translation delegate | AltGr, dead keys, layout, the marker guard | the existing `SnippetExpander` suites |
| Settings load/save against a temp folder | lists over 200, the `listAliases` load side (C4) | `SearchSettingsRecoveryTests`, `SettingsJsonByteIdentityTests` |
| Focus primitive with delegates | already done | `FocusBringToFrontTests` |
| Repository conventions | the ledger names only existing paths, docs present | `RepositoryConventionsTests` |

The key-translation delegate is the only new seam. Keep it to one function:
key data in, characters out.

No test may write to `%LocalAppData%\SwiftLocate`. Builders must pass a
no-op save.

## Out of Scope

- Splitting the 32 source files over 400 lines (G1).
- A bulk rewrite of the 529 empty catch blocks (G8). Only the catches named
  in tickets are changed.
- Merging the four `MergeSavedJson` copies (C18).
- Any change to the approved Global Search window size (the DPI finding is
  verify-only).
- Changing the list sort order (C11); it is documented instead.
- Multi-line Enter in snippets (P2-7); this is an owner rule.
- Steps 2 and later of `docs/Global-Search-Phased-Loading-Logic.md` (result
  reuse, faster path search).
- Any change to v13.0.0.

## Further Notes

- **Phased-loading step 1.** The working tree holds DeepSeek's step 1 of the
  phased-loading sheet beside the audit fixes. Two files are touched by
  both: the Global Search disk source and the controller. The path-stage
  decision must use the count of rows that really match the words, not a
  count that includes Recent padding. T01 checks this.
- **Last full gate (17/11/2026).** Build: 0 warnings. Tests: 3,018 passed,
  1 failed. The failure was only `Ledger_NamesOnlyExistingPaths`, caused by
  the deleted rebuild script.
- **The owner's screen** is at 150 % scaling (AppliedDPI 0x90).
- **Commits** end with
  `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>` when Claude
  writes them. DeepSeek uses its own attribution line.
