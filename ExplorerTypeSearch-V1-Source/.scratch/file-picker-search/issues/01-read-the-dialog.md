# 01 — Read the dialog without changing what the owner sees

**What to build:** Nothing new appears. The app can tell a real Open or Save window from a "Save changes?" box, a Properties window, and the file-name box, and it can read the folder that Open or Save window is showing. If it cannot tell, it does nothing. Typing in Explorer is unchanged. An Open or Save window still jumps to the last Explorer folder when search is not open.

**Blocked by:** None — can start immediately.

**Status:** ready-for-agent

**Spec:** `ExplorerTypeSearch-V1-Source/docs/File-Dialog-Search-Spec.md` sections 4.1, 4.2, 5, and 8 (Phase 0). This ticket is the spike. No search session starts. Dialogs stay fail-closed.

**Module:** Fitting the list inside a resized window is already `PopupPlacement`, applied by `PositionNearExplorer`. This ticket does not add placement code. A later ticket passes the picker window into that module. Do not start a second placement function.

**How to build:** Follow `/clean-maintainable-code` and `/comprehensive-test-coverage` for this ticket. After the implementation is claimed done, run `/devils-advocate` on the diff and the test output, not on the summary. Write that review to the path in the last criterion. A Fix-first verdict blocks the next ticket. A Stop verdict ends the job.

**Out of scope:** Showing the popup, fitting it to the dialog, Enter placing a file, Open/Save search the owner can type. Those are tickets 02 and 03.

- [ ] The working tree at the start is the current app, including uncommitted work and the shipped subfolder search. Do not revert, stash, or clean it. Record the starting commit hash in the review file.
- [ ] A pure eligibility table, tested without a live dialog, covers picker kind, focus control, and folder presence. The file-name box, address bar, file-type box, buttons, a title containing `?`, Properties, and anything that is not a file picker are not eligible. Unknown focus is not eligible. `?` confirmation boxes are not eligible.
- [ ] The folder read reuses the shell chain the app already uses for Explorer. It is proven on a live Notepad Open or Save window, or the ticket stops. A failed read does not start a session.
- [ ] Focus is read with Win32, not UI Automation. The file list is eligible. The file-name box is not.
- [ ] Explorer search, the Include-subfolders switch, and Quick Switch tests still pass. No existing test is deleted, skipped, or weakened.
- [ ] `dotnet build -p:Platform=x64 -warnaserror` and `dotnet test -p:Platform=x64` pass. New tests fail before the policy exists and pass after. Track 2 is skipped because nothing on screen changed; say that.
- [ ] `/devils-advocate` review is written to `.scratch/file-picker-search/reviews/01.md` and the verdict is Clear. If the live folder read cannot be proven, the verdict is Stop.
