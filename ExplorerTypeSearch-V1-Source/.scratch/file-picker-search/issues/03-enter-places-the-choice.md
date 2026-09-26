# 03 — Enter places the choice and never presses the button

**What to build:** Enter on a search result puts that choice into the Open or Save window and closes the search. The owner still presses Open or Save. The app never presses that button and never launches the file.

In Open, Enter on a file highlights it in the list. Enter on a folder steps the window into that folder. In Save, Enter on a file writes that name into the file-name box. Enter on a folder steps into the folder and leaves the typed file name alone.

**Blocked by:** 02 — Typing in the file list shows a search that fits inside the picker.

**Status:** ready-for-agent

**Spec:** `docs/File-Dialog-Search-Spec.md` sections 4.4, 4.5, and decisions D1, D2, D3, D4. These four are locked. Grow the existing dialog navigator. Do not add a second writer for the same window.

**Module:** Do not touch placement. The list still fits through `PopupPlacement` and `PositionNearExplorer` only. Do not add a placement function while wiring Enter.

**How to build:** Follow `/clean-maintainable-code` and `/comprehensive-test-coverage` for this ticket. After the implementation is claimed done, run `/devils-advocate` on the diff and the test output, not on the summary. Write that review to the path in the last criterion. A Fix-first verdict blocks the next ticket. A Stop verdict ends the job.

**Out of scope:** Subfolder search inside dialogs. Changing what Enter does in Explorer. Pressing Open, Save, or the default button. Changing the resize-fit module.

- [ ] Open plus a file selects that file in the list and ends the session. Open plus a folder navigates into it and ends the session. Save plus a file writes only the file name into the file-name box and ends the session. Save plus a folder navigates and does not touch the file-name box.
- [ ] Tests prove a dialog session never calls the Explorer open path and never sends the Open/Save button. Explorer Enter still opens the file as it does today.
- [ ] The write is refused, and nothing is changed, when the dialog is gone, is not the foreground window, is no longer a file picker, or a write is already in progress. Failure is logged once, without the file name or the path, and is not retried.
- [ ] While a programmed Enter is in flight, the default button is parked on Cancel so Enter cannot confirm the dialog.
- [ ] Delete still does not delete. The file-name box still does not start a search. The popup still fits inside the picker after Enter on a folder, because the session has ended and the picker may show a new folder.
- [ ] Quick Switch with no search open is unchanged.
- [ ] `dotnet build -p:Platform=x64 -warnaserror` and `dotnet test -p:Platform=x64` pass. No existing test is weakened. New tests fail before the placement exists and pass after. Activation math is exhaustive across session kind, file versus folder, and missing file.
- [ ] Track 2 steps: Notepad Open, type, Enter on a file, confirm it is highlighted and the Open button was not pressed. Enter on a folder, confirm the window stepped in. Notepad Save, Enter on a file, confirm the name landed in the file-name box and Save was not pressed.
- [ ] `/devils-advocate` review is written to `.scratch/file-picker-search/reviews/03.md` and the verdict is Clear.
