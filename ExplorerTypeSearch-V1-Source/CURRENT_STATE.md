# CURRENT_STATE

**Updated:** 2026-11-26
**LANE:** feature
**LOGIC_SHEET:** docs/Search-Commands-Logic.md
**Status:** **Search commands approved 19/11/2026** (five typed words open an existing page in Global Search), build in this lane. The UI redesign is built, published and waiting for your screen check (see the 2026-11-18 entry). The Global Search Step 1 phased-loading check from 2026-11-17 is still open, and the redesign changed appearance only, not its rules. The list-colour/folder-alias work, list aliases and run-count badge remain built and awaiting a screen check. Nothing is pushed.

**Next planned step:** build and check the search commands (sheet: `docs/Search-Commands-Logic.md`). **Global Search Step 2 — the reuse cache — is NOT started** and must not start until the Step 1 check passes; it needs its own Logic Sheet with its own exactness gates.

## 2026-11-26 — v13.2.0 release (shipped)

**Status:** shipped. Commit `ea8943d6d98c8ac7c1ce94e8723ed10801b28465`, tag `v13.2.0` pushed to origin. The owner's previous `v13.1.0` zips were built at 12:10 from `e29c0f8`, before HEAD `7f6d7de` (12:21), so the version was incremented to 13.2.0 (FileVersion 13.2.0.0), committed, then rebuilt through `scripts\Rebuild-SwiftLocate.ps1` from the clean tree so the binaries and zip names carry the new version. Non-live gate **3251 passed, 0 failed**; both publishes rebuilt, Start-on-login retargeted, both v13.2.0 zips written, the Release program started at the end. GitHub: the `v13.1.0` release page and tag were deleted; `v13.2.0` is now the only release page and the only tag, with both assets uploaded.

| Artifact | Bytes | SHA256 |
|---|---|---|
| `SwiftLocate_Release.exe` | 176,128 | `58f4afc90ffd60c44818413450e57ca08fd97d924dc38195ae728e0dc1bca851` |
| `SwiftLocate_Dev.exe` | 176,128 | `aa6b40b3d90ec7d2714c22ca2fbbbf98bd922c4cf536d394826d3c04b6dcd04a` |
| `SwiftLocate-Release-v13.2.0-win-x64.zip` (479 entries) | 90,740,016 | `08304ce83b67dd5a52cdefbc05f03cf3c277bac4e3156ab2de1315fef5b6e077` |
| `SwiftLocate-Dev-v13.2.0-win-x64.zip` (479 entries) | 90,786,975 | `713fc344fd150bad6f9e78037c770653c2cf4938bd30ee973c04897522c47323` |

Both exes: `ProductVersion 13.2.0+ea8943d6d98c8ac7c1ce94e8723ed10801b28465`, `FileVersion 13.2.0.0`. Both publish folders hold 480 files. GitHub's recorded asset digests match these SHA256 values byte-for-byte. Release page: https://github.com/ms-2525/SwiftLocate/releases/tag/v13.2.0. The `v13.2.0` tag was moved forward to the notes-only save that records this release, so the tag and `origin/main` point at the same save; the program files are unchanged from the build commit `ea8943d`.

## 2026-11-22 — Rebuild `.cmd` printed the wrong verdict (bug fix, verified)

The owner asked whether `scripts\Rebuild-SwiftLocate.cmd` is correct. It was not: `set rc=%errorlevel%` resets `ERRORLEVEL` to 0, so the following `if errorlevel 1` never saw a failure and the window always said *"The rebuild finished"*, even after `Rebuild-SwiftLocate.ps1` exited 1 (audit item H10, previously mis-diagnosed as "swallows the exit code" — the code itself was already propagated by `exit /b %rc%`).

- The branch now reads `if not "%rc%"=="0"`, so a failure prints *"The rebuild did not finish. The red line above says why."*
- Proven empirically against the real file, not by reading it: a stub `.ps1` beside a copy of the `.cmd` exited 0, 1 and 7 — the branch printed finished / did-not-finish / did-not-finish and `%errorlevel%` came back 0 / 1 / 7 through `pause` and `exit /b`. A path containing spaces (`Search Windows Explorer`) and the `pause` step were both checked. File stayed ASCII, CRLF, no BOM.
- Docs: H10 marked Fixed in `docs/Milestone-Audit-2026-11-17.md`. No app code and no build logic changed.

## 2026-11-19 — Type a word to open a page (built, waiting for your check)

The owner approved `docs/Search-Commands-Logic.md` on 19/11/2026. Built to the frozen rules: typing one of five words as the whole Global Search box paints a `Commands` row above everything and Enter/click opens that existing page.

**What you will see:**
- Type `snippets`, `mylists`, `myaliases`, `favourites` or `excluded` on its own (capitals and surrounding spaces ignored): one neutral row with a small gear at the top, highlighted first, with one line saying what the page is for; your normal files and folders still paint below it, so a real folder of the same name is still one Down away.
- Enter or a click opens My lists / Folder aliases / Favourites / Excluded folders inside Global Search, exactly as that page's Manage… button does. **snippets** closes Global Search first and then opens the Snippets window, so the two dark windows never stack.
- Back returns to the search list with the word still in the box (a Manage…-opened page still returns to settings). Esc keeps its meaning.
- The row is counted in the `N matches` line, so `excluded` with no disk hit shows the row and no “No files or folders match” card. It is not a search hit: no Favourites/History/Recent entry, no run-count circle, no action menu.
- `snip`, `snippets gst`, `snippets~`, `folder:snippets` and `@snippets` stay ordinary searches. Nothing is reserved: `@snippets` is still a normal alias word and a snippet trigger of the same word still expands in other apps.
- Global Search settings has a read-only **Type a word to open a page** reference listing the five words.

**Where it lives:** `Services/SearchCommands.cs` is the whole rule (`Match` + the five entries); `GlobalSearchController.OnCommandRequested` opens the pages through their existing open methods and `_commandPage` makes Back return to the list; `Paint` prepends the section and its row (so selection, Up/Down, the count and the empty card need no special case); `UI/GlobalSearchWindow` paints the gear row (`FileIconView.CreateStrokeGlyphSlot`), routes Enter/click to `CommandRequested`, hides the action menu on it, and draws the settings reference; `AppController` wires `OpenSnippets` after the Snippets controller exists. `GlobalSearchRow.Detail` is the one new row field (a sentence instead of the path line).

**Proof:** 20 new non-live test cases — `SearchCommandsTests` (25 cases: the five words, capitals/spaces, and every non-match from Section 6), `GlobalSearchControllerTests` (row above the search, the disk query still sent, a real folder still listed below, no row for a part/second word/`~`/`@`, each of the four pages opens, Back returns to the list while a Manage…-opened page still returns to settings, Snippets closes the window with the focus hand-back suppressed), `GlobalSearchWindowRenderTests` (title + one line + gear outline, Enter and click both ask for the page and never open a path, no right-click menu, counted as one row so the no-match card stays away, the settings reference lists all five). **Two mutations** run red and restored: dropping the command match failed four controller tests; making Back always return to settings failed the Back test while the Manage… test stayed green. Gate: `dotnet build -p:Platform=x64 -warnaserror` 0 warnings; `dotnet test -p:Platform=x64 --filter Category!=Live` → **3193 passed, 0 failed**. A third mutation (the 20/11 blank-line cause: set the sentence, then attach the brush) fails the command-row render test.

**Docs:** Logic Sheet marked APPROVED 19/11/2026; `AI_LEDGER.md` (Global Search bullet + one-home row), `docs/Global-Search-Spec.md`, `docs/GLOSSARY.md` (command word, command row), `docs/USER_GUIDE.md`, the Features card sentence, `CURRENT_STATE.md`.

### Owner click-through

1. The Release program is already running (started 20/11 01:37 from `src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Release.exe`). Tap `Ctrl` twice and type `mylists`. Expected: one `Commands` row at the top with a gear and “Add, rename or remove saved lists and their items”, already highlighted; anything else matching on disk sits below it. Enter opens My lists inside the window; Back returns to the list with `mylists` still in the box.
2. Type `snippets` and press Enter. Expected: Global Search closes and the Snippets window opens (add / edit / pause / delete). Esc closes it.
3. Type `snip`. Expected: no `Commands` row, ordinary search. Type `favourites` with a folder of that name on disk: the command row first, the folder below; Down then Enter opens the folder.
4. Open the gear and scroll to **TYPE A WORD TO OPEN A PAGE**: all five words listed with what each opens.

**Not done / limits:**
- **Published 20/11/2026 01:36** (both Release and Dev, zips rewritten) and the Release program was started for the screen check. The publish therefore also carries the other agent's in-flight Snippets-window sizing change that was uncommitted in the same tree.
- **Your 20/11 screenshot (blank line under the word):** the row was handing its description to the second line as plain text, then attaching the row's colour, which clears the drawn text — the value was still there, so the old test read it and stayed green while the screen showed nothing. The line is now set the same way as every other row's second line, and the render test reads the drawn text instead of the stored one (it fails on the old code). Checked on the running window (double-Ctrl, typed `snippets`): the row now reads **Snippets** / *Add, edit, pause or delete saved snippets*.
- A screen reader now hears that same sentence instead of the typed word for the second line (one line in `GlobalSearchWindow.xaml.cs`). It is in the source but **not published yet**: another agent's in-flight placement change currently stops the build (`SnippetWindow.xaml.cs` calls `BuildConfirmButton`/`ArmDelete`, which are gone), so the next publish waits for that to land.
- The five words are fixed in code; changing one needs a new build (rule 4 of the sheet).
- The Settings reference is read-only; there is no command editor.

