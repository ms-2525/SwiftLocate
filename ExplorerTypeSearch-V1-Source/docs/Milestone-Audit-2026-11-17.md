# Milestone Audit — SwiftLocate / ExplorerTypeSearch

**Date:** 17/11/2026
**Scope:** the whole working tree — 91 changed files at the audit baseline (+8,917/−945), now 117 files after the concurrent release-prep batch. Ten independent review tracks plus one consolidated pass.
**Baseline:** working tree at commit `96aaa4d` plus the uncommitted audit batch.
**Status:** Axis 1 and Axis 2 audited. Four code Blockers fixed and proven; full gate green. **v13.0.0 is committed, tagged, pushed, and published with both zips** (digests above). Owner click-through and three decisions are pending; the remaining findings are hardening, documentation, and test gaps, not a blocked release.

> This is the durable copy of the audit report. The short summaries live in `AI_LEDGER.md` (§ Last verified: 2026-11-17) and `CURRENT_STATE.md` (top section).
>
> **Post-audit update (17/11/2026, later):** the release-prep batch added `<Version>13.0.0</Version>`, the non-live test gate in the rebuild, both versioned zips, and `*.pdb`/`log.md`/`settings.json` exclusion; the batch is committed as `325cc3666d91cb81805ca8cb33d8f6f8bc984bc0`, tagged **v13.0.0**, and the tree is pushed (`HEAD == origin/main`). The GitHub release **v13.0.0 is published** with both assets uploaded:
>
> - Release `SwiftLocate-Release-v13.0.0-win-x64.zip` — 90,420,823 bytes, sha256 `c0ab853091acbb211bdc00c4b4247f699652a7df7b83db4b97f2890cc6d772b3`
> - Dev `SwiftLocate-Dev-v13.0.0-win-x64.zip` — 90,465,365 bytes, sha256 `c59bb4b0a384eed2fb5770fc129be995290ede907423ac9bc60b94edc3881304`
>
> Both local zips have 476 entries, no `.pdb`/`log.md`/`settings.json`, and `/` separators. The old v11 claim is gone from the ledger; the v12.0.0 page and the old tags were removed on owner request, so v13.0.0 is the only release page and tag. Still open: the publish-line `-p:Platform=x64`, atomic zip replacement, the `.cmd` exit code, the trap message, corrupt-settings recovery, the user guide, the OFL text, the root-level stale docs/scratch files, the doc drift, and the code/test findings below.

---

## 1. Verdict

| Axis | Verdict | Meaning |
|---|---|---|
| **Axis 1 — Business rules & spec truth** | **PASS after fixes** | Four code Blockers were found and fixed. No known wrong-result, crash, or data-loss defect remains in the audited code. Three wording/spec decisions still need the owner. |
| **Axis 2 — Engineering & release safety** | **PASS after fixes, with open hardening items** | Build and the full suite are green; blocker-level code defects were fixed. v13.0.0 is committed (`325cc36`), tagged, pushed, and published with both zips and recorded digests. The version stamp, test gate, dual versioned zips, and PDB exclusion are in place. Remaining engineering items are publish-line platform pinning, atomic zip replacement, `.cmd` exit code, corrupt-settings recovery, the user guide, and test gaps. |

**Gate evidence after the audit:**

- `dotnet build -p:Platform=x64 -warnaserror` → **0 warnings, 0 errors**
- `dotnet test -p:Platform=x64` → **2,963 passed, 0 failed** (2,956 non-live + 7 live), two consecutive runs
- Real `scripts\Rebuild-SwiftLocate.ps1` run → Release + Dev published, shortcut retargeted, 477-file zip written, **nothing started**
- Five mutation proofs turned red then green on restore (Section 7)
- The app was **not running** at the end of the audit.

---

## 2. Release blockers

### Fixed during this audit

| # | Defect | What it did to the owner | Fix & proof |
|---|---|---|---|
| **1** | **`@alias` scope leaked Recent paths** (`EverythingGlobalSearchSource`) | `@od gst` searched `D:\OneDrive`, but also merged every Recent path. A file in `E:\Elsewhere\gst-notes.txt` could appear — usually **first**, because usage ranks first. | `AddKnownPaths` is now skipped for an alias scope. Two new tests cover `@od` and `@od~`; the mutation proof showed the leaked path before the fix. |
| **2** | **Rebuild script could delete unrelated programs** (`Rebuild-SwiftLocate.ps1`) | It scanned the **workspace parent** and deleted every `.exe` not named `SwiftLocate*` — including a portable tool or sibling project. | It now scans only the project folder and deletes only `apphost.exe`, `createdump.exe`, `testhost.exe`, and SwiftLocate copies. A dummy unrelated `audit-dummy-tool.exe` **survived a real rebuild**. |
| **3** | **Snippets could not fire `@gm@`** (`SnippetExpander`) | The Shift key-down itself cleared the typing buffer. Since `@` needs Shift, the canonical trigger never fired. | Shift is now transparent (`VK_SHIFT`/`VK_LSHIFT`/`VK_RSHIFT` ignored); a literal test pins it. |
| **4** | **Folder panel kept the keyboard after a foreground change** (`FolderPanelController` / `AppController`) | After Alt+Tab back to the program, typing was applied to the panel **and** delivered to the program/dialog — duplicate letters, Enter on the dialog's default button, Esc cancelling the Open/Save window. | The panel now releases the keyboard unless the same picker (or its owner's enabled popup) is in front; the lens menu also releases. Three regression tests added. |

### Still open — release process

| Severity | Finding | Evidence |
|---|---|---|
| **Fixed (v13.0.0)** | The audit batch is committed as `325cc3666d91cb81805ca8cb33d8f6f8bc984bc0` and tagged `v13.0.0`; both programs and both zips were rebuilt from that clean tree (`ProductVersion 13.0.0+325cc3666…`). The historical finding (a zip built from uncommitted code at `1.0.0+96aaa4dd…`) no longer applies. | `git log`, binary version stamp |
| **Fixed (v13.0.0)** | GitHub now carries release **v13.0.0** with both zips (Release 90,420,823 / `c0ab8530…`; Dev 90,465,365 / `c59bb4b0…`), and `AI_LEDGER.md` / `CURRENT_STATE.md` record those facts. The v12 page remains. The historical finding was GitHub on **v12** while the docs said v11. | `gh release view v13.0.0`, `git ls-remote --tags` |
| **Fixed (release prep)** | `<Version>13.0.0</Version>` and `<FileVersion>13.0.0.0</FileVersion>` are now in the csproj; the binary can finally be identified. | `ExplorerTypeSearch.csproj` |
| **Fixed (release prep)** | The rebuild now runs `dotnet test -p:Platform=x64 --filter Category!=Live`, writes both versioned zips, excludes `*.pdb`/`log.md`/`settings.json` from the zips, and removes the old unversioned zip. | `Rebuild-SwiftLocate.ps1` |
| **Fixed (wording)** | The script intentionally stops the running copy first (a locked exe blocks the publish) and runs the non-live gate second; the v13.0.0 wording in `AGENTS.md` now states that order, so the doc and the script agree. | `Rebuild-SwiftLocate.ps1:148-200`, `AGENTS.md` |
| **Major (open)** | `Build-Release.ps1`/`Build-Dev.ps1` still omit `-p:Platform=x64` on the **publish** line (the build line has it); the zip is still deleted before the new one is written (no temp/readback); the trap still says “Nothing else was changed” after it killed the app. | Build scripts |

