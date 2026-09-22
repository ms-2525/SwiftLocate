# 03 — The switch and the list you can see

**What to build:** The search menu has a row, Include subfolders, in the same style as the rows already there. It is off until the owner turns it on, and the choice is still on or off after the app restarts. On shows direct hits, then a divider reading `Subfolders · N of M`, then deeper rows whose second line is the extra path in the quieter style, with matched words highlighted. The status line reads `Showing A+B=N` when both groups are present. Up and Down skip the divider. Enter still opens a result the way it does today. Off shows today's list, with no divider and today's status wording.

**Blocked by:** 02 — A deeper file can be found and ordered.

**Status:** ready-for-agent

**Spec:** `docs/Subfolder-Search-Spec.md` section 2 (UX contract) and section 8 (ON acceptance). The visual to copy is `prototype-subfolder-wireframe.html` at the `ExplorerTypeSearch-V1-Source` root (variant A: divider, two-line path, no arrow). Copy the existing menu row's spacing, type, and pill. Do not invent a new menu style.

**Out of scope:** A slider for the split. Depth limits. Open/Save search. The 50 ms measurement and the removal drill (ticket 04).

- [ ] The row sits after Max results. Automation ids match the spec. The pill and subtitle say off or on, and a click flips them. Restarting the app keeps the choice. An old settings file opens as off.
- [ ] Divider is not selectable, not activatable, and is skipped by Up, Down, Home, and End. It is absent when the deeper group is empty. Both groups empty shows the existing "No match found" card.
- [ ] Deeper rows show the file name and the extra path with no arrow. Matched words in the name and in the path use the same highlight as today's matches. The popup's existing scale includes the new rows and the divider.
- [ ] Status text is `Showing A+B=N` only when both groups are present, with no spaces around `+` or `=`. A single group keeps today's "N results" / "Showing the top N" wording.
- [ ] Keyboard and mouse activation of a real row is unchanged. Typing, Backspace, Esc, and arrows do what they do today.
- [ ] UI tests cover default, off, on, empty, direct-only, both groups, error from the deeper search (direct hits remain, no divider when the deeper group is empty), and the click that flips the switch. State-level tests. No new UI-driver framework.
- [ ] Track 2 steps for the owner are written in the ticket report: open a folder that contains a subfolder with a known file, type a word from that path, confirm the switch off hides it, turn the switch on, confirm the divider and the quieter path, press Up/Down across the divider, press Enter, press Esc, restart the app, confirm the switch stayed on.
- [ ] `dotnet build -p:Platform=x64 -warnaserror` and `dotnet test -p:Platform=x64` pass. No existing test is weakened. New tests fail before the screen exists and pass after.
- [ ] `/devils-advocate` review is written to `.scratch/subfolder-search/reviews/03.md` and the verdict is Clear.