## 2026-11-18 — UI redesign: one design system (built, published, waiting for your check)

The approved `docs/UI-Redesign-Plan.md` and its ten tickets are implemented. Every visual value now lives in one place and is enforced by tests, not memory. No business rule, setting, screen, column or window size changed.

**What you see:**
- Every window shares one flat graphite panel with a fine edge and a soft shadow that falls inside the existing window size.
- The app keeps its previous monospaced font (bundled JetBrains Mono) everywhere: names, paths, buttons, chips, badges and counts. The owner compared it with a reading font on 18/11 and kept the mono one; Inter was removed. Result and folder paths are upright, not italic.
- Headers that sit flush against the panel edge (Global Search's search bar, Snippets' header) round their top corners. They previously painted square over the panel's rounded top edge, so those two windows looked rounded at the bottom and square at the top.
- The Global Search shortcut strip now uses the same vector key caps as the Explorer popup: chevron arrows, and Enter/Esc built as filled letter outlines by `UI/KeyCapLabel.cs`. Previously those caps were 9px text glyphs, so the Enter symbol blurred and sat off-centre. The word labels use the shared 11px hint style.
- Global Search **settings** shows the live item count beside the `Excluded folders`, `Folder aliases` and `My lists` section titles, in each section's colour. The tiles below no longer repeat the section name; they keep the explanation and the Manage button.
- Four corner sizes only: 4 (chips) / 6 (controls) / 9 (rows, fields) / 12 (panels).
- A chosen row is a soft white wash with a thin 2px bar on its left, not a grey block. Hover fades in 120ms; a chosen row never takes the hover tint.
- Six type badges (Excel, Word, PowerPoint, PDF, folder, neutral). Every other file kind uses the neutral chip; the eleven long-tail colours are gone.
- Windows fade and rise 10px as they open; the first twelve results settle in order; loading rows are placeholders shaped exactly like real result rows. Menus pop slightly.
- Empty states are one muted line with no bordered card.
- Windows **Settings → Accessibility → Visual effects → Animation effects** off makes everything appear already in place, with nothing lost.

**Proof:** `dotnet build -p:Platform=x64 -warnaserror` 0 warnings; `dotnet test -p:Platform=x64 --filter Category!=Live` → **3129 passed, 0 failed, twice in a row**; `scripts\Rebuild-SwiftLocate.ps1` ran its own gate, published Release + Dev, retargeted Start-on-login, removed 15 stale build files, wrote both v13.0.0 zips and started nothing.

`UiDesignConventionTests` scans all of `UI/**` with an **empty allow-list**: any hex colour, numeric radius, numeric font size, `FromMilliseconds(<n>)` or `DropShadowEffect` outside its owner fails with the file and the token to use. `DesignSystemDocTests` proves `docs/DESIGN-SYSTEM.md` §2 and `Tokens.xaml` agree in both directions. The final sweep migrated **135** hand-coded values. `TestApplication.Ensure` was fixed to wait for the shared WPF host's resources instead of returning on a non-null `Application.Current` (intermittent empty-dictionary failures). `GlobalSearchControllerTests.QuietWaitGate.Release` now waits for the slot to exist before releasing it: a release issued straight after `Type()` could beat the async send's registration and throw, which is the flake that fired once in the first run today and is now proven stable over three isolated runs plus two full green runs.

**Where it lives:** `src/ExplorerTypeSearch/UI/Design/{Tokens,Base,Controls,Surfaces}.xaml` (values, implicit styles, controls, surfaces) merged by `App.xaml` in that order; `UI/Motion.cs` (time), `UI/PanelDepth.cs` (shadow, sheen, inset), `UI/RowChrome.cs` (wash, bar, hover), `UI/SkeletonRow.cs` (loading row). The written contract is `docs/DESIGN-SYSTEM.md`; the owner rows are in `AI_LEDGER.md` §4.

### Owner click-through

1. Start `src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Release.exe`.
2. Open any folder in Explorer and type `vsr`. Expected: the panel fades in, names and paths are upright in the app's usual monospaced font, the chosen row is a soft band with a thin bar on its left, and the query line is larger (19px).
3. Type `pdf`. Expected: a red-tinted PDF badge. Type a kind with no badge pair (for example `.log`) and the chip is neutral grey, not coloured.
4. Tap `Ctrl` twice and type `vsr papa office`. Expected: the Global Search window fades and rises, all four of its corners are rounded, its first rows settle in order; right-click a row and the menu pops. It is still 1352×858 at the same place on screen.
5. In an Open/Save dialog, open the folder panel. Expected: the same look; the selected row is tinted **only while the panel holds the keyboard**. Click back into the file list and the tint releases.
6. Open the gear in Global Search. Expected: `EXCLUDED FOLDERS · n`, `FOLDER ALIASES · n` and `MY LISTS · n` show the live counts in each section's colour, and the tiles below explain the feature without repeating the name. Add or remove one item and reopen the gear; the count follows.
7. Open Snippets, and the Features/notes card from the lens menu. Expected: the same panel edge and shadow, and empty lists show one muted line with no box around it.
8. Optional: turn Windows animation effects off, then reopen. Expected: no fade or rise; everything is already in place.

### Not done / limits

- The five button variants exist and are tested, but Global Search's settings/management actions and the Snippets/Features buttons are still hand-built `Border`s. Rewiring them is the riskiest refactor in the plan and needs its own change plus a UI-automation pass.
- `TypeBadge.cs` was deliberately **not** created: the six pairs are tokens plus the popup template's triggers, so a C# mapping class would be dead code.
- Ticket 01's "pixel-identical" claim is structural, not a screenshot diff: every token kept its exact key and value, `App.xaml` became a merge list, and all render suites stayed green. Ticket 09's screenshot item cannot be true by definition — the sweep moves near-misses onto the agreed scale (9→10, 10.5→11, 12.5→12, 15→14; radius 7→6) — so some small text and corners differ by a fraction from the pre-sweep build. That is the approved scale, not drift.
- Motion beyond the reduced-motion branches and the shared helpers is not exercised by the non-live suite; the composed look is the screen check above.
- Release version stays **13.0.0**: this is a visual change, not a new feature set. If you want a 14.0.0 release, say so — it is a one-line version change plus a rebuild.
- Global Search Step 2 (reuse cache) is still **not started**.

## 2026-11-17 — live freeze after the Step 1 check (fixed; published)

The owner's 22:01 test is in `log-5.md`: the full list took 0.8–1.06 s from the last key (0.65–0.91 s of search plus the 150 ms quiet wait), and five keys queued **up to 848 ms** when the window reopened. The log under-reported the felt time because the query clock started after the quiet wait and the key-queue wait was a separate line.

**Fixed:** result-row icons now resolve on one shared **STA icon worker** (`SystemFileIcons.Request`) and are applied on the dispatcher only while the row is still on screen — a slow cloud/network `SHGetFileInfo` can no longer freeze typing. Both the Global Search list and the Explorer popup use it; only the folder panel and short management-page lists still resolve inline. The query clock now starts at the last key, and `globalsearch.open` / `.shown` / `.focus` / `.icon` make the window open and the shell lookups visible. Gate: **3018 passed, 0 failed**; both publishes rebuilt and the Release exe restarted.

**Still true:** the complete answer has a floor of 150 ms quiet wait + 250 ms path settle + 0.33–0.61 s Everything path scan. The name rows appear at ~0.2 s. Cutting that floor means changing the owner's 150 ms or the safety pause, or building the Step 2 cache — each needs the owner's decision.

**Second live test (23:00):** opening took 607 ms (`showMs=494`), the first result 745 ms, and two keys still queued **1336 / 1155 ms** after the final paint. The shell icon lookups took 524 and 1171 ms but ran on the worker — the freeze was the worker's results being applied **one dispatcher action per icon**, so 85 rows caused 85 layout passes. Fixed by queueing finished icons and applying them in one 20 ms tick (`GlobalSearchWindow.DrainReadyIcons`). The full-list answer also showed `nameMs=380` + `partialMs=197` for a 200-name row band; the hidden-attribute check on 85 shortlist rows is the 197 ms part.

**23:15 — no results:** not the app. Everything's UI window had vanished while its process and service stayed alive; a direct SDK query took **8.3 s, then 52 s**. Restarting the Everything UI process reloaded the index (direct query **420 ms**); SwiftLocate was restarted too, so it connects to the new process. The app still has no timeout, so a hung engine shows the skeleton forever — the non-blocking SDK is tech debt #17.

**23:40 — rebuild gate flake fixed:** the four swallow tests that need a live foreground window were failing the gate only when run inside the full suite (they passed alone): `GetForegroundWindow()` can be zero for an instant while another test destroys its window. They now poll up to 2 s through `TestForeground.Root`; assertions are unchanged. Rebuild passed 3018/0 and published Release + Dev (v13.0.0). SwiftLocate starts Everything when it is missing; the index took ~90 s to reload, then a direct query returned **362 ms / 42 results**.

## 2026-11-17 — Global Search Step 1: phased loading (approved; built, waiting for your check)

