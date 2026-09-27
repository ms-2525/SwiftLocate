# Implement the Folder Panel end to end

You are the implementer. Do not ask me technical questions — I am a non-coder. The product I already
use must keep working exactly as it is: Explorer search, Include subfolders, Quick Switch, and the
search list inside Open/Save windows. The new folder panel is a separate feature that starts **OFF**
and that I turn on from the search-icon menu.

Work in this repo only:

`C:\Users\mayan\CascadeProjects\Search Windows Explorer`

The app code is in `ExplorerTypeSearch-V1-Source`. Read, in this order, before you edit anything:

1. `C:\Users\mayan\.agents\skills\clean-maintainable-code\SKILL.md`
2. `C:\Users\mayan\.agents\skills\comprehensive-test-coverage\SKILL.md`
3. `C:\Users\mayan\.agents\skills\devils-advocate\SKILL.md`
4. `ExplorerTypeSearch-V1-Source\AI_LEDGER.md` and `ExplorerTypeSearch-V1-Source\AGENTS.md`
5. `ExplorerTypeSearch-V1-Source\docs\Folder-Panel-Spec.md`
6. The tickets, in order, under `ExplorerTypeSearch-V1-Source\.scratch\folder-panel\issues\`
7. The agreed look: `ExplorerTypeSearch-V1-Source\.scratch\folder-panel\folder-panel-prototype.html`

## How to work

Do tickets 01, 02, 03, 04, 05 in that order (03 before 04). Finish one completely before starting
the next. **A ticket is finished only when all its acceptance criteria are true, the x64 build and the
full test suite pass, AND the devil's advocate review of that ticket says Clear.**

After each ticket:

1. Stop editing.
2. Run the devil's advocate review by following `C:\Users\mayan\.agents\skills\devils-advocate\SKILL.md`
   against the diff and the test output — never against your own summary. Prefer a **fresh agent
   session** (new context: ticket, spec, diff, test output only) for this review; if that is not
   available, re-read the diff cold before writing the review. Write the review to
   `ExplorerTypeSearch-V1-Source\.scratch\folder-panel\reviews\NN.md`.
3. The review must list every open issue it finds. **Every blocker it finds must be fixed, the tests
   re-run, and the review re-run — the ticket stays open until the verdict is Clear.**
4. Verdict **Fix first**: fix every blocker, re-run the tests, and review again. Do not start the next ticket.
5. Verdict **Stop**: stop the whole job. Tell me in plain language what is unsafe and leave the app in a
   state where the panel is OFF and everything I use still works.
6. Verdict **Clear**: only then start the next ticket.

## Locked choices (do not reopen)

- The feature starts **OFF**. With it off the app must be today's app — no panel window, no Explorer
  reading, no timers, no keyboard changes. Prove this with a test.
- The toggle lives in the lens (search-icon) menu as one "Folder panel" row with an ON/OFF pill,
  remembered between restarts, placed after the existing "Include subfolders" row.
- The panel appears only while a native Open/Save window is in front. Never for "Save changes?"
  confirmations, never inside normal Explorer windows.
- Size 448×315 at 100% with a 34-pixel search bar; it follows the existing Popup-size slider
  (65–100%); bottom-left of that monitor's work area, resting on the taskbar; correct on multi-monitor
  and high-DPI; shrinks on a small work area. Extend the existing placement module with one new
  bottom-left method — do not write a second placement function and do not change the existing ones.
- Folder colours: yellow = Open, pink = Favourites, grey = History. Rows show the full path.
- One search bar filters all three sections; matching is case-insensitive contains over the full path;
  reuse the existing name matcher. Empty sections hide; headers show counts ("N" and "N of M" while filtering).
- Clicking the search bar is the only way the panel takes the keyboard. Up/Down moves, Enter (or a
  click) jumps, Esc clears text first and then hands the keyboard back. Everything else routes exactly
  as today.
- A jump uses the same navigation the app already uses for Quick Switch. It never presses Open or Save
  and never launches a file. After a jump the query clears, the keyboard returns to the dialog, and the
  panel stays visible.
- History = Explorer visits (reuse the existing visit rule through one additive notification — do not
  copy visit logic) + panel jumps; cap 20; newest first; revisiting moves to the top.
- Favourites: the ★ in the section header asks for a path; only existing folders are accepted; wrong
  paths show a plain message and stay open; duplicates are ignored; Esc cancels; ▲/▼ reorder; ×
  removes; everything persists immediately and fail-soft.
- No rule may live in two places: placement, navigation, filtering, persistence and visit tracking each
  stay in their existing single owner. The panel view renders state and dispatches intents only.
- Nothing about the current product changes: Explorer search, subfolders, Quick Switch, and the
  right-hand picker list behave exactly as before, in every combination (panel on or off).
- Windows 11 tabs: show only what Explorer reports (first tab per window is the known reality); do not
  rewrite the window locator for this feature. Record the behaviour honestly in the ticket-05 review.
- Logs stay closed-vocabulary: counts only, never folder paths.

## Do not break the current app

The git working tree may already be dirty. That dirty tree is the current app. Do not revert it, stash
it, or git-clean it. Do not restore a file to the last commit to simplify. Build on the tree as it is.

Before the first edit, write the current commit hash into
`ExplorerTypeSearch-V1-Source\.scratch\folder-panel\reviews\00-baseline.md`. Do not commit unless I ask.
Do not push.

Build and test only like this, from `ExplorerTypeSearch-V1-Source`:

`dotnet build -p:Platform=x64 -warnaserror`

`dotnet test -p:Platform=x64`

Never delete or weaken an existing test to get green. New tests must fail before the behaviour exists
and pass after it. A feature-off regression test and settings backward-compatibility tests are required
by the spec.

When you launch the app, follow the ONE EXE RULE in `AGENTS.md`. Stop every running SwiftLocate before
you rebuild, and start the publish exe path the rule names.

## When you are done

Reply in plain language. Say what I can try, the numbered click steps (open a real Open and a real Save
window), what you checked and what you could not check. If a live Open or Save window could not be
tried, say that first and do not call the feature finished. State plainly that the feature is OFF until
I turn it on, and where the switch is.