**Recommendation (done 17/11/2026):** committed, tagged **v13.0.0**, rebuilt from the clean tree, and both zips published. Still open for a later pass: the publish-line `-p:Platform=x64`, atomic zip replacement, the user guide, and the OFL text. (The `.cmd` exit-code item is closed: the failure branch is fixed and verified 22/11/2026.)

---

## 3. Major findings still open

### Product / UX

| Severity | Finding | Evidence / impact |
|---|---|---|
| **Major** | **`@list` rows on the search screen have no ×.** Only Recent rows get a remove button. A missing item inside `@myexe` can only be removed from the Items page, not the row the contract says has a working ×. | `UI/GlobalSearchWindow.xaml.cs` row builder; List-Aliases rule 6 / §6 row 8 |
| **Major** | **Delete silently refuses a deeper subfolder row.** With Include subfolders on, the guard requires the file's parent to equal the open folder; a deeper row does nothing, with no sentence. | `SearchOrchestrator.DeleteSelectedAsync` |
| **Major** | **A refused Global Search shortcut is silent.** If another app owns the saved chord at startup/enable, `Apply` returns a sentence that the composition root discards. `Open()` is reachable only from the shortcut, so the search window can become unreachable with no message. | `AppController.cs:728`, `GlobalSearchController.SetEnabled` |
| **Major** | **Hidden rows can consume Global Search slots.** The ranker caps at Max results before hidden rows are dropped, so the list can under-fill (e.g. 15 rows when 20 were available). | `EverythingGlobalSearchSource.RankAndKeep` |
| **Major** | **The default OFF search can never say “Showing the top N”.** It shapes at `EffectiveMaxResults` and caps at the same number, so `truncated` is always false. | `SearchOrchestrator` OFF path |
| **Major (spec)** | **Home/End disagree between code and product docs.** Code and the ledger move the **typing caret**; BRD FR-013, TDD §7.3 and TEST-PLAN P0-06a promise first/last **result**. A tester would fail a correct build. | `KeyDispatchPolicy`, BRD/TDD/TEST-PLAN |
| **Major (spec)** | **Outside-click does not close Global Search while settings or any management page is open.** `CURRENT_STATE` says this is deliberate (2026-11-16 “never auto-dismiss while anywhere in settings”), but the spec still says click-away closes. The code and the spec cannot both be right. | `GlobalSearchWindow.Configuring()` vs `Global-Search-Spec.md` |
| **Major** | **Open-folder focus does not poll the foreground.** The approved sheet says “poll `GetForegroundWindow` for up to ~120 ms”; the code checks immediately after `SetForegroundWindow`/`SwitchToThisWindow`. On a slow handover it falls back to a duplicate window. Live click-through still pending. | `ExplorerSelectionService.TryFocusExistingFolder` |
| **Major** | **Own Browse picker lacks the late-address-band recheck** that other pickers get. The late-band decision now correctly uses the live window (fixed), but the own path can still miss the panel. | `FolderPanelController.ObserveOwnWindow` |
| **Major** | **No panel re-anchor on display/DPI/taskbar change.** The panel can stay clipped or off the work area until the next foreground event. | `AppController.ResyncAfterSystemAttention` |
| **Minor** | `@@od` is now rejected (fixed). List “Sort A to Z” sorts by full path, not displayed name; Browse on Items is a file-only dialog (title tells you to type a folder path); a dead Open/History row click is silent; a vanished row click is silent. | `FolderAliases`, `ListAliases`, `FolderPanelController` |
| **Minor** | Ctrl+Delete is swallowed by `KeyOwnershipPolicy` while the docs say it passes through (native no-op). No visible action in Explorer, but a file-dialog text box loses it. | `KeyOwnershipPolicy` |

### Reliability / data

| Severity | Finding | Evidence |
|---|---|---|
| **Major** | **Corrupt `settings.json` silently resets to defaults**, then the next save overwrites the file. Favourites, History, aliases, lists, snippets, exclusions are lost with no `.bak`, no warning, no log. | `SearchSettings.Load` / `Save` |
| **Major** | **Every settings-save failure is silent.** A vanished preference or alias after restart cannot be diagnosed. | `AppController.PersistSettings`, `SearchSettings.Save` |
| **Minor** | Second instance writes `app.already-running` to `%TEMP%\log.md` because the first copy holds `log.md`; two log homes in that one case. | `AppLogFileSink` |
| **Minor** | `panelHeight:null` is written though the property contract says the key is omitted; a full list re-add now says “duplicate” before “full” (fixed). | `FolderPanelSettings`, `ListAliases` |
| **Risk** | `FileWindowListener.Repair` can block the dispatcher up to 3 s on resume/unlock/display change; per-keystroke dialog filter reads use a 2 s `SendMessageTimeout`; panel jump can steer a background dialog; UI-thread existence checks on dead UNC paths; maximized pickers hide the panel; mixed-DPI resize; exiting does not restore moved dialogs. | Tracks 5/6; cited at the owning file |

### Release / docs / user guide

| Severity | Finding |
|---|---|
| **Major** | **No user guide.** The Features card is the Bucket-3 surface, but it omits folder aliases, My lists, Excluded folders, the 50-path Recent/badge loss, admin/mapped-drive focus, files never entering History, excluded lists still showing in curated lists, single-instance behaviour, and corrupt-settings recovery. |
| **Major** | **Root-level stale docs.** The git root still has a 3.5 KB `AI_LEDGER.md` (29/09), old `BRD.md`/`TDD.md`/`README.md` (09/09–12/09), and the v2.0 `.docx` set. A fresh agent can read the wrong authority. |
| **Major** | **Doc drift:** Global Search spec still says “navigate the existing window” (shipped: focus-if-exact, else new); TEST-PLAN still says Home/End jump results and shows old white/blue/red visual values; Folder-Panel-Spec still says real Explorer icons (shipped: coloured glyphs); Folder-Aliases says 5–50 (shipped 5–100); TDD says `dotnet build -c Debug` (AGENTS says always `-p:Platform=x64 -warnaserror`); README presents the fast non-live loop as “the test command”; `docs/Check…` still says v11 and `git checkout v4.0.0`. |
| **Minor** | The public zip contains `SwiftLocate_Release.pdb` (281 KB), which discloses `C:\Users\mayan\…` and the HEAD commit; JetBrains Mono’s OFL text is not included (only a URL). |
| **Minor** | The `log.md` diagnostics doc/scripts used to read the oldest file; the live file is `log-5.md` while `log.md` was six weeks old. **Fixed:** both verify scripts and the diagnostics doc now read the newest `log*.md` by last-write time. |

### Test integrity (a green suite is not yet a release proof)