The owner approved `docs/Global-Search-Phased-Loading-Logic.md` on 17/11/2026. Step 1 is built to the frozen rules, with one documented limit (an `@alias` scope paints both bands in one paint from its single scoped scan — see "Not done / limits"): typing paints instantly; after a 150 ms quiet wait the name matches paint, then the folder-path matches fill in below a divider; grey skeleton rows mark each loading stage; old whole-disk rows vanish at the first key. **No reuse cache** — that is Step 2 and is not started.

**What the owner now sees:**
- Every key: the character, caret and local Favourites/History/aliases paint at once; the previous whole-disk rows are gone; three grey skeleton rows mark the whole-disk area and the footer reads `Searching the whole disk…`.
- 150 ms after the last key, Stage 1 paints the name matches under `Search results`.
- Stage 2 appends the folder-path matches under `Also matching folder paths`, keeping the existing 250 ms settle for that scan. When Stage 1 already fills the Max results limit, Stage 2 is skipped entirely (no divider, no scan).
- No name match: the skeleton stays until both stages finish, then `No files or folders match “…”`.
- A failure removes the skeleton, keeps any painted name rows and the local lists, and shows the existing failure sentence.
- `~`, `file:`/`folder:`, `@recent`, My lists keep today's shapes. An `@alias` scope shows the same two named bands — name matches above the `Also matching folder paths` divider — from its one scoped scan, but both bands appear in the same paint because the scan is one answer. Every search after the wait is fresh.

**Where it lives:** `Services/GlobalSearchPhasePolicy.cs` (the 150 ms quiet wait, the Stage-2 skip rule, three skeleton rows); `Services/GlobalSearchController.cs` (`BeginDiskQueryAfterQuietWait`, the `_loadStage` state, `_nameBand`/`_pathTail`, `SetFinalDiskRows`, failure keeps Stage 1); `Services/GlobalSearchFilter.cs` (`pathTail`, `PathStageTitle`, one shared `DiskRows` builder for both bands); `Services/IGlobalSearch.cs` (`Render(..., skeletonRows)`); `UI/GlobalSearchWindow.xaml.cs` (`BuildSkeletonRow`, the empty card hidden while loading). No new setting, screen, saved key, or log line.

**Proof:** 30 new non-live test cases — `GlobalSearchPhasePolicyTests` (literal 150/3 values and the Stage-2 boundary table), `GlobalSearchControllerTests` (quiet wait holds/replaces, clear-on-key, divider split, Stage-2 skip, failure keeps name rows, Escape, local-only lists, quiet wait 0, a key that starts no query cancels the one in flight, alias divider from one scan), `EverythingGlobalSearchSourceTests` (name-only partial, remembered name matches fill Stage 1, hidden name rows do not fill it), `GlobalSearchFilterTests` (divider order and no path twice), `GlobalSearchWindowRenderTests` (skeleton never a row, empty card hidden, divider header + row order). **Eleven mutations** were run and restored red: bypass the quiet wait, `<=` in the Stage-2 boundary, make a skeleton a row, drop the path tail, keep old disk rows on the key, wipe name rows on failure, let a path-only remembered row into Stage 1, skip Stage 2 on remembered name matches, disable the alias split, skip the cancel on a key that starts no query, and count candidates instead of painted rows for the Stage-2 skip. Gate: `dotnet build -p:Platform=x64 -warnaserror` → **0 warnings, 0 errors**; `dotnet test -p:Platform=x64 --filter Category!=Live` → **3017 passed, 0 failed** (from 2984; multiple consecutive full runs green. One earlier run aborted with a test-host process crash after 699 tests and did not reproduce — recorded, not hidden.)

**Milestone audit (dual-axis, 17/11/2026, after the build):** Axis 1 (the approved sheet) found four real gaps, all fixed and mutation-proven: (a) Stage 1 could include a remembered Recent path whose own name lacked a word — Stage 1 is now **name matches only**, through one shared `SearchResultRanker.IsNameMatch`; (b) the Stage-2 skip counted raw name candidates, so hidden rows could fill the limit and leave a short list — it now counts the **ranked, visible** name rows; (c) an `@alias` answer painted as one plain section — it is now split for display into the same two named bands from the same single scan (Rule 8 kept); (d) a key that starts no new query (emptied box, conflict, dead or bare alias) did not cancel the answer in flight, so a late answer for the old text could paint — every key now cancels. Axis 2: build 0 warnings; no money/database surface touched; loading/empty/error states and the non-selectable skeleton re-checked; no duplicate owner or dead code. The convention test also caught that `scripts/Rebuild-SwiftLocate.ps1` had vanished from the working tree (it cannot delete itself; the rebuild script only removes `.exe` files) — restored exactly from HEAD before the final run.

**Live probe (temporary harness, deleted after the run):** real Everything index — name band 42-75 ms, `vsr papa office` total 663 ms (the path band is the 588 ms part); the controller's key handler returned in **0.28 ms average / 3.76 ms maximum** over a 15-key burst while real searches were in flight (zero keys over 50 ms); the real window's typing paint (10 local rows + 3 skeleton rows) averaged **7.9-9.6 ms**, against **52.5-65 ms** for the old 85-whole-disk-row paint; the final query painted 20 rows with no skeleton.

**Gate repair (unrelated pre-existing flake, test-only):** `SearchPopupRenderTests.Icons_StayBlankThroughTheFirstSlice_ThenLandFromTheSharedReveal` carried a 200 ms wall-clock budget and failed 1 of 3 isolated runs on this loaded machine — the same clock-measures-the-machine shape the sibling four-row test fixed on 2026-11-15. The budget is gone; the landing wait is a generous 3 s, and the speed stays pinned clock-free by `IconSchedule_IsHalfThePreviousPause_BatchStaysSmall`. 3/3 isolated runs green afterwards; the test was renamed because it no longer claims the old-pause timing.

### Owner click-through

1. Start `src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Release.exe` (or the Dev exe).
2. Tap `Ctrl` twice and type `vsr` one key at a time. Expected: each character lands immediately; three grey placeholder rows sit under the lists; a moment later the `VSR` folder appears under `Search results`.
3. Type on to `vsr papa office`. Expected: the two agent-session folders whose names spell all three words paint first, then `Also matching folder paths` fills in below with the `VSR` folder, `2024-25`, `2025-26` and the rest.
4. Delete the whole word `office` in one sweep. Expected: the old path rows vanish at the first key, the skeleton returns, and a fresh `vsr papa` answer paints; no `office` row survives into the new answer.
5. Type into the box while Stage 2 is still filling in. Expected: every character appears at once; the late Stage 2 rows for the old text never paint.

**Not done / limits:**
- An `@alias` scope does not paint in two timed stages: its existing scoped engine call is a single name-or-path scan, so the skeleton shows and then both named bands (name matches above the `Also matching folder paths` divider, path-only rows below) appear in the same paint. Splitting it into two scans would violate the sheet's Rule 8; the display split keeps the sheet's two named bands true inside the scope without a second search.
- The 50 ms input target is measured as key handler + window paint (0.28 ms / 7.9-9.6 ms), not with a physical keyboard from this session; the click-through above is the live check of the real feel.
- The first `Ctrl Ctrl` hook/window install was already paid at startup (`GlobalSearchController.Warm()` at idle and the shortcut registered in `AppController.Start`), so no new warm code was needed; that part is unchanged, not newly measured.
- The reuse cache (Step 2) is **not** built.

**Docs:** Logic Sheet marked APPROVED 17/11/2026; `AI_LEDGER.md` (Global Search bullet, two one-home rows, tech debt 15 rewritten, a new trap separating "debounce" from "quiet wait", plus the four audit traps), `docs/Global-Search-Spec.md` (Typing + walkthrough row 4), `docs/Global-Search-Diagnostics.md`, `docs/Performance-Best-Practices.md` (item 2 + §8.1 addendum), `docs/GLOSSARY.md` (name match, path match, quiet wait, skeleton), `docs/USER_GUIDE.md` (what happens while you type), `CURRENT_STATE.md`.

## 2026-11-17 — "vsr papa office" never listed the VSR folder (bug, owner report)

Owner report with screenshot: typing `vsr papa office` listed deep descendants under `…\mayank work\VSR` but never the `VSR` folder itself. Root cause: the path band asked Everything for 4 × the visible rows (340 at `maxResults` 85). Everything answers a path query sorted by NAME and truncates, so 340 descendants named `01…`, `.git`, `2025-26` filled the window before `VSR` — the ranker's nearest-to-name rule had no row to rank. Measured on the live index: `"vsr" "papa" "office"` is **4,583 path matches**; the folder sorts after the 340-row cut.

**Fix:** `EverythingGlobalSearchSource` asks for the engine's **whole answer** (`EverythingSearchService.MaxPreparedFetch`, 50,000) on every band it ranks: the ordinary split-band path tail, and the single call a `~` name-only / `@alias` query makes (that call IS its name band). `CandidateBudget` (4× visible, ceiling 400) remains only for a keyword-only box (`file:` / `folder:` with no word), whose answer is already alphabetical and is never re-ranked. No new setting, screen, or log line, and the name band still paints first.

