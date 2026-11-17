# 01 — Baseline: restore the rebuild, review phased-loading step 1, commit in two parts

**What to build:** The owner's double-click rebuild works again, the full gate is green, and the work already done is safely committed. There are two commits: the audit fixes, and DeepSeek's phased-loading step 1. Each commit is reviewed for what it contains.

**Blocked by:** None — can start immediately.

**Status:** ready-for-agent

- [ ] The deleted release rebuild script is restored from git (HEAD version). Two audit changes are then re-applied to it, and nothing else:
  - (a) the failure message says that steps finished before the failing one stay done, that a running copy may have been closed, and that the rebuild is safe to repeat;
  - (b) the program zip is written as `<name>.zip.partial`, read back, its entry count compared with the file count (throw on mismatch), and only then moved over the final name.
- [ ] The PowerShell parser reports 0 errors for the restored script. `Ledger_NamesOnlyExistingPaths` passes.
- [ ] Phased-loading step 1 is reviewed against `docs/Global-Search-Phased-Loading-Logic.md`:
  - the decision "skip Stage 2 when Stage 1 fills the list" uses the count of rows that truly match the typed words, never a count that includes Recent padding;
  - a test proves this: with 25 unrelated live Recent entries and a single name match, the path stage still runs and its rows appear.
- [ ] The full gate is green: build with `-p:Platform=x64 -warnaserror` and 0 warnings, then the full test run with 0 failures. Record the counts.
- [ ] There are two commits. Commit 1 holds the audit fixes, docs and tests, and names the audit IDs. Commit 2 holds phased-loading step 1 and names the sheet. Each commit builds and tests green on its own. Where a file holds both, commit 1 goes first and commit 2 holds the rest.
- [ ] There is no push yet, no tag, and no version change.