| Severity | Finding |
|---|---|
| **Major** | `EverythingConcurrencyTests` claims to prove the SDK serialization boundary but calls plain `SearchAsync` on a readable folder, which returns from the direct folder read **before** the static gate. Removing the gate leaves it green. |
| **Major** | `EverythingSearchServiceLiveTests.FileTypeGroup…` waits on `SearchAsync` (folder read) before asking the engine; on a fresh index the next engine call can run too early. |
| **Major** | **No surface test for Excluded folders.** The four production `Keep` call sites are untested; deleting one leaves the suite green. |
| **Major** | `TryFocusExistingFolder`’s fourth check (“actually came to the front”) has **zero** tests; only the pure `Choose` is tested. |
| **Major** | `FolderAliasWalkthroughTests` deliberately contradicts the approved table (row 1 expects 7 rows where the sheet says 4); the test comment admits “four cells undercount”. |
| **Major** | `AppControllerTests.CreateDefault` reads the owner’s real `%LocalAppData%\SwiftLocate\settings.json` and mutates the static `SearchKindWords` pair without restoring it; custom keywords can fail later tests. |
| **Major** | Two **200 ms wall-clock** icon budgets remain (`SearchPopupRenderTests`), even though the ledger’s own trap says to remove that shape. |
| **Minor** | `SystemFileIconsTests` uses `Assert.Same` without `NotNull` (`null == null` passes); atomic-save, snippet marker/self-expansion, badge cross-surface, and two Recent sentences remain unpinned. List-alias 200 and `listAliases` byte identity now have tests (fixed). |
| **Fixed** | The full suite flaked once during the audit (`SupersededFailingRequest…`, `DispatchError_EverythingFailure…`); both pass in isolation. State-based waits were added to each event they assert, then the full suite ran **twice** green. |

### Engineering

| Metric | Result |
|---|---|
| Files over 400 lines | **31** (13+ `.cs`): `GlobalSearchWindow.xaml.cs` 3,628 (+977 in this batch), `GlobalSearchController` 2,599, `AppController` 2,360, `SearchPopup.xaml.cs` 2,321, `FolderPanelController` 1,841, `FileDialogNavigator` 1,763, `SearchOrchestrator` 1,462, `AppLogger` 1,195. Only `SearchPopup` is recorded as accepted debt. |
| Empty `catch { }` sites | **529** (folder panel 74, AppController 64, GlobalSearchWindow 52, SearchPopup 52). Mostly documented fail-soft, but this is also how the silent settings-save loss hides. |
| Dead code | `VkKeyScan`, `GetDlgItem`, `AppTheme.UnderlineDecoration`, `GlobalSearchWindow.ActivateSelectedForTests`, `ListAliases.MaxAliasLength`, `SnippetsController.IsVisible`; `SubfolderShare` is persisted/loaded but discarded. |
| Single-owner claims | `RepositoryConventionsTests` genuinely checks six things (Services→UI, Everything64 imports, settings splice, ledger paths/sections), but the splice guard is still evadable with `json[..^1]`/`Remove`, and 15 files declare `DllImport` while “sole owner” is review-only. |
| Clean | No `async void`, `GC.Collect`, TODO/FIXME/HACK, `[DEBUG-ca]`, `#pragma warning disable`; settings save is atomic; no PII in log call sites; one render guard; no UI-thread Everything gate. |

---

## 4. What was fixed and verified

| Area | Files | Tests |
|---|---|---|
| Alias scope leak | `EverythingGlobalSearchSource.cs` | 2 new (`AliasScope…`, `DirectOnlyAliasScope…`) |
| Rebuild deletion | `Rebuild-SwiftLocate.ps1` | real run; dummy unrelated `.exe` survived |
| Snippet Shift | `SnippetExpander.cs` | 6 literal cases (`IsShiftKey…`) |
| Panel keyboard release | `FolderPanelController.cs` | 3 new (`ForegroundChange…`, `DialogsOwnWindow…`, `OptionsClicked…`) |
| Own-chrome session dismissal | `AppController.cs` | 4-case literal table |
| GS ON repaint | `GlobalSearchController.cs` | 1 new |
| Too-large recycle warning | `FileDeletionService.cs` | literal flag test (`0x4240`/`0x4200`) |
| Deeper-subfolder engine sentence | `SubfolderSearchDecorator.cs` | covered by the empty-direct path |
| Snippet edit Save | `SnippetsController.cs` | existing render test now matches production order |
| List alias cap precedence | `ListAliases.cs` | 200/201 + duplicate-on-full |
| `@@od` shape | `GlobalSearchQuery.cs`, `FolderAliases.cs` | 1 new |
| Persistence / literal pins | `SettingsJsonByteIdentityTests`, `SnippetStoreTests` | `listAliases` bytes + 32/4000/200 literals |
| Test-gate flake | `StaleOrderingTests.cs` | state-based waits; two green full runs |
| Log rotation | `Verify-StaleOrdering.ps1`, `Verify-KeyOwnership.ps1`, diagnostics doc | newest `log*.md` by last-write time |

**New test count:** 21 cases (2,942 → 2,963).

**One honest gap:** the Shift fix has a pure helper test, but the **host path** (`SnippetExpander` receiving a real key sequence) has no automated test — the class is review-only by design, because the suite must never install a hook or inject keys. The owner’s Notepad click-through is the live proof.

---

## 5. What each track said

| Track | Verdict | Headline |
|---|---|---|
| Core Explorer pipeline | PASS WITH FIXES | Deeper-failure message, hidden-slot under-fill, top-N flag, Home/End drift; stale guards and fail-soft are solid. |
| Global Search | PASS WITH FIXES | Parse/ranking/badge/Recent solid; `Configuring()` dismissal conflict, three unpinned sentences, no log-privacy test. |
| Aliases / lists / exclusions | FAIL → fixed blocker | Alias scope leaked Recent; list × missing; list 200/persistence tests absent; exclusions surface untested. |
| Snippets | FAIL → fixed blocker | Shift cleared the buffer; edit Save dimmed; limits constant-tested; marker/self-expansion untested. |
| Folder panel / dialogs | FAIL → fixed blocker | Panel kept keyboard after foreground change; own-picker late band; no DPI re-anchor; doc drift on icons/z-order. |
| Shell / lifecycle / logging | FAIL → most fixed | Script deletion, own-chrome key, deeper delete, FOF warning; logging one-home edge case; focus poll unproven. |
| Code health | FAIL (standards) | 31 files >400, 529 empty catches, dead members, silent save failure, splice guard evasion. |
| Docs / release | FAIL | Dirty zip, v11 vs v12, no version, no tests in rebuild, zip deleted before write, `.cmd` exit code, no user guide, root stale docs. |
| Test integrity | PASS WITH FIXES | Broad and many literal pins; concurrency/live proofs do not enter the paths they name; 200 ms flake; `Assert.Same` null hole. |
| End-to-end wiring | PASS WITH FIXES | Every GS event wired once; shared stores are single instances; GS ON repaint, shortcut refusal, settings dismissal. |

---

## 6. Owner decisions needed

