# 03 — Open and History sections with jump

**What to build:** With the feature ON, the panel lists two real sections. **Open** shows the folders
open in Explorer right now (yellow folder icon). **History** shows recently visited folders (grey
folder icon), newest first, capped at 20, with revisits moving to the top. Both rows show the full
path; headers show counts; a section with nothing (or nothing matching the panel search) hides.
Typing in the panel's search bar filters both sections; Up/Down move; Enter or a mouse click makes the
Open/Save window jump to the highlighted folder using the same navigation Quick Switch uses. After a
jump the dialog shows that folder, the panel stays visible, the query clears, the keyboard returns to
the dialog, a short footer sentence says what happened, and the folder moves to the top of History.
History also records the folders visited in Explorer, using one additive notification from the existing
visit owner — no second visit rule.

**Contract:** `docs/Folder-Panel-Spec.md` · **Gates:** `.scratch/folder-panel/IMPLEMENT-PROMPT.md`

**Blocked by:** 02 — Panel search bar and keyboard.

**Status:** ready-for-agent

- [ ] Open lists the folders Explorer reports right now (read off the UI thread, fail-soft); it refreshes when the panel appears and after a jump; it never guesses (Windows 11 first-tab reality documented, no locator rewrite).
- [ ] History records Explorer visits (one additive notification from the existing visit owner) and panel jumps; cap 20; newest first; revisits move to the top; persisted fail-soft.
- [ ] Rows render yellow (Open) and grey (History) folder icons, full paths (ellipsised with full text on hover), and headers with counts, "N of M" while filtering; empty sections hide; an empty state shows when nothing matches.
- [ ] Enter on the highlighted row or a mouse click jumps the dialog: the app calls the one existing navigation entry point with the chosen folder — no second steering code and no new key handling for the dialog.
- [ ] After a jump: the dialog is on the chosen folder, the panel stays, the query clears, the keyboard returns to the dialog, History moves the folder to the top, and the footer shows a short sentence.
- [ ] The panel never presses Open/Save and never launches anything; with an unreadable/empty folder list it shows nothing for that row and the dialog keeps working.
- [ ] A section may show the same folder as another section (on purpose); no cross-section dedupe.
- [ ] Tests: pure filter/counts/history-rule tests; controller jump-flow tests with fakes (including stale/no-dialog cases); render tests for both sections and colours.

## Definition of done

- [ ] All acceptance criteria above are true.
- [ ] `dotnet build -p:Platform=x64 -warnaserror` → 0 warnings; `dotnet test -p:Platform=x64` → full suite green; no existing test deleted, weakened, or skipped.
- [ ] Devil's advocate review written to `.scratch/folder-panel/reviews/03.md`; every blocker fixed; review re-run; verdict is **Clear**.
