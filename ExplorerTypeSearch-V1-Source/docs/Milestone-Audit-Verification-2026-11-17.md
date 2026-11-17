# Milestone audit — independent verification (17/11/2026)

This file checks every item in Appendix B of
`docs/Milestone-Audit-2026-11-17.md` (157 items, IDs A1–J10). Each one was
read against the source and, where it mattered, tested by mutation: a
one-line break in the code, a test run to see whether anything goes red, then
the change put back.

The baseline before any change was: build 0 warnings, 0 errors; 2,963 tests
passed and 0 failed; git clean at `27f1b6f`; v13.0.0 published with both
zips.

## 1. Were the audit's issues real?

Mostly yes. About three in four were real and still open. Several were real
but less serious than claimed. A small number were wrong.

| Verdict | Count | Items |
|---|---|---|
| Real and still open | 119 | Every ID not listed below. Severity corrections are in §2. |
| Already fixed in v13 (verified) | 22 | A1, C1, C3, C7, C10, D1, D2, D3, E1, E3, F1, F2, F4, F9, H1, H2, H3, H6, H15, I9, J1, J7 |
| False positive | 7 | A13, B12, C9, C17, E17, G12, I11 (mostly; only one weak test survives) |
| Stale (already resolved, or numbers out of date) | 6 | C13 (partly), D16, E19 (partly), H13 (the README part), I2 (only the concurrency file is left), I16 |
| Unprovable (the mechanism described is wrong, or it cannot be reproduced) | 3 | A9, E18 parts (a) and (b), G7 |

Partial false positives, where the item is real but one part is wrong:

- **C8 / G3.** `FolderAliases.MaxAliasLength` is used.
  `ListAliases.MaxAliasLength` and `AliasToken.Same` are dead outside tests.
- **E18 (c).**

One proposed fix was wrong:

- **H4.** Adding `-p:Platform=x64` to the publish line alone moves the output
  to `bin\x64\...`, which breaks the owner's Start-on-login shortcut. The
  correct fix also passes `-o` with the old folder. The file set was
  checked: 476 files, the same as before.

## 2. Severity corrections

| ID | Audit said | Verified | Why |
|---|---|---|---|
| F3 | Minor | **Major** | A refused Delete on a deeper subfolder row moved the highlight to row 1. A second Delete then recycled a different file. |
| C12 / H8 | Risk | **Major** | Any read error (an antivirus or sync lock, not only a hand-edit) loaded defaults. The next save then overwrote every setting. |
| A2 | Major | Moderate | Hidden rows only shorten the list; no data is wrong. |
| B3 | Major | Minor | The compiler already enforces numeric-only. |
| D12 | — | Info | Overstated. |
| D13 | — | Real, different | The real numbers are 10–13 MB a day, and `log-99` grows without limit once the cap is reached. |
| F7 | — | Nit | Weaker than described. |
| C2 | Major | Minor–Moderate | The spec and acceptance row fail. The × works on the Manage Items page. |

## 3. Tests that could not fail (mutation survivors)

Each line is a one-line break to the code that left the whole suite green.
"Now covered" means a test written on 17/11/2026 goes red when the break is
put back in.

| # | Break | Gap | State |
|---|---|---|---|
| M1 | Exclusions removed from the open-folder paint (AppController) | C5 / I3 | Open |
| M2 | Exclusions removed from the popup pre-paint (AppController) | C5 / I3 | Open |
| M3 | Exclusions removed from the folder-read answer (EverythingSearchService) | C5 / I3 | Now covered (`ExcludedPathsSurfaceTests`) |
| M6 | Exclusions removed from the Everything list answer (EverythingSearchService) | C5 / I3 | Open (needs the engine seam) |
| M4 | The foreground check in "focus existing folder" inverted | I4 / F12 | Now covered (`FocusBringToFrontTests`) |
| M7 | The snippet marker check inverted (SnippetExpander) | I10 / D14 | Open |
| M8 | `ownProcess: false` in the own-window wiring (AppController) | F2 | Open |
| M9 | The subfolder rethrow removed (SubfolderSearchDecorator) | A1 | Now covered (`On_DeeperFailure_WithNoDirectHits_Rethrows`) |
| M10 | `_mouse.Restart` removed from the resume/unlock resync | F5 | Open |

Controls that went red as expected: M5 (Shift), M11 (the stale-delete
guard), M12 (Shift+Delete), R1 (DirectFolderListing readable), R2 (popup
centring).