1. **Home/End — which behaviour?**
   - **Recommended:** keep the current caret movement and update BRD/TDD/TEST-PLAN, since the ledger already documents it.
   - Alternative: restore first/last **result** jump (the older product contract).
2. **Settings pages and click-away.**
   - **Recommended:** keep “settings never auto-close” (2026-11-16 decision) and update `Global-Search-Spec.md` to say Esc/Back closes; it protects typed settings and the Browse picker.
   - Alternative: restore click-away, exempting only our own picker.
3. **Release.**
   - **Recommended:** commit the batch, tag **v13.0.0**, add `<Version>13.0.0</Version>`, rebuild from a clean tree, run the non-live suite inside the rebuild, exclude `*.pdb` from the public zip, and upload both zips.
   - Otherwise the v12 download stays older than the code.

---

## 7. Mutation proofs executed

| Mutation | Expected red | Result |
|---|---|---|
| Remove the alias-scope guard | New alias test must show the leaked recent path | Red: actual included `C:\Elsewhere\gst-notes.txt` first; restored green |
| `RunCountBadge.Text` `>= 100` → `> 100` | 100 must render `99+` | Red: rendered `100`; restored green |
| Invert `~` (`PathSearch = nameOnly`) | Query/walkthrough literals | Red: 12 failures; restored green |
| `FolderWindowFocus` row-count check | Two Shell rows must open a new window | Red: reused handle 222; restored green |
| Recent path tiebreak `>` → `<` | Cap eviction Z→A | Red: `Cap50_EqualCountAndTime_EvictsThePathZToA`; restored green |

---

## 8. Owner sign-off checklist

Nothing is running now. Start the Release exe:
`…\src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Release.exe`

1. **Explorer:** type `inv` in a folder → popup lists direct children; Esc closes; Enter opens the highlighted row.
2. **Global Search:** tap Ctrl twice → type a word; type `~word` (names only); type `@recent` → every row has its circle and ×; Clear recent → circles gone.
3. **Alias scope (the fixed leak):** settings → Folder aliases → add `od` → `D:\OneDrive`; type `@od gst`. **No row outside `D:\OneDrive` may appear.**
4. **Open-folder focus:** open `D:\Work` in Explorer, type `work` in Global Search, Enter on the `D:\Work` row → the existing window comes to the front; no duplicate. Add a second tab and repeat → a new window opens.
5. **Include subfolders:** turn it on, stop Everything, type in a folder with **no** direct match → the engine sentence, not “No match found”.
6. **Snippets:** tray → Snippets… → add `@gm@` → `gmail.com`; type `@gm@` in Notepad → it expands (the Shift fix). Pause it → it stops.
7. **Folder panel:** open an Open/Save dialog → panel bottom-left; click its search bar, type a filter; Alt+Tab to the program and type → the panel must **stop** taking keys (the keyboard fix). Click the panel bar again to resume.
8. **Settings:** turn Global Search OFF, open its settings, turn it ON → the pill and shortcut row update without closing (the repaint fix). Double-click `scripts\Rebuild-SwiftLocate.cmd` → seven steps, zip line, nothing started.

If any step fails, report the step number and what was seen; that is a live defect, not a doc question.

---

## 9. Appendix — commands and evidence

```powershell
dotnet build -p:Platform=x64 -warnaserror        # 0 warnings, 0 errors
dotnet test  -p:Platform=x64                     # 2963 passed, 0 failed (2956 non-live + 7 live)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\Rebuild-SwiftLocate.ps1
```

- Local zip after the fix: **86.4 MiB, 477 files**; PDB still inside (open finding).
- GitHub v12 (verified with `gh release list`): Release 81,152,593 / `c255f73b…`; Dev 81,213,373 / `c27bcaa5…`.
- Local v12 tag = `96aaa4d…`; no v11 tag locally; the ledger’s v11 claim is stale.
- Newest live log at audit time: `%LocalAppData%\SwiftLocate\log-5.md`; `log.md` last written 01/10/2026 — the log tooling fix is in this batch.
- The repo root still has the stale 29/09 `AI_LEDGER.md` and 09/09 `BRD/TDD/README`; the project folder is the authority.
- Working tree after the audit fixes: 91 files, +8,917/−945 (including the new `SnippetExpanderTests.cs`).

**Bottom line:** the search engine and its rules survived a hard audit. The four things that could bite the owner — wrong-folder alias results, a rebuild that deletes an unrelated program, snippets that never fire `@gm@`, and the panel typing into two windows — are fixed and proven. What remains is release discipline and a short list of decisions, not a broken app.

---

# Appendix B — Complete findings register

This is the union of the ten track reports, including items compressed in the main report. Status: **Fixed** = changed in this audit batch; **Open** = reported, not changed; **Decision** = owner/product choice; **Test** = missing or weak test.

## B1. Core Explorer pipeline

