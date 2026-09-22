# 01 — Today's search stays the same

**What to build:** With nothing new turned on, searching a folder still finds only the files sitting directly in that folder, in the same order, with the same popup as today. A saved settings file from before this change still loads. A direct-child result carries no extra folder path.

**Blocked by:** None — can start immediately.

**Status:** ready-for-agent

**Spec:** `ExplorerTypeSearch-V1-Source/docs/Subfolder-Search-Spec.md` sections 3 (OFF query) and 4 (modularity). The off path is a pass-through to today's search, one call, same query string.

**Out of scope:** The menu row, deeper results, the divider, status-line wording, the speed measurement, Open/Save search.

- [ ] The working tree at the start is the current app, including uncommitted edits. Do not revert, stash, or clean them. Record the starting commit hash in the review file.
- [ ] While the new switch is off (the default), the query string and the result list match today's direct-children search, including an old settings file that has no subfolder entry.
- [ ] A direct-child result has an empty extra path. Existing result comparisons still pass.
- [ ] `dotnet build -p:Platform=x64 -warnaserror` and `dotnet test -p:Platform=x64` pass. No existing test is deleted, skipped, or weakened.
- [ ] New tests for the off path fail before the wrapper exists and pass after it. Track 2 walkthrough is skipped because nothing on screen changed; say that in the ticket report.
- [ ] Exhaustive track for this ticket: saved-settings load (missing key, off, on stored but still off-behaviour until ticket 03). Logic of the deeper search waits for ticket 02. UI waits for ticket 03.
- [ ] `/devils-advocate` review is written to `.scratch/subfolder-search/reviews/01.md` and the verdict is Clear.