## 4. Problems the audit missed

These were found by this verification. A ticket number means the item is
still open (see `.scratch/v13-1-audit-remediation/issues/`, where T05
means `05-*.md`). "Done" means it is
fixed in the working tree and tested.

| Area | Finding | Severity | State |
|---|---|---|---|
| Global Search | Folder-path matches were skipped once about 20 Recent entries were live, because Recent padding counted as "name matches". | Major | Done |
| Release | The zip had no readme, user guide, third-party notes or font licence. | Major | Done |
| Settings | Saves were not flushed to disk. A failed save was silent. | Minor | Done |
| Global Search | A refused shortcut was silent. It now shows a tray notice. | Minor | Done (J2) |
| Snippets / typing | AltGr clears the snippet buffer. Dead keys break because ToUnicode is called with flags 0. The wrong thread's keyboard layout is used. | Medium | T05 |
| Global Search / lists / panel | `exists()` runs on the UI thread for every row on every key, so a dead network path freezes typing. | Medium | T06 |
| Subfolder search | Only the first 100 names, sorted A–Z, are ranked, so the best deep matches can be cut. | Major (ON mode) | T07 |
| Popup | `SetResults` jumps the highlight back to row 1 on every repaint. | Minor | T07 |
| Paths | `C:\\` is normalised to the drive-relative `C:`, which can exclude a whole drive. There are four separate path normalisers that disagree. | Minor | T08 |
| Lists | A list with more than 200 items is cut on load, and the next save loses the extra rows. | Minor | T09 |
| Global Search | `@docs @recent x` drops the second `@recent` as a scope word. | Cosmetic | T09 |
| Startup | After an upgrade, a stale Start-on-login shortcut starts the old exe, which holds the single-instance lock. The new exe then exits silently. | Medium | T10 |
| Robustness | No `UnobservedTaskException` logging. `Dispose` is unguarded. Logs are never pruned. The log writer is not reset after an IOException. A crash can leave a dialog topmost. | Low | T11 |
| Global Search UX | After Esc/Back the search box may not get focus back (unverified). The toggle "borders" are not keyboard-accessible. Any disk error shows the "needs Everything" sentence. | Low–Medium | T12 |
| Global Search | On a 150 % screen the window scale is read from the tray process's main window, which may give 1.0. | Unverified | T13 (verify only) |
| Code health | `FilePickerKeyGate.SwallowEscape` is tested but no production code calls it. Plus four more dead members. | Nit | T15 |

## 5. Fixed in the working tree on 17/11/2026 (not yet committed)

Each fix was mutation-proven: break it, see a test go red, put it back, see
green.

- **H4, H5, H7, H10** — build and rebuild scripts:
  - x64 plus the same output folder;
  - the zip is staged and its entry count checked before it replaces the old one;
  - the double-click script returns the real exit code;
  - an honest failure message.
- **H12 and the zip readme** — the zip now ships the user guide, the
  third-party notes and the JetBrains Mono OFL licence.
- **H8 / C12 / G4** — a damaged settings file is copied aside, and saving is
  blocked if that copy fails. Load and save failures are logged. Saves are
  flushed to disk.
- **A2** — hidden rows no longer use up visible slots.
- **Path band** — Recent padding no longer skips the folder-path search.
- **F3** — Delete works on deeper subfolder rows. A sibling folder that
  shares the prefix is still refused.
- **J2** — a refused shortcut shows a tray notice.
- **F12 / I4** — "focus existing folder" polls for up to about 120 ms and is
  now tested.
- **E2** — our own Browse picker gets the same late-band recheck as any
  other picker.
- **E4** — the panel is looked at again after a resume, unlock or display
  change. **This one has no test yet: T03.**
- **Test honesty:**
  - I1 / N1: the live tests now reach Everything;
  - I6: tests can no longer write the real `settings.json`, and the shared
    search-word setting is restored afterwards;
  - I8: three missing "not null" checks added;
  - A1: rethrow test added;
  - C5: folder-read surface test added.
- **Docs:** 17 drift corrections, including Home/End as caret movement and
  settings pages that never auto-dismiss. A new `docs/USER_GUIDE.md`.

The same working tree also holds DeepSeek's step 1 of
`docs/Global-Search-Phased-Loading-Logic.md`. It replaces the
"Searching the whole disk…" card with a skeleton, per the approved sheet;
the old tests were replaced, not weakened. It has not been reviewed: T01.