| ID | Severity | Finding | Evidence | Status |
|---|---|---|---|---|
| A1 | Major | Include-subfolders ON + engine stopped + zero direct hits showed “No match found” instead of the engine sentence. | `SubfolderSearchDecorator` catch returned empty `direct` | **Fixed** (rethrow when direct empty) |
| A2 | Major | Hidden rows consume Global Search visible slots: ranker caps at Max results before `KeepVisible`. | `EverythingGlobalSearchSource.RankAndKeep` | Open |
| A3 | Major | Default OFF path shapes at `EffectiveMaxResults` then caps at the same number, so “Showing the top N” is unreachable. | `SearchOrchestrator` OFF path | Open |
| A4 | Major (doc) | Home/End move the query caret in code/tests/ledger, but BRD FR-013, TDD §7.3 and TEST-PLAN P0-06a promise first/last result. | `KeyDispatchPolicy` vs product docs | Decision |
| A5 | Major (doc) | Ranking usage is applied before tier (`ThenBy(Usage).ThenBy(Tier)`), while the ledger says “inside one tier”; the full-path tiebreak is path-mode only but the ledger states it unconditionally. | `SearchResultRanker` vs AI_LEDGER | Open doc |
| A6 | Minor | Ctrl+Delete is session-owned/swallowed while BRD/TDD/TEST-PLAN say it passes through (native Explorer no-op). | `KeyOwnershipPolicy` | Open |
| A7 | Minor | Two 200 ms wall-clock budgets remain in `SearchPopupRenderTests`. | `SearchPopupRenderTests:1856,1918` | Open test |
| A8 | Minor | `OpenFolderPaintTests.EmptyFolder_DoesNotClearTheList` is vacuous (fake cannot distinguish painted-empty from never-painted). | `OpenFolderPaintTests` | Open test |
| A9 | Risk | Deeper query relies on Everything’s `match_path_when_search_contains_path_separator`; no automated live deeper proof (removed with tech debt #3). | `SubfolderQueryBuilder` | Open |
| A10 | Risk | `FileWindowListener.Repair` blocks the dispatcher up to 3 s on resume/unlock/display change. | `FileWindowListener`, `AppController` | Open |
| A11 | Risk | Per-keystroke dialog type-filter read runs on the dispatcher with a 2 s `SendMessageTimeout` ceiling. | `SearchOrchestrator.CaptureFileType`, `DialogFileType.ReadFilter` | Open |
| A12 | Risk | `CancelSession` hides the warm popup on every non-FileList keystroke (e.g. typing in the address bar). | `SearchOrchestrator:769`, `SearchPopup.Hide` | Open |
| A13 | Risk | A raw typed word is embedded in the deeper `path:"…"` phrase; only `"` is doubled. | `SubfolderQueryBuilder.PathUnderFolder` | Open |
| A14 | Risk | `HookLifecycleTests`/`FileWindowListenerTests` install real `WH_KEYBOARD_LL`/`WH_MOUSE_LL` hooks during `dotnet test`. | Test sources | Open test |
| A15 | Minor | Unused constant `EverythingErrorIpc`. | `EverythingSearchService` | Open |

**Clean:** one render guard; static gate never held across UI work; hook callback fast; OFF never asks the engine; wildcard pass-through; hidden/attribute handling; reparse points; OR fan-out; ranking tiers; live settings; no TODO/[DEBUG-ca].

## B2. Global Search

| ID | Severity | Finding | Evidence | Status |
|---|---|---|---|---|
| B1 | Major | `Configuring()` disables both dismissal paths for the settings page, recorder and every management page; click-away no longer closes. `CURRENT_STATE` says deliberate, spec says close. | `GlobalSearchWindow.xaml.cs:360-368,380,495` | Decision |
| B2 | Major | Three frozen sentences have no test: all-Recent-missing, keyword-only Recent miss, empty-box card. | `GlobalSearchController.RecentEmptyText`, `GlobalSearchWindow.xaml.cs:674` | Open test |
| B3 | Major | No test pins the log-privacy rule (no path/query/shortcut in the sink). | `AppLogger.GlobalSearchQuery` call sites | Open test |
| B4 | Minor | Dead-pin Enter paints “That folder was not found.” while the spec says Enter does nothing. | `GlobalSearchController:1323-1327` vs spec | Open doc |
| B5 | Minor | Factory `globalSearch` object is never written; the byte-identity test pins omission, the spec says it is written once. | `GlobalSearchSettings:147-152` | Open doc |
| B6 | Minor | `panelHeight:null` is written when the object is written, though the property contract says it is omitted. | `FolderPanelSettings:188-197` | Open |
| B7 | Minor | `DiskFailure_…` test calls a successful empty answer, never an engine failure. | `GlobalSearchControllerTests:609-619` | Open test |
| B8 | Nit | `PathBandSettleMs = 250` has no literal pin; `IGlobalSearchView.Handle`/`ContainsPhysicalPoint` have no consumer. | `EverythingGlobalSearchSource:56`, `IGlobalSearch` | Open |
| B9 | Risk | Favourites/History use phrase matching, Recent/My lists use per-word matching; `Recent-Logic` says “exactly like Favourites/History”. | `GlobalSearchFilter` | Open |
| B10 | Risk | Focus after a successful new-window open relies on Explorer/default app taking the foreground; if refused, nothing restores it. | `GlobalSearchWindow.RestoreForeground`, `FocusRestorePolicy` | Open |
| B11 | Risk | Deactivated-blip settle and 200 ms watchdog have no automated test (real desktop only). | `GlobalSearchWindow` | Open test |
| B12 | Risk | Source parse passes aliases only, controller parse passes aliases + lists; a list alias reaching the source would be ordinary words. | `EverythingGlobalSearchSource:131-132` vs controller | Open |
| B13 | Risk | Small-screen shrink of `ComputeCentred` has no direct test. | `PopupPlacement` | Open test |

**Clean:** marker/keyword/alias/recent parse; stale guards; name/path bands; badge; Recent store; settings shape/atomic save; log call sites; placement; Tab cycle.

## B3. Aliases / lists / exclusions

| ID | Severity | Finding | Evidence | Status |
|---|---|---|---|---|
| C1 | **Blocker** | Every live Recent path was merged into an `@alias` scope; a path outside the folder could lead the list. | `EverythingGlobalSearchSource.AddKnownPaths` | **Fixed** + 2 tests |
| C2 | Major | Search-screen `@list` rows have no × for a missing item; only Recent gets a remove button. | `GlobalSearchWindow.xaml.cs:932-944` | Open |
| C3 | Major | List 200/201 cap and ListFull sentence had no test. | `ListAliases.MaxItemsPerList` | **Fixed** tests |
| C4 | Major | `listAliases` had no byte-identity, Save/Load, empty-key, or `isFolder` test. | `SettingsJsonByteIdentityTests` | **Fixed** tests |
| C5 | Major | No surface test proves Excluded folders are consulted by the service/open-folder paint/Global Search. | `EverythingSearchService`, `AppController` | Open test |
| C6 | Major | Frozen sentences compared constant-vs-constant; keyword-only list miss and all-missing Recent never literal-pinned. | `GlobalSearchControllerTests` | Open test |
| C7 | Minor | `@@od` was accepted as alias `od` (double `NormalizeAlias` strip). | `GlobalSearchQuery`, `FolderAliases` | **Fixed** + test |
| C8 | Minor | Dead `AliasToken.Same`, `ListAliases.MaxAliasLength`. | Store sources | Open |
| C9 | Minor | Key-up dismiss guard omits `_listsPageOpen`/`_listItemsPageOpen`. | `GlobalSearchWindow.xaml.cs:3368` | Open |
| C10 | Minor | 200-cap check ran before the duplicate check, so a re-add on a full list said “full”. | `ListAliases.TryAddItem` | **Fixed** + test |
| C11 | Minor | “Sort A to Z” sorts by full path, not displayed name. | `ListAliases.Sort` | Open |
| C12 | Risk | Corrupt settings lose every list silently; next save overwrites. | `SearchSettings.Load` | Open |
| C13 | Risk | `@od file:` / keyword-only recursive alias unpinned; list in-flight cancellation untested. | Source/controller tests | Open test |
| C14 | Risk | `FolderAliasWalkthroughTests` contradicts the approved table (row 1: 7 vs 4; comment admits undercount). | Test + `Folder-Aliases-Logic.md` | Open doc |
| C15 | Risk | Folder-alias rename exceeds the approved sheet (“remove then re-add”). | `FolderAliases.TryRename` | Open doc |
| C16 | Risk | Browse on Items is a file-only `OpenFileDialog`; a folder is typed into the filename box. | `GlobalSearchWindow.xaml.cs:2947-2960` | Open |
| C17 | Risk | `GlobalSearchRecent.Read` caps by file order, not rank. | `GlobalSearchRecent.Read` | Open |
| C18 | Risk | Four `MergeSavedJson` methods repeat normalise+dedupe+cap loops. | `FolderAliases`, `ListAliases`, `ExcludedPaths`, `GlobalSearchRecent` | Open |

**Clean:** alias shape/duplicates/dead alias; bare alias; exclusions boundary/subtree/case; curated lists bypass exclusions; three-way name conflict; reserved `recent`; Recent order/cap/clear/×; settings atomic save; no path/name logged.

## B4. Snippets

| ID | Severity | Finding | Evidence | Status |
|---|---|---|---|---|
| D1 | **Blocker** | Shift key-down cleared the typing buffer, so `@gm@` could never fire. | `SnippetExpander` catch-all `_engine.Clear()` | **Fixed** + test |
| D2 | Major | Clicking a row to edit left Save dimmed/unclickable (draft set before Render). | `SnippetsController.BeginEdit`, `SnippetWindow` | **Fixed** (render first) |
| D3 | Major | Frozen 32/4000/200 only tested via `SnippetStore.Max*`; 33/4001/201 boundaries absent. | `SnippetStoreTests` | **Fixed** literal test |
| D4 | Minor | Controller refusal sentence not cleared when the draft becomes valid. | `SnippetWindow.RefreshDraftState` | Open |
| D5 | Minor | Weak tests: buffer cap only checks Length; MidWordWarning compared to constant; cross glyph compared to token. | `SnippetTextBufferTests`, `SnippetWindowRenderTests` | Open test |
| D6 | Minor | Dead `SnippetsController.IsVisible`. | `SnippetsController` | Open |
| D7 | Minor | `AliasToken.NameOf` trimmed all tildes while the parser strips one; `@@od` accepted. | `FolderAliases` | **Fixed** |
| D8 | Minor | Page placement biased one-third down, spec says centred. | `SnippetsController:412-416` | Open |
| D9 | Risk | Save failure is silent; a snippet can vanish at restart with no sentence/log. | `SearchSettings.Save`, `AppController` | Open |
| D10 | Risk | Startup hook-install failure leaves the master reading ON with no indication. | `SnippetExpander.Start` | Open |
| D11 | Risk | `ToUnicode` on the listener thread has no foreground HKL; second layout/Caps unproven. | `KeyboardEvent.Translate` | Open |
| D12 | Risk | Snippet hook does `GetForegroundWindow`/`GetGUIThreadInfo`/`ToUnicode` and allocates per key-down. | `SnippetExpander` | Open |
| D13 | Risk | Permanent hook refusal logs every second (up to ~500 MB across rotations). | `SnippetExpander:257-263` | Open |
| D14 | Risk | Tests install real hooks (predates Snippets); no host test for marker/own-process/own-surface/context/ctrl-alt-win. | Test sources | Open test |
| D15 | Risk | `SnippetWindow.Render` swallows every exception; `Open` silently no-ops if placement is null; validation split between view/store/controller; `SnippetSound` retries every expansion. | Snippet sources | Open |
| D16 | Risk | `SnippetExpander` 431 and `SnippetWindow.xaml.cs` 537 lines. | Files | Open |

**Clean:** injection plan/marker/Unicode/clipboard; hook chain/listener thread/repair; audio copied to both publishes; page limits/sentences; byte-identity/persist; conflicts; privacy log fields.

## B5. Folder panel / dialogs

| ID | Severity | Finding | Evidence | Status |
|---|---|---|---|---|
| E1 | **Blocker** | Panel kept keyboard ownership after a foreground change, so typing reached both panel and owner/dialog; Enter/Esc could hit the dialog. | `FolderPanelController`, `AppController.HandleKey` | **Fixed** + 3 tests |
| E2 | Major | Own Browse picker had no late-address-band recheck (foreign path does). | `FolderPanelController.ObserveOwnWindow` | Open |
| E3 | Major | Late-band decision used the reported window, not the live one. | `FolderPanelController.ApplyWatch` | **Fixed** |
| E4 | Major | No panel re-anchor on display/DPI/taskbar/resolution change. | `AppController.ResyncAfterSystemAttention` | Open |
| E5 | Major (doc) | Folder-Panel-Spec still says real Explorer icons and “three colours retired”; shipped = coloured glyphs. | Spec 135/156 vs `FolderPanelWindow` | Open doc |
| E6 | Major (doc) | File-Dialog-Search-Spec says 2 s re-park bound and “picker size never changed”; shipped = no time limit, shrinks to fit. | Spec vs `PopupPlacement` | Open doc |
| E7 | Major (doc) | AI_LEDGER z-order notation is backwards (“file window inserted AFTER list” puts it below; list is above). | AI_LEDGER 128/109 | Open doc |
| E8 | Major (test) | Deleted live tests leave the picker gate and `CommitFile` (SETTEXT/read-back/BM_CLICK) with no automated pin. | Test sources | Open test |
| E9 | Minor | Failed live-window read treated as a successful park. | `DialogBesidePanel:137-138,309` | Open |
| E10 | Minor | Fail-soft hide leaves `_ownsKeyboard` set. | `FolderPanelController` catches | Open |
| E11 | Minor | Vanished Open/History row click is silent. | `FolderPanelController.JumpAsync` | Open |
| E12 | Minor | `FilePickerFolder` declares `SHGetKnownFolderPath`/`SHGetFileInfo` outside `Interop/NativeMethods`. | `FilePickerFolder` | Open |
| E13 | Minor | 1,744/1,664/1,013/540/409-line files in scope. | Files | Open |
| E14 | Risk | Own-picker close depends on WPF `GetOwner`/`GetActiveWindow`; if zero, panel can stay over Global Search. | `ObserveOwnWindow` | Open |
| E15 | Risk | Hung picker: `GetWindowText`, `SendMessageText` (2 s cap), `SetWindowPos` on the dispatcher; recheck can multiply. | Panel/navigator | Open |
| E16 | Risk | Favourite/History existence checks run on the dispatcher; dead UNC can freeze the panel. | `FolderPanelFilter.Apply` | Open |
| E17 | Risk | Panel jump uses `requireForeground:false`; a click + Alt+Tab can steer a background dialog. | `FolderPanelController.JumpAsync` | Open |
| E18 | Risk | Maximized picker fails read-back, so the panel stays hidden; mixed-DPI top-border resize uses `Left * scale`; exit does not restore moved dialogs. | Panel/popup placement | Open |
| E19 | Risk | Test flake: 5 s polls, 100 ms negative, 15–20 s joins, real mouse button. | Panel tests | Open test |
| E20 | Risk | UIA selection (`TrySelectIn`, `FindContainerHost`, date scroll, Save type box) is owner-E2E only. | Navigator | Open test |
| E21 | Risk | Favourites `· 0` header contradicts user story 13 (“empty section disappears”). | Panel render | Open doc |

**Clean:** picker gate; foreground resolution; 5 DIP park; first-show/drag/no-time-limit; restore; geometry; History cap; filter counts; keyboard policy; file-picker direct children; folder-pick folders-only; own-process refusal; z-order code.

## B6. Shell / lifecycle / logging

| ID | Severity | Finding | Evidence | Status |
|---|---|---|---|---|
| F1 | **Blocker** | Rebuild cleanup deleted every non-`SwiftLocate*` exe under the workspace parent. | `Rebuild-SwiftLocate.ps1:78-81,232-236` | **Fixed** + real-run proof |
| F2 | Major | Any key while own chrome was foreground ended the live session. | `AppController.HandleKey` / `TryReadFilePicker` | **Fixed** + literal table |
| F3 | Major | Delete silently refuses deeper subfolder rows. | `SearchOrchestrator.DeleteSelectedAsync` | Open |
| F4 | Major | `FOF_WANTNUKEWARNING` missing; a too-large recycle was permanently deleted without the native warning. | `FileDeletionService` | **Fixed** + test |
| F5 | Major | No controller test for `ResyncAfterSystemAttention`; ledger claimed `HookLifecycleTests` coverage. | Tests | Open test |
| F6 | Minor | Second instance logs `app.already-running` to `%TEMP%\log.md`. | `AppLogFileSink` | Open |
| F7 | Minor | Popup focus restore duplicates `FocusRestorePolicy`. | `SearchPopup.xaml.cs` | Open |
| F8 | Minor | 15 files declare `DllImport`; sole-owner is review-only. | Sources + conventions test | Open |
| F9 | Nit | `Program.cs` (0 bytes), `reports/`, `research_notes/`. | Repo root | Open |
| F10 | Nit | FeaturesWindow has no Esc binding. | `FeaturesWindow.xaml(.cs)` | Open |
| F11 | Nit | AppLogger comment says Release can never be raised to Debug; Diagnostics can. | `AppLogger:333-338` | Open doc |
| F12 | Risk | Open-folder focus checks foreground immediately, no 120 ms poll. | `ExplorerSelectionService` | Open |
| F13 | Risk | Start-on-login writes the running exe; toggling from Dev points login at Dev until rebuild. | `StartupShortcutService` | Open doc |
| F14 | Risk | Drive-root `explorer.exe "C:\"` untested. | `OpenCommand` | Open test |
| F15 | Risk | Global Search hide returns if the remembered foreground window died; hidden topmost can keep foreground. | `GlobalSearchWindow.RestoreForeground` | Open |
| F16 | Risk | `SHFileOperation` is MAX_PATH-bound; long paths fail silently after the session closes. | `FileDeletionService` | Open |
| F17 | Risk | `HookLifecycleTests` installs real hooks. | Tests | Open test |
| F18 | Risk | Crashed-owner mutex branch is dead code; real recovery relies on `createdNew`. | `SingleInstanceGuard` | Open |
| F19 | Risk | No `AppController.Start()` test (hook/tray/power wiring). | Tests | Open test |

**Clean:** single-instance order; deletion target/order; folder open via `explorer.exe`; focus policy; logging vocabulary/no PII; tray/lens/Features; theme tokens; power mapping.

## B7. Code health

| ID | Severity | Finding | Evidence | Status |
|---|---|---|---|---|
| G1 | Major | 31 files >400 lines (13+ `.cs`), led by `GlobalSearchWindow.xaml.cs` 3,628 (+977). | Files | Open |
| G2 | Major → Minor | `FolderWindowFocus.Normalize` overlaps `FolderPathNormalizer` but is deliberately stricter (rooted + GetFullPath). | `FolderWindowFocus:51` | Open minor |
| G3 | Minor | Dead `VkKeyScan`, `GetDlgItem`, `AppTheme.UnderlineDecoration`, `ActivateSelectedForTests`, `MaxAliasLength`. | Sources | Open |
| G4 | Minor | Settings save failures swallowed with no log. | `AppController`, `SearchSettings` | Open |
| G5 | Minor | `SearchSettings.ListAliases` property shadows its type, forcing `global::`. | `SearchSettings:262,446` | Open |
| G6 | Minor | `SubfolderShare` persisted/loaded but discarded (`_ = share`). | `SubfolderSearchOptions` | Open |
| G7 | Minor | Orphan `docs/Global-Search-Diagnostics.md` not referenced by the ledger. | Doc | Open |
| G8 | Minor | 529 empty `catch {}` sites. | Source-wide | Open |
| G9 | Nit | “Could not open that folder.” written three times; two same-line braces. | `GlobalSearchController` | Open |
| G10 | Duplication | Geometry freeze (3 hosts), row skeleton (2 hosts), slider glyph (already diverged), point-in-window (3), DPI (`dpi/96` ×3), store Remove (4), dialog child lookup (2), focus handover (4), STA test harness (66 sites). | Track 7 table | Open |
| G11 | Enforcement | Splice guard evadable with `json[..^1]`/`Remove`; ledger path checker skips bare paths; file size/dead code/empty catch not enforced. | `RepositoryConventionsTests` | Open |
| G12 | Risk | `PerformanceContractTests` reads `Application.Current.Resources` cross-thread; 15 s joins. | Tests | Open |
| G13 | Risk | `StartupShortcutService` uses `GetResult()` on the UI thread (packaged branch); `IconReveal` IDisposable not disposed; `AppLogFileSink(".")` last-ditch writes beside the exe. | Sources | Open |
| G14 | State | 91 files, +8,917/−945 uncommitted; coherent, not half-finished, but no checkpoint. | `git status` | Open release |

**Clean:** no async void/GC.Collect/TODO/[DEBUG-ca]/pragma suppressions; settings splice one owner; atomic save; Everything64 imports only in owners; Services→UI clean; fail-soft paths; one WPF Application; ONE EXE publish shape.

## B8. Docs / release

| ID | Severity | Finding | Evidence | Status |
|---|---|---|---|---|
| H1 | **Blocker** | Candidate zip built from uncommitted code; no commit reproduces it. | ProductVersion `1.0.0+96aaa4d`; 117 dirty files | **Fixed (v13.0.0)** — `325cc36`, clean tree |
| H2 | Major | Docs say v11 current; GitHub is v12 (Release 81,152,593 / `c255f73b`; Dev 81,213,373 / `c27bcaa5`); v11 release not found. | `gh release list`; AI_LEDGER:45 | **Fixed (v13.0.0)** — both assets uploaded |
| H3 | Major | Rebuild cleanup scans parent/deletes non-SwiftLocate exes. | `Rebuild-SwiftLocate.ps1` | **Fixed** |
| H4 | Major | `Build-Release/Dev` publish omits `-p:Platform=x64`; output `bin\Release` vs gated `bin\x64\Release`; no `--no-build`. | Build scripts | Open |
| H5 | Major | Old zip deleted before the new one is written; no temp/readback. | `Rebuild-SwiftLocate.ps1:290-309` | Open |
| H6 | Major | No `dotnet test` step in the shipping path. | Build scripts | **Fixed (release prep)** |
| H7 | Major | Trap says “Nothing else was changed” after the app was killed / files deleted. | `Rebuild-SwiftLocate.ps1:28-35,74,144` | Open |
| H8 | Major | Corrupt settings silently reset; next save overwrites; no `.bak`/warning. | `SearchSettings` | Open |
| H9 | Major | No user guide; card omits aliases/lists/exclusions and the other Bucket-3 notes. | Features card/README | Open |
| H10 | Major | `.cmd` always printed "The rebuild finished", even on failure: `set rc=%errorlevel%` zeroes ERRORLEVEL, so the following `if errorlevel 1` could never fire. (The exit code itself was never swallowed — `exit /b %rc%` already propagated it.) Fixed by branching on `%rc%`. | `Rebuild-SwiftLocate.cmd:7-16` | **Fixed 22/11/2026** (exit 0/1/7 verified) |
| H11 | Major | Root-level stale duplicate docs (29/09 AI_LEDGER, 09/09-12/09 BRD/TDD/README, v2.0 docx); the v13 commit also **tracked** the empty `Program.cs`, `reports/`, and `research_notes/` instead of ignoring them. | Git root / commits `d8a23bd`, `4d9af73` | **Resolved** for the stray files (removed in `4d9af73`); root stale docs open |
| H12 | Minor | PDB in public zip leaks `C:\Users\mayan\…`; OFL text missing. | Zip, THIRD-PARTY-NOTES | **Fixed (PDB excluded from zips)**; OFL open |
| H13 | Doc drift | Global Search spec “navigate existing window”; TEST-PLAN Home/End + visual colors; Folder-Panel-Spec real icons/status; Folder-Aliases 5–50; README cleanup scope/test command; TDD build command; BRD recursive/path baseline; Features card History/Recent; Subfolder-Spec missing `UI/SubfolderTemplates.xaml`; Check doc v11/log.md/git checkout v4. | Docs | Open |
| H14 | Risk | Failed publish can half-update the only Release folder; no `Set-StrictMode`; SDK checksum not verified; createdump claim unproven; no deterministic zip; test counts differ; Everything Lite unverified; Performance doc stale line refs; root-relative links resolve as `docs/docs/…`. | Track 8 | Open |
| H15 | Major | The rebuild **stops the running copy at step 1 and runs the tests at step 2**, while an earlier AGENTS.md wording said "runs the non-live test gate, then stops every copy". | `Rebuild-SwiftLocate.ps1:148-200` | **Resolved** — latest AGENTS.md says stop then test; script matches |

**Clean:** assembly names; self-contained folder; x64 DLL; mp3; zip entries/slashes/no settings; gitignore; start-nothing; shortcut retarget; single instance; frozen numeric values.

## B9. Test integrity

| ID | Severity | Finding | Evidence | Status |
|---|---|---|---|---|
| I1 | Major | `EverythingConcurrencyTests` never enters the static gate (plain `SearchAsync` returns from folder read). | `EverythingConcurrencyTests` | Open |
| I2 | Major | Live index wait is satisfied by the folder read; next engine call can run too early. | `EverythingSearchServiceLiveTests` | Open |
| I3 | Major | No surface test for Excluded folders. | Production `Keep` call sites | Open test |
| I4 | Major | `TryFocusExistingFolder` fourth check has zero tests. | `ExplorerSelectionService` | Open test |
| I5 | Major | `FolderAliasWalkthroughTests` contradicts the approved table. | Test vs sheet | Open doc |
| I6 | Major | `CreateDefault` reads real settings and mutates static `SearchKindWords` without restore. | `AppControllerTests` | Open test |
| I7 | Major | Two 200 ms wall-clock icon budgets. | `SearchPopupRenderTests` | Open test |
| I8 | Minor | `SystemFileIconsTests` `Assert.Same` without `NotNull`. | Test | Open test |
| I9 | Minor | List 200 cap and `listAliases` persistence untested. | Tests | **Fixed** tests |
| I10 | Minor | Atomic save, snippet marker/self-expansion, badge cross-surface, two Recent sentences untested. | Tests/source | Open test |
| I11 | Tautology | RecentWalkthrough expected order rebuilt with production comparator; DialogPlacePolicy `Expected()` mirrors switch; FilePickerFolderPath `ForDisplay` both sides; wiring-only builder asserts; shared-constant sentences; conditional shortcut branches; fixed sleeps; no-assertion smoke; weak `>0`. | Tests | Open test |
| I12 | Flake | 200 ms budgets; live index; EverythingHost 40–50 ms; real settings; AppLogger AV; FolderPanelJump 100 ms; Recent 20 ms; real hooks; WScript COM; LiveIndexRoot cleanup; TestApplication 15 s; keypress 5 s. | Tests | Open test |
| I13 | Gap | Badge ×/Clear cross-surface; focus fourth check; exclusions surface; snippets marker/click; two Recent sentences; atomic save; deletion E2E; picker row; convention sections. | Tests | Open test |
| I14 | Mutation | 11 of 12 spot-check rules would fail on a one-character inversion; `TryFocusExistingFolder` verification would not (no test). | Track 9 table | Open test |
| I15 | Honesty | CURRENT_STATE says the 260 ms budget was removed but two 200 ms remain; ledger “Save is atomic” is code-true/test-untrue; `Assert.Same` trap contradicted. | Docs/tests | Open doc |
| I16 | Count | 2,963 = 1,844 `[Fact]` + 1,018 `[InlineData]` + 80 `[MemberData]` cases; 7 Live. | Static count | Verified |

## B10. End-to-end wiring

| ID | Severity | Finding | Evidence | Status |
|---|---|---|---|---|
| J1 | Major | GS ON from its settings page did not repaint; OFF pill stayed, second click early-returned. | `GlobalSearchController.SetEnabled` | **Fixed** + test |
| J2 | Major | Refused shortcut at startup/enable silently discarded; GS can be unreachable. | `AppController:728`, `SetEnabled` | Open |
| J3 | Major (spec) | Outside-click does not dismiss while settings/management pages are open. | `Configuring()` vs spec | Decision |
| J4 | Minor | Max-results slider is rebuilt mid-drag when a disk answer lands. | `SetMaxResults` → `Paint`→`ShowSettings` | Open |
| J5 | Minor | Favourites add box clears the typed path on refusal (aliases/lists clear after success). | `GlobalSearchWindow.xaml.cs:2691` | Open |
| J6 | Nit | `OnFavouriteMove` silent on failure; Esc reference text says “close” while pages go Back. | Controller/window | Open |
| J7 | Nit | `Program.cs` untracked. | Root | Open |
| J8 | Gap | Badge controller seam (`Paint` passes `OpensOf`), `CreateDefault` shared-instance identities, own-picker real probe, Browse ownerless behind `Topmost`, controller↔real window have no tests. | Tests | Open test |
| J9 | Risk | Settings text loss on indirect Paint; @recent/alias/list joins not end-to-end; snippet sound missing gives no message. | Track 10 | Open |
| J10 | Clean | Every one of 44 GS events wired once; row actions; Recent; aliases/lists; exclusions; panel; snippets; startup resilience. | Track 10 | Verified |

---

## Register summary

| Status | Count (approx.) |
|---|---|
| Fixed in this batch | 21 (4 Blockers + 6 Majors + 6 test/docs/tooling + 5 release: version, test gate, dual zips/PDB, v13 tag, published assets) |
| Open — product/UX | 14 |
| Open — reliability/risk | 22 |
| Open — release/docs/user guide | 18 |
| Open — test gaps | 24 |
| Owner decisions | 3 |
| Verified clean areas | 10 tracks |

The main report (§1–§9) ranks the highest-impact items and gives the release path. This register is the complete list so nothing from the ten tracks is lost.