**Proof:** two new tests, each red-proven against the 4× cut and green after it — `EverythingGlobalSearchSourceTests.PathBand_AsksForTheWholeAnswer_SoALateNamedFolderLeads` (first row was `…\VSR\2025-26\FinancialStatementsApp`) and `NameOnlyQuery_AsksForTheWholeNameAnswer_SoALateNamedRowIsNotCut` (asked 80 rows, now 50,000; the late exact row leads). Temporary live probe through the real `EverythingGlobalSearchSource` on this index (deleted after the run): **`VSR` is row 2 of 85** behind the two `.commandcode` / `.grok` session folders whose names spell all three words; `…\Papa Office\VSR` and `…\VSR Pvt Ltd` follow at rows 3-4; the answer took 408 ms (name band + path band + rank). Gate: build 0 warnings; `dotnet test -p:Platform=x64` → **2984 passed, 0 failed**.

**Where it lives:** `Services/EverythingGlobalSearchSource.cs` (path-band call + `CandidateBudget` comment), `Services/EverythingSearchService.cs` (`PreparedFetchLimit` comment). Docs: `docs/Global-Search-Path-Logic.md` rule 5 + handoff, `docs/Global-Search-Spec.md` path bullet, `docs/Performance-Best-Practices.md` items 7/1.6, `AI_LEDGER.md` candidate-pool row.

### Owner click-through

1. Start `src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Release.exe` (or the Dev exe).
2. Tap `Ctrl` twice and type `vsr papa office`.
3. Expected: the `VSR` folder is one of the first four Search results. The two `.commandcode` / `.grok` session folders whose names spell the three words come first, and your used `FinancialStatementsApp` folder may sit just above it; `VSR Pvt Ltd` and the other VSR folders follow.

## 2026-11-17 — v13.0.0 release (shipped)

**Status:** shipped. Commit `325cc3666d91cb81805ca8cb33d8f6f8bc984bc0`, tag `v13.0.0` pushed to origin. Gate: `dotnet build -p:Platform=x64 -warnaserror` 0 warnings; full `dotnet test -p:Platform=x64` **2963 passed, 0 failed** (2956 non-live + 7 live). `scripts\Rebuild-SwiftLocate.ps1` ran from the clean tree: non-live gate 2956 passed, both publishes, Start-on-login retargeted, 21 stale items removed, both zips written, nothing started.

| Artifact | Bytes | SHA256 |
|---|---|---|
| `SwiftLocate_Release.exe` | 173,056 | `b8b1649b8fe08879ae5293599b4d4bd0014c5eb3d4aa7dfb676857f4c35ee2b1` |
| `SwiftLocate_Dev.exe` | 173,056 | `c569d7c416818f8940230dbe80b5ed83353f724d2ce43ee2b21ad5500315c7d7` |
| `SwiftLocate-Release-v13.0.0-win-x64.zip` (476 entries) | 90,420,823 | `c0ab853091acbb211bdc00c4b4247f699652a7df7b83db4b97f2890cc6d772b3` |
| `SwiftLocate-Dev-v13.0.0-win-x64.zip` (476 entries) | 90,465,365 | `c59bb4b0a384eed2fb5770fc129be995290ede907423ac9bc60b94edc3881304` |

Both exes: `ProductVersion 13.0.0+325cc3666d91cb81805ca8cb33d8f6f8bc984bc0`, `FileVersion 13.0.0.0`. Both publish folders hold 477 files; each zip holds 476 entries, flat, `/` separators, no `.pdb`, no `log.md` / `settings.json`. GitHub release v13.0.0 is the only release page and the only tag; the v12 page and its zips, and every older tag, were removed on owner request (17/11/2026). The version now lives in the csproj `<Version>` and is read by the rebuild script, so the asset names cannot drift.

**Closes the audit's release items:** version stamp, clean-tree zip, PDB out of the zip. Still open from that audit: Home/End docs vs code, the outside-click settings exemption, hidden Global Search slots, the default OFF "top N" sentence, the open-folder 120 ms poll, giant-file splits, and the missing user guide.

## 2026-11-17 — Milestone Audit (whole app, ten independent tracks)

**Full report:** `docs/Milestone-Audit-2026-11-17.md`.

**Status:** Axis 1 (business/spec truth) and Axis 2 (engineering/release safety) audited. Four Blockers fixed and mutation-proven; full gate **2963 passed, 0 failed** (2956 non-live + 7 live); build 0 warnings. Owner click-through still needed for the live/foreground paths.

**Fixed in this pass (each with a regression test or a real-run proof):**
- **Alias scope leak:** `@od gst` merged every live Recent path and could show a file outside `D:\OneDrive` first. `EverythingGlobalSearchSource` now skips `AddKnownPaths` for an alias scope; two tests (recursive and `@od~`).
- **Rebuild cleanup deleted unrelated programs:** it scanned the workspace parent and removed every `.exe` not named `SwiftLocate*`. It now scans the project folder and deletes only `apphost.exe`/`createdump.exe`/`testhost.exe` plus SwiftLocate copies. A dummy unrelated `.exe` survived a real rebuild.
- **Snippets could not fire `@gm@`:** the Shift key-down cleared the typing buffer. Shift is now transparent; a literal test pins `VK_SHIFT`/`VK_LSHIFT`/`VK_RSHIFT`.
- **Folder panel kept the keyboard after a foreground change:** typing reached both the panel and the owner/dialog. `ApplyWatch` now releases unless the same picker (or its owner's enabled popup) is in front; the lens menu releases too; three tests.
- Own chrome no longer ends a live search session on a key; Global Search ON from its settings page repaints; `FOF_WANTNUKEWARNING` restores the native "too large for the Recycle Bin" warning; Include-subfolders with no direct hits now shows the engine sentence; editing a snippet enables Save; list aliases refuse duplicates before the 200 cap; `@@od` is not an alias; `listAliases` and the 32/4000/200 snippet numbers are literal-pinned; log tooling reads the newest `log*.md`.

**Open (reported, not changed):** release docs still say v11 while GitHub is v12; the candidate zip is built from a dirty tree with `ProductVersion 1.0.0+96aaa4d`; Home/End docs promise first/last result while the code moves the caret; the all-settings outside-click exemption is deliberate but contradicts the spec; hidden rows can consume Global Search slots; the default OFF path cannot say "Showing the top N"; open-folder focus checks the foreground immediately (no 120 ms poll); giant files (`GlobalSearchWindow` 3,628 lines); 529 empty catches; no user guide; PDB/OFL in the public zip; test gaps (exclusions surface, list ×, badge cross-surface, concurrency/live claims, focus verification, atomic save, snippet marker).

## 2026-11-17 — Open folder focus in Global Search (feature; Logic Sheet approved)

The owner approved `docs/Open-Folder-Focus-Logic.md` on 17/11/2026. Enter/click on a folder row now brings forward the Explorer window already showing exactly that folder instead of opening a duplicate; every uncertain case falls back to a new window, today's behaviour.

**Where it lives:** `Services/FolderWindowFocus.cs` is the pure rule (`SameFolder`, `Choose`); `ShellWindowLocator.TryFindFolderWindow` reads the live Shell rows and tab facts; `ShellWindowLocator.TitleHasMoreTabs` is the veto; `ExplorerSelectionService.TryFocusExistingFolder` activates and verifies; `AppController` wires `navigateExisting` to it and leaves `openNewWindow` as today. No new store, setting, screen, or log line.

**Proof:** 36 new test cases — 24 `FolderWindowFocusTests` (Section 6 rows as literal answers, no COM), 10 `ShellWindowLocatorTests.TitleHasMoreTabs_DetectsTheExplorerClause`, 2 `GlobalSearchControllerTests.FolderRow_ReusedWindow*` (one count and one History visit on reuse; one count on the new-window fallback). A temporary live probe (deleted after the run) opened a real Explorer window at a unique temp folder: the locator found exactly it, refused a folder that was not open, and the warm read stayed under 500 ms. Gate: build 0 warnings; `dotnet test -p:Platform=x64 --filter Category!=Live` → **2934 passed, 0 failed**.

**Not proven here:** the foreground handover to another process's window cannot be exercised from the agent's background session (Windows refused every programmatic foreground change). The owner click-through below is the live check; if a window does not come forward, the focus half is reverted and the seam goes back to a new window.

### Owner click-through

1. Start `src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Release.exe` (or the Dev exe).
2. Open `D:\Work` in Explorer, press Ctrl twice, type `work`, and press Enter on the `D:\Work` row. Expected: the Explorer window already at `D:\Work` comes to the front, no second window opens, and the folder's run count goes up by one in `@recent`.
3. Open any folder, add a second tab with Ctrl+T, then open the first tab's folder from Global Search. Expected: a new window opens — a two-tab window is never reused.
4. Ctrl+Enter on any row. Expected: today's reveal — a new window with the item selected.

**Docs:** Logic Sheet; `docs/Global-Search-Spec.md` hard rule 4; `docs/Recent-Logic.md` rule 3; glossary; ledger bullet + one-home row; Features card sentence.

## 2026-11-17 — Global Search list colours + folder-alias picker (owner-approved options)

The owner asked for a different colour per result type ("recent is grey, favourites is pink… folder alias make it as different list") and chose: Recent **amber**, colour on the **icon + section header**, and Folder aliases as an **empty-box list + `@` picker**.

- **Colours:** new frozen tokens in `App.xaml` — `FolderRecentForeground` `#FBBF24`, `FolderListForeground` `#C084FC`, `FolderAliasForeground` `#5EE58B`. Existing `FolderFavouriteForeground` pink and `FolderHistoryForeground` grey unchanged. `GlobalSearchWindow.KindBrush` is the one switch read by both the section header and the curated folder glyph, so a kind can never paint two colours. Search results keep the neutral `HintText` header and the real Explorer file/folder icons; missing rows stay red. The **settings page** follows the same colours: group headings History grey, Recent amber, Folder aliases green, My lists purple, Excluded folders red, Search results neutral; each management page title and folder glyph uses its list colour (Favourites pink, Folder aliases green, My lists/Items purple, Excluded folders red).
- **Folder-alias picker:** `GlobalSearchFilter.IsAliasPicker` is the one predicate — the empty box lists every saved alias after History; a lone `@` or one-word `@prefix` narrows the list; an exact alias (live or dead) stays the scope, never a picker row; a prefix with no saved match stays an ordinary search word. `GlobalSearchFilter.Apply` gains an optional alias list and paints `GlobalSearchRow(entry.Path, FolderAlias, Name: "@alias")`; dead aliases stay flagged `Folder not found`. `ShouldQueryDisk` calls the same predicate, so the picker state sends no whole-disk query. `GlobalSearchWindow` draws `row.Name` over the path and a click/Enter fills the box with `@alias ` instead of opening. Contract: `docs/Folder-Aliases-Logic.md` rule 20.
- **Proof:** 9 new tests + updated pins — `GlobalSearchFilterTests` (empty box order, `@o` narrowing + `N of M`, exact alias not the picker, `file:` hides it, dead alias flagged, predicate table), `GlobalSearchControllerTests` (`@o` picker sends no query; `@zz` stays an ordinary search), `GlobalSearchWindowRenderTests` (all five kind colours on glyph + header, real result icons, alias row name + click fills the box, settings groups + management page titles carry the same colours). Gate: build 0 warnings; `dotnet test -p:Platform=x64` → **2942 passed, 0 failed**.
- **Docs:** `docs/Global-Search-Spec.md` (layout + colour rule + picker), `docs/Global-Search-Files-Logic.md` §View, `docs/Folder-Aliases-Logic.md` rule 6 cross-reference + rule 20 + walkthrough rows 15/32/33, `docs/List-Aliases-Logic.md` (purple folder glyph), `docs/Recent-Logic.md` (amber folder), `docs/GLOSSARY.md` Row icon, `AI_LEDGER.md` Global Search + folder aliases + icon policy + one-home row, `CURRENT_STATE.md`.

### Owner click-through

1. Start `src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Release.exe` (Start-on-login points at it).
2. Press Ctrl twice: the empty box shows Favourites (pink), History (grey), then Folder aliases (green) when aliases exist. Each section label carries its colour. Open the gear: the History group is grey, Recent amber, Folder aliases green, My lists purple, Excluded folders red; each Manage page title matches its list.
3. Type `@o`: only the aliases starting with `o` remain, green, with no disk search. Click one: the box becomes `@od ` and turns green; Enter still opens the folder, as before.
4. Type `@recent`: folders are amber now, files keep their real Windows icons. Type a word: Search results keep the neutral header and real icons.

**Not done / limits:** Search results rows are intentionally not recoloured (the real Windows icon is the file-type signal); the folder panel keeps its Open yellow / Favourites pink / History grey; file rows inside My lists and Recent keep their real type icon (only curated folders carry the list colour); the picker has no row cap because the list scrolls and only existing aliases can be saved.

## 2026-11-17 — Rebuild script now speaks plain English (trivial, owner request)

The owner asked the double-click rebuild to show progress in layman words and the output paths at the end.

- `scripts\Rebuild-SwiftLocate.ps1` now prints seven numbered steps (what it is doing and why), one `OK` line per step, and a final summary with the full Release path, Dev path, zip path, sizes, build times, removed copies, and elapsed time. The dotnet/MSBuild wall is captured to `%TEMP%\SwiftLocate-rebuild.log` and shown only as the last 30 lines when a step fails; a script-level trap turns any failure into one red sentence and exit 1.
- `scripts\Rebuild-SwiftLocate.cmd` now pauses on success as well as failure, so the summary stays on screen; the window title is `SwiftLocate - rebuild`.
- No app code and no build logic changed: stop → Release → Dev → presence check → shortcut → cleanup → zip, in the same order. Proven by one real run: seven steps, `Closed 1 running copy`, `Removed 21 old copy item(s)`, zip `86.4 MB, 477 files`, 27 sec, nothing started.
- The build date in the summary is forced to `DD/MM/YYYY` with an escaped slash, because the machine's date separator printed hyphens.

## 2026-11-17 — Run count badge in Global Search (feature; Logic Sheet approved)

The owner approved `docs/Run-Count-Badge-Logic.md` on 17/11/2026. Built as frozen: every Global Search row that still exists and whose saved Global Search open count is 1 or more carries a small circle at its right end (files and folders; 1–99 as the number, `99+` from 100); a zero or missing row adds no circle or gap; a Recent row's circle sits just left of its ×.

**Where it lives:** `Services/RunCountBadge.cs` owns the display rule (`Shows`, `Text`); `GlobalSearchRecent.OpensOf` is the one count lookup; `GlobalSearchRow.Opens` carries the count; `GlobalSearchFilter.Apply` / `ApplyList` take the lookup and `ApplyRecent` uses the entry's own count; `GlobalSearchController.Paint` passes `_recent.OpensOf`; `UI/GlobalSearchWindow.BuildRow` paints the 22×22 circle. No new store, setting, or log line.

**Proof:** 22 new tests — `RunCountBadgeTests` (1/3/99/100/250, zero, missing), one `GlobalSearchRecentTests` lookup, six `GlobalSearchFilterTests` (favourites/history/disk, no lookup, throwing lookup, dead pin, Recent, list), three `GlobalSearchWindowRenderTests` (3 and 99+, zero column absent, folder counts, Recent × last, dead row, 1). Gate: build 0 warnings; `dotnet test -p:Platform=x64 --filter Category!=Live` → **2890 passed, 0 failed**. Release + Dev republished by `scripts\Rebuild-SwiftLocate.ps1` (Release 13:01:27, Dev 13:01:37; zip 90,557,735 bytes, 477 files); nothing started.

**Docs:** `docs/Recent-Logic.md` rule 14 + §4 amended (the count is shown; last-open stays hidden); `docs/Global-Search-Spec.md` row contract; `docs/Global-Search-Files-Logic.md` §View; `docs/GLOSSARY.md` **Run count badge**; `AI_LEDGER.md` Global Search bullet + one-home row; Features card sentence.

### Owner click-through

1. Start `src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Release.exe` (Start-on-login points at it).
2. Press Ctrl twice, type `gst`, press Enter on a folder row. Press Ctrl twice again, type `gst`: that folder now carries a small circle with its count (1 if you never opened it from Global Search before, otherwise one more). A row you never opened has no circle and looks exactly as it did.
3. Type `@recent`: every row carries its circle, most-opened first, and the circle sits just left of the row's ×. Settings → Clear recent → type `@recent`: the list is empty and every badge is gone.

**Not done / limits:** only opens made from Global Search count (Explorer double-click, Start menu, Explorer popup and folder panel are invisible); the Recent list keeps 50 paths, so a rarely used old item can lose its badge; a badge cannot be clicked. The 50-cap blind spot is recorded as "to revisit after you have used it" in the sheet. Owner screen check pending.

## 2026-11-16 — Whole-disk search took 3 s (bug lane; the machine was slow, not the app)

Owner report with the Dev log: typing in Global Search took more than 2 seconds to show whole-disk rows. The log names the engine, not the app:

- `globalsearch.stages` for the 5-character word: `totalMs=2997;nameMs=2788;nameRows=5580;partialMs=193;finalMs=10`. The 2.8 s is the Everything name band; the app's own parse/rank/paint is 20-25 ms.
- The query before it was in flight **6,686 ms** and had to be cancelled; that is the engine stalling, and the newest keystroke then waits for the stalled call because the SDK query cannot be aborted.
- Cause on this machine: Everything indexed **6,725,394 objects**, and **3,327,573 of them were junk folders under `%TEMP%`** (`lane-gate-*`, `heavy-lock-*`, `commit-review-*`, …), created at that moment by an Asset Manager test loop. Everything burned ~12% of a core keeping up; a one-row query took 0.3-4.1 s.

**Machine fix (owner approved 2026-11-16):** `%TEMP%` added to Everything's `exclude_folders` (backup `Everything.ini.ets-temp-exclude-20261116`), Everything restarted. Index fell to **3,399,246** objects, a one-word query to **40-92 ms**, idle CPU to ~0. Temp items older than 7 days were then deleted: **43,541 removed, 9 locked files skipped, 0 reparse points** (18 min). A separate "free wins" pass deleted ~1.5 GB more (crash dumps, Edge/VS Code caches, pip cache, HP printer extractor); the admin-owned leftovers (`C:\AMD`, `C:\hp`, `C:\SWSetup`, `$WinREAgent`, `$WINDOWS.~BT`) and the build caches (npm/Gradle/NuGet) were left for an elevated pass.

**Repo fix (test-only, no production code):** the three live Everything classes put fixtures in `%TEMP%`, which would now report ENVIRONMENT while the app is fine. One owner `tests/ExplorerTypeSearch.Tests/LiveIndexRoot.cs` (`%LocalAppData%\SwiftLocateLiveTests`) is used by `EverythingSearchServiceLiveTests`, `EverythingQueryBuilderLiveTests` and `EverythingConcurrencyTests`; each Dispose removes its fixture and the shared root when empty. Docs: TEST-PLAN §9 + ledger trap.

Gate: `dotnet build -p:Platform=x64 -warnaserror` → 0 warnings; `dotnet test -p:Platform=x64 --filter Category!=Live` → **2868 passed, 0 failed**; the three live classes (`--filter "FullyQualifiedName~EverythingConcurrencyTests|EverythingQueryBuilderLiveTests|EverythingSearchServiceLiveTests"`) → **7 passed, 0 failed, 6 s** against the cleaned index, with fixtures under `%LocalAppData%\SwiftLocateLiveTests`.


## 2026-11-16 — Folder panel follows our own Browse picker, in front of Global Search (bug, owner report)

Owner: clicking Browse on a list's Items page (Global Search settings) showed no folder panel, and when it did show it sat behind the Global Search window — the app could not tell that the picker belonged to it, and both topmost windows competed for the front. Owner's direction: do not move Global Search; show the panel and the picker at the front as for any other app's Open/Save window.

Root causes: (1) the earlier 2026-11-16 guard skipped every own-process foreground, so `Observe` was never called for our own Browse picker; (2) the panel's move is `SWP_NOZORDER`, so it kept whatever depth it had — under the topmost Global Search window.

Fix (2 production files + one shared helper):
- `AppController.HandleForeground` sends own-process foregrounds to `FolderPanelController.ObserveOwnWindow`. It shows the panel through the SAME picker gate as any other program's Open/Save window, and hides it when that picker closes and its owner (Global Search) comes back. Every other own window (lens menu, tray menu, Features card, Snippets page) still leaves a panel that belongs to another program's picker alone.
- `WindowPlacementPin.RaiseToTopBand` is now the one top-band raise (search list + folder panel). The panel asserts it on every show, so the order is Global Search < panel < Browse picker. Global Search is **not moved**.
- Unchanged on purpose: typing in our own picker stays native (`TryReadFilePicker` still refuses own-process windows), and the settings window still never auto-dismisses.

Proven: `FolderPanelControllerTests.OwnPicker_ShowsThePanel_AndParksItLikeAnyOtherPicker`, `OwnPicker_Closed_OwnerInFront_HidesThePanel`, `OwnMenuInFront_WhileOurOwnPickerIsUp_KeepsThePanel`, `OwnWindowInFront_WhileAForeignPickerIsUp_KeepsThePanel`, `Disabled_ObserveOwnWindow_ConsultsNothing`, `FolderPanelAppRoutingTests.Foreground_OwnProcessWindow_FollowsTheOwnWindowRule`. Each red-proven against the old own-process skip, the plain-`Observe` wiring, an any-own-window hide, and an early return. Gate: build 0 warnings, 2868 non-live tests passed (was 2862). The one full-run failure (`StaleOrderingTests.SupersededUnexpectedFailure_NeverPaintsError_NewerRenders`) was a log-drain race in a pre-existing test: it passes alone 3/3, and its assertions now wait on each event they assert (`WaitForEventCount`) instead of reading a background drain — the file's own rule. Docs: `Folder-Panel-Spec` show rule, `AI_LEDGER` folder-panel line + PANEL-Z-001 + WindowPlacementPin, Features card sentence.

### Owner click-through

1. Tap `Ctrl` twice → settings → My lists → Manage → a list's Open → Items page.
2. Click **Browse…**: the Open window appears just to the right of the folder panel, with the panel drawn in front of Global Search (Global Search stays exactly where it was).
3. Click a folder row in the panel → the Open window jumps to that folder. Press Cancel/Esc on the picker → the panel disappears with it.

## 2026-11-16 — Browse no longer closes settings (bug, owner report)

Owner: clicking Browse on a list's Items page closed settings, and the folder panel attached to our own file dialog.
Root causes: (1) Global Search closed on any focus loss, including our own modal dialog; (2) the folder panel followed any picker-shaped foreground, including our PID; (3) keystrokes in our dialog could start a search session in it.
Fix (3 small guards, full suite still 2862 green): the window never auto-dismisses while anywhere in settings — settings page, recorder, or any management page (Esc still closes, per 2026-11-12); panel Observe skips own-process foreground; TryReadFilePicker treats own-process foreground as a dialog with no session (keys stay native). Watchdog/settle paths remain review-only per repo precedent; owner live check required.

## 2026-11-16 — List aliases `@name` (this build)
**Status:** Full-tree Milestone Audit (six tracks) is done and every finding is fixed or recorded. Gate green (build 0 warnings, 2802 non-live tests passed), both publishes rebuilt, zip rewritten, nothing started. The app is ready for the owner's release check.
**Active tasks:** owner release click-through below. Nothing else is open.

## 2026-11-16 — Rank by earliest match position (owner rule)

Owner report with screenshot: typing `monitormanager exe` painted two ShareX screenshots (`…_Everything_monitormanager.exe_-_Everything.png`) above `MonitorManager.exe` itself. Cause: same tier, same word count, neither opened — tiebreak fell to alphabetical, and digits sort before letters. New rule: inside a tier the earliest match wins (`SearchResultRanker.MatchPosition`, one owner, reused by `SubfolderRanker`), then alphabetical. Applies to name rows (position in the name) and path rows (position in the full path, after the nearest-to-name tiebreak). Two pinned orders moved with it (`sapphire` ahead of `pineapple` for `app` — same tier, earlier match — expectations updated, core prefix-first intent unchanged). 3 new tests, red-proven (without the fix the failure output reproduces the owner's screenshot). Gate: 2805 passed, 0 failed. Both publishes rebuilt, zip rewritten, nothing started.

## 2026-11-16 — Global Search resized to 1352 × 858

Owner request: +30% width, +10% height (was 1040 × 780). Changed `GlobalSearchWindow.xaml` + `FitDip` clamp in `GlobalSearchWindow.xaml.cs` + `GlobalSearchController.BaseWidth/BaseHeight` (one owner per size; placement math untouched — still dead-centre, one-third down, shrinks to fit). Test pins 1352/858 and the centred 604/194 on the 2560×1440 harness area. Spec §Layout + walkthrough row 1 updated. Gate: build 0 warnings, 2802 passed. Both publishes rebuilt, zip rewritten, nothing started.

## 2026-11-15 (evening) — Milestone Audit release pass: verdicts + fixes

Six tracks audited independently (Global Search spec, Snippets spec, core engine + dialogs + panel + subfolders, engineering standards, test health + UI states, docs + scripts). Both axes PASS.

### Fixed (each red-proven or gate-proven)

1. **Snippets Rule 5 had no wired event (spec deviation).** A mouse click never cleared the typed tail. New `ISnippetExpander.NotifyExternalClick` (posts `Clear` on the listener thread), `SnippetsController` passthrough, `AppController.HandleMouseClick` calls it first (before the session-active early return), and the mouse `isActive` gate now also stays open while the snippet switch is on. Pinned by `NotifyExternalClick_ForwardsToTheExpander` (fails with the forward removed).
2. **Dead divergent predicate deleted.** `GlobalSearchSettings.IsFactoryDefault` had zero callers and ignored shortcut + `ShowHistory`. Removed.
3. **`SearchSettings.Save` hand-splice evaded the splice guard.** The `popupHeight` concat used the variable name `json`, invisible to the `settingsJson`-literal matcher. Now `SettingsJson.Append(json, "popupHeight", popupHeight)` (byte-identical output; byte-identity tests green), and the guard matches the shape (`.AsSpan(0, ` + `Length - 1)`, `[^1] != '}'`) with a renamed-variable self-test case. Evasion red-proven against the old guard.
4. **Settings writes are now atomic.** Same-dir `.tmp` + `File.Replace`/`Move`; stale `.tmp` cleaned on failure. A crash mid-write used to mean a truncated file → lost preferences.
5. **Flaky 260 ms wall-clock icon budget removed.** `Icons_FourRowsLandTogether…` now proves landing through the shared reveal with a generous timeout; speed stays pinned clock-free (`IconSchedule_…` constants + `IconRevealTests`). The old test failed once at ~300 ms with all icons rendered.
6. **New regression tests:** snippet boundary acceptances (1-char fires, 32-char fires, 4000-char plan), master-ON-with-zero-snippets, all four validation-sentence wirings + cap sentence, Global Search Tab (query is a tab stop, scroller is not, window cycles), `IME` in the Features-card Lens pin, three constant-referencing asserts replaced with literals.
7. **Docs corrected:** `README.md` test command (no `-warnaserror` on `test`); `BRD.md` product boundary (Global Search + Snippets as owner-requested extensions); stale statuses in `Global-Search-Spec`, `Recent-Logic`, `Folder-Panel-Spec` (+ prototype-size note); `Global-Search-Files-Logic` limit range 5–50 → 5–100; `QUICKSTART.txt` starter boilerplate; ledger line-refs → file+function + four new Traps; Features card IME/dead-key sentence (Bucket 3).

### Deliberately not changed (accepted, with rationale)

- `ForegroundWatcherService`'s nested `NativeMethods` and `FilePickerFolder`'s shell32 display-name reads: documented single-use sanctioned homes (`Interop/NativeMethods` header), not violations.
- Packaged-only `StartupTask` broker block: unpackaged-only shipping, fail-soft, async ripple too big for a release pass.
- Hardcoded brush fallbacks and no `.gitattributes`: visual/churn risk outweighs the hygiene gain.
- `docs/Performance-Best-Practices.md` is untracked with dozens of `:line` refs: left as-is, recorded as an open doc gap.

### Verification

- `dotnet build -p:Platform=x64 -warnaserror` → 0 warnings, 0 errors.
- `dotnet test -p:Platform=x64 --filter Category!=Live` → **2802 passed, 0 failed** (was 2792 before this pass; the reverted-guard and removed-forward mutations both turned red, then green on restore).
- `scripts\Rebuild-SwiftLocate.ps1` republished Release + Dev, retargeted the Start-on-login shortcut, rewrote `SwiftLocate-Release-win-x64.zip` (90,491,317 bytes, 477 files), deleted stale exes, started nothing. Both publish exes + `Everything64.dll` verified present; no SwiftLocate process running.
- Live `Category=Live` not run (needs the owner's Everything index + screen).

### Owner release click-through

1. Double-click the tray icon / start `src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Release.exe` (or reboot — Start on login points at it).
2. Type in an Explorer file list → popup lists the open folder; `*`/`?` and Include-subfolders go through Everything.
3. Tap `Ctrl` twice → Global Search: type `publish` → your `publish.cmd` leads; `~publish` is names-only; `@recent` shows what you opened.
4. Tray → `Snippets…` → add `@gm@` → type it in Notepad → expands; click mid-word first — the tail no longer fires across the click.
5. Open/Save dialog → folder panel bottom-left; type in the file list → search beside the panel.

## 2026-11-15 — "publish" lists only folders, and the History publish row runs the script

Owner report: typing `publish` in Global Search showed folders only; their own
`publish.cmd` never appeared. Clicking the History row for
`…\Multi Monitor\Visual Studio\publish` ran `…\publish.cmd` instead of opening
that folder.

### 1. The disk pool could contain no name match at all (measured, not guessed)

The engine boundary sorts by NAME and truncates (`Everything_SetSort(name asc)`
+ `SetMax`). Measured live 2026-11-15 with the installed Everything 1.4.1:

| Query | matchPath | rows asked | exact-name `publish` rows | `publish.cmd` present |
|---|---|---|---|---|
| `publish` | on | 240 (= 60 × 4) | **0** | no |
| `publish` | on | 400 | 0 | no |
| `publish` | **off** | 400 | 19 | no |
| `publish` | **off** | 1,000 | 19 | **yes** (buried under ~400 `publish-*` names) |

So the ranker's `name match always outranks a path-only row` rule had nothing to
rank: every row in the pool was a file inside some `…\publish\` folder. Fix:

- `EverythingGlobalSearchSource` fetches **two bands**: the NAME band first
  (`matchPath: false`, up to the engine boundary's 400-row ceiling) and the
  path-only band second, **only** when the name band cannot fill the visible
  list (path rows rank below every name row, so they would never be visible
  anyway). Common word = one engine call, rare word = two.
- **The owner's opened paths are always candidates** (`AddKnownPaths`): every
  live Recent path is merged into the pool, because the alphabetical window is
  finite and a name match the owner actually uses must not depend on it.
- `SearchResultRanker` now lets a used **name match** lead the name band (most
  used first), then the unopened name matches in relevance order. A row that
  matches only through its folder path still never rises above a name match
  (the 2026-11-15 ShareX order is unchanged and still pinned).

### 2. A folder opened through the Shell ran a same-named script

`OpenPath` passed the folder path to `Process.Start(UseShellExecute: true)`.
ShellExecuteEx appends registered executable extensions for a name it cannot
run, so `…\publish` resolved to `…\publish.cmd`. Reproduced on this machine
with a marker script before the fix. `ExplorerSelectionService.OpenCommand` is
now the pure rule: a DIRECTORY opens as `explorer.exe "<path>"`; everything
else keeps the Shell's default action. Both Global Search's folder open and the
popup's fallback go through it.

### Proof

- `EverythingGlobalSearchSourceTests` +3: a path flood cannot hide a name
  match; a full name band never asks for path rows; an opened file is a
  candidate even when the engine never returns it (+ a dead path is dropped).
- `SearchResultRankerTests.Usage_LiftsAPrefixNameMatchAboveAnUnusedExactName`.
- `ExplorerSelectionValidationTests.OpenCommand_OpensAFolderAsAFolder_EvenBesideASameNamedScript`.
- Mutation-proven red (each restored): usage ordered after tier; name band asked
  with `matchPath: true`; `AddKnownPaths` disabled; folder branch disabled; the
  shortlist hidden check disabled.
- Live, twice (harness deleted afterwards): a `…\publish\publish.cmd` recorded in
  Recent came back as **row 0** for `publish` (130 ms); `doc` ranked its whole
  50,496-name answer in 220 ms.
- `dotnet build -p:Platform=x64 -warnaserror` → 0 warnings / 0 errors;
  `dotnet test -p:Platform=x64 --filter Category!=Live` → **2792 passed, 0 failed**.

### Owner follow-up the same day: "use the sort logic on the index, why 240 rows?"

The 240 was mine: `CandidateBudget` = 4 × the visible list (60) for the
path-only tail. The **name** band now asks for the engine's whole name answer up
to `EverythingSearchService.MaxPreparedFetch` (**50,000 rows**) and ranks that,
instead of a multiple of the visible rows.

Owner's ordering rule, now pinned by
`EverythingGlobalSearchSourceTests.PathBand_MostOpenedFirst_ThenNewestOpen_ThenTheRest`:
names first; then, below them, the path matches **opened the most → most
recently opened → the normal path order** (an opened path row beats an unopened
row even when the unopened one matches the phrase better). That is the Recent
store's own ranking used as the first key inside the band, and the test goes red
if the two keys are swapped.

Everything's `/path` answer for the same words, measured the same day: `publish`
4,644 (1,515 of them name matches) and `gst` 2,697 (1,379 name matches) — the
path side is "every file under a matching folder", so it has no fixed size and
is fetched only to fill the tail (4 × visible, and skipped entirely when the
name band already fills the list).

Measured live on this machine (`Category=Live` harness, deleted afterwards),
warm, through `EverythingGlobalSearchSource`:

| Word | Names the index has | Rows ranked | Time | First row |
|---|---|---|---|---|
| `publish` | 1,515 | all 1,515 | **130 ms** | the owner's `publish.cmd` |
| `doc` | 50,496 | 50,000 | **220 ms** | alphabetical head (sampled) |
| `e` (single letter) | 4,365,131 | 50,000 | ~540 ms | sampled |

Why the number could jump 25× without a slow list — and the real bug found on
the way: `EVERYTHING_REQUEST_ATTRIBUTES` costs the engine ~85 µs **per returned
row** (20,000 rows: 1.7 s with it, 0.2 s without). The wide window is now read
without it, and hidden rows are dropped from the **ranked shortlist**
(`DirectFolderListing.KeepVisible`), which reads attributes for a few dozen rows
instead of tens of thousands. Same rule for the subfolder deeper band. Without
the flag the SDK answers `0xFFFFFFFF` for attributes — treating that as a real
value silently hid **every** row, which is why the check must stay explicit.

What the visible 60 means (owner's "limited to 64"): the `Search results`
section is capped by **your own** Max results setting — `globalSearch.maxResults`
in `settings.json` is **60** (slider 5–100 in steps of 5). Excluded folders only
remove rows, they never cap the list. Favourites and History are separate
sections with their own rows, so the whole window can show more rows than the
disk cap.

### Owner click-through

1. Open Global Search (tap `Ctrl` twice), type `publish`. Your
   `…\Multi Monitor\Visual Studio\publish.cmd` is the first Search results row
   (your `…\Visual Studio\publish` folder is right under it if you opened it
   too). Rows you never opened follow in the old order.
2. In the History section, click the `publish` folder row. Explorer opens that
   folder — no script runs.
3. Type `~publish` (name-only). The same two rows still lead; folders that only
   match through their path are gone.

## 2026-11-15 — One row-icon reveal for both surfaces

Owner request: Global Search must behave like the Explorer popup for icons. The schedule was
copy-pasted only into the popup; it now has one owner.

- New `UI/IconReveal` owns the whole schedule — 125 ms pause, 4 rows per batch, 15 ms gap, a
  generation guard so a superseded render or a hidden surface fills nothing. `Advance()` is the
  one step the timer and the tests share.
- `SearchPopup` stopped owning its own `DispatcherTimer`, generation fields and the three
  constants; it hands its rows to `IconReveal` and keeps only its `EnsureIcon` call.
- `FileIconView` gained `CreateEmptySlot` + `FillSlot`; `CreateSlot` is now those two in order, so
  there is still one presenter.
- Global Search's Search-results rows (and Recent FILE rows) reserve a blank slot while the text
  paints and fill from the shared schedule; curated Favourites/History/Recent folder glyphs are
  unchanged. `Hide()` cancels the run.
- Tests: `IconRevealTests` (batch size, re-arm supersession, cancel, host-gone, flush — no clock),
  `GlobalSearchWindowRenderTests.ResultRows_PaintTextFirst_ThenIconsLandFromTheSharedReveal`
  (mutation-proven red by painting the icon inline), and the two existing icon render tests now
  flush the reveal before asserting. `SearchPopupRenderTests.IconSchedule_…` points at the shared
  constants.

## 2026-11-14 — Folder panel always shows History

Owner decision: removed the **Show History in the Open/Save folder panel** switch from Global
Search settings. The panel now always paints its History section while the panel feature is on;
the old `folderPanel.showHistory` key is ignored and dropped on the next save. Global Search keeps
its own History switch. History recording still follows "either surface is enabled" (the panel
counts as enabled when its feature switch is on). The settings page's remaining History row says
so in plain English. A render test pins that the panel switch is gone. Gate: build 0 warnings,
2737 non-live tests passed. One pre-existing icon-timing test
(`Icons_FourRowsLandTogether_FifthRowFollowsBeforeTheOldSchedule`) exceeded its 260 ms budget on
this machine (~300 ms; all five icons rendered) — unrelated to this change and left untouched.

## 2026-11-14 — Milestone Audit: whole tree, `@recent`

`@recent` audited against `docs/Recent-Logic.md` (store, reserved word, parser, filter,
controller, Clear recent, save shape): both axes pass. One false green fixed — the cap's
third tie-break (path Z→A) and the oldest-last-open eviction had no test; two literal tests
added and mutation-proven. Rename drift fixed in `Global-Search-Path-Logic.md` and seven
production comments; the Features card now carries the Recent Bucket-3 notes.
Gate: build 0 warnings, 2736 non-live tests passed. Live not run.

## 2026-11-14 — Open/Save popup: no silent refusal, no fingerprint gate

Owner report: the folder panel was showing, but typing in the file list did
not open the search popup. The folder panel and the popup share the kind +
address-band gate; the popup had two extra silent refusals:

- `FilePickerEligibility.Explain` now names the first failing gate
  (`kind`/`band`/`focus-unreadable`/`folder`/`focus`) and `IsEligible` is
  exactly `Explain is null`. `AppController.TryReadFilePicker` logs one Debug
  `picker.skip` line with the gate word plus the focused control's class/id
  (no title, no path) — a refused keystroke is never silent again.
- The address fingerprint is a continuity hint, never an eligibility gate.
  A readable folder with an unreadable breadcrumb (the expanded address edit
  has no `1001 ToolbarWindow32`) used to refuse the session outright. It now
  starts with an empty hint; `PickerFastPathStillValid` refuses the fast path,
  so the slow path re-resolves the folder on every keystroke (spec §4.3).

Pinned by `FilePickerEligibilityTests.Explain_NamesTheFirstFailingGate`,
`Explain_IsNullExactlyWhenIsEligible`, and the
`ContinuityFingerprint_*` cases. Gate: build 0 warnings, 2647 tests passed.
Both publishes rebuilt; zip rewritten. The **Dev** exe was started (Debug log
carries `picker.skip`) so the next live attempt names its own cause.

## 2026-11-14 — Row icon policy (Milestone Audit)

**Axis 1 (spec): PASS** — Favourites stay pink and Recent grey in Global Search; the folder panel
keeps yellow Open / pink Favourites / grey History; whole-disk rows (Explorer popup and Global
Search's Search results) show the real Windows folder icon or registered file-type icon.
**Axis 2 (engineering): PASS** — one presenter (`UI/FileIconView`) owns size, column and fallback;
no duplicated icon construction; gate green.

- A Recent/History folder that no longer exists is now **hidden** from both Global Search and the
  folder panel (a dead Favourite still stays, flagged). Existence-check failures keep the row.
  Pinned by `MissingRecentFolder_IsHidden_NotFlagged` + `MissingHistoryFolder_IsHidden_NotFlagged`.
- `UI/FileIconView` gained `CreateGlyphSlot` for the curated colours and kept `CreateSlot` for the
  real shell image; both use the one `ResultIconSize` (24) and 36px column.
- Routed Global Search rows + its management pages and folder-panel rows + its Favourites page
  through the presenter. **Search results** folders/files use `SystemFileIcons`; Favourites/Recent
  use their defined glyph colour.
- Pinned by
  `GlobalSearchWindowRenderTests.CuratedRows_KeepTheirDefinedColour_ResultsRowsUseTheRealExplorerIcon`,
  `FolderPanelWindowRenderTests.RenderSections_Filtering_NOfM_AndSectionColours`, and
  `Favourites_ManageButton_OpensPage_AndNormalRowsStayFlat`.
- Gate: `dotnet build -p:Platform=x64 -warnaserror` → 0 warnings / 0 errors. Full suite green.
  `scripts\Rebuild-SwiftLocate.ps1` republished Release + Dev and rewrote
  `SwiftLocate-Release-win-x64.zip`. Nothing was started.

## This pass — Milestone Audit (module by module)

Six modules were audited independently on both axes (spec/business truth vs
engineering/data integrity), then the whole non-live suite was re-run after
every batch of fixes.

| Module | Verdict | Notable fix |
|---|---|---|
| Global Search (+ aliases, exclusions, favourites) | PASS | A dead pin's `Folder not found` came from the component switch, not the row |
| Snippets | PASS | `_ownsThread` never read; marker branch never cleared the buffer |
| Folder panel | PASS | `EditorClearAll` was unreachable; picker retry gate unused |
| Core search engine | PASS | `Dispose` left a disposed CTS; optimistic paint skipped the guard |
| File-dialog search | PASS | A failed `DM_GETDEFID` re-armed IDOK on a Save dialog |
| Infrastructure + docs | PASS | Shortcut refusal discarded; docs corrected |

### Defects fixed (each proven by a test or an executed mutation)

1. **A dead favourite was never flagged in Global Search.** `GlobalSearchRow` now
   carries `Exists`, set per row by `GlobalSearchFilter.Apply` from its one
   `exists` predicate; the view only reads it. This is the parity rule in
   `docs/Favourites-Logic.md` — the panel flagged its row, this surface did not.
2. **A refused global shortcut silently destroyed the working one.**
   `GlobalShortcutService.Apply` now restores the previous gesture and returns
   the sentence; `ShortcutNeedsApply` is `Func<…,string?>` and the recorder page
   paints it.
3. **A failed `DM_GETDEFID` re-armed Save.** Read is now `TryReadDefId`
   (reports failure), and the default is restored only when it was really read.
4. **`SearchOrchestrator.Dispose` could throw and could paint after teardown.**
   It now cancels + nulls the CTS and bumps the request tracker, exactly like
   `CancelSession`; `PaintOptimistic` passes the shared currency guard;
   `TrySyncSelected` rejects a mirror for a window the session no longer owns.
5. **"Delete clears the add line" never worked.** `FolderPanelKeyPolicy` now
   produces `EditorClearAll` when the add-favourite editor is open.
6. **The panel's picker retry ignored its own gate.** `MayStillBecomePicker` is
   now asked, so a question box is looked at once and never again.
7. **A failed panel jump said nothing.** It now paints
   `Could not switch to that folder.`
8. **A hand-edited settings file could silently drop keys.** A duplicated
   `favouriteDisplay` path (different case) threw; the assignment is guarded.
9. **Favourites page add/move/remove did not repaint the panel.** They now raise
   `Changed`, like the two toggles already did.
10. **Snippets:** the expander disposes a `ListenerThread` only when it created
    it; the injected-key marker branch clears the buffer; the page's × brightens
    on hover, reads `PAUSE`, shows `(N snippets)`, and the mid-word note appears
    while the trigger is typed (not only after a save).

### Repository cleaned

Deleted: the September E2E artifact dump (`test/`), `TestResults/`, `.scratch/`,
two unnamed screenshots at the root, `.gemini/settings.json.bak`, three `.docx`
files that duplicated the markdown contracts word for word, and three dated audit
snapshots that announced their own obsolescence.

### Scripts repaired

All five `scripts/Verify-*.ps1` stopped only the pre-rename `SwiftLocate`
process name, so they left the real exe running and locked; they now stop
`SwiftLocate_Release` / `SwiftLocate_Dev` / `SwiftLocate`. Two read a log path
that no longer exists; both now read `%LocalAppData%\SwiftLocate\log.md`.

### Docs corrected

`AI_LEDGER.md`: Snippets window 560×520 → **720×640 (min 420×320)**, `PAUSED` →
`PAUSE`, plus eight new Traps entries from this pass and a rewritten
Last-verified section. `README.md`: "Everything 1.5+" → "Everything x64
(verified against 1.4.1; no version gate in code)".

## Verification (this pass)

- `dotnet build -p:Platform=x64 -warnaserror` → **0 warnings, 0 errors**
- `dotnet test -p:Platform=x64 --filter Category!=Live` → **2786 passed, 0 failed**
- Mutation checks run and restored (each turned its new test red): usage ordered
  after tier, the name band asked with `matchPath: true`, `AddKnownPaths`
  disabled, the folder branch of `OpenCommand` disabled.
- Live `Category=Live` was run once for this defect through a temporary harness
  (deleted afterwards): the owner's scenario on the real index returned their
  `publish.cmd` as row 0. The rest of the live suite was not run.

## The program you run

```
src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Release.exe
```

Dev diagnostics copy (logs Debug):

```
src\ExplorerTypeSearch\bin\Debug\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Dev.exe
```

Both were republished by `scripts\Rebuild-SwiftLocate.ps1` after this pass. The
Start-on-login shortcut, if present, was retargeted to the Release exe. Nothing
was started.

