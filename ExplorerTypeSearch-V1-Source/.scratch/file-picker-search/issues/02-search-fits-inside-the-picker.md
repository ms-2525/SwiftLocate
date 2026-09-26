# 02 — Typing in the file list shows a search that fits inside the picker

**What to build:** While the file list of a native Open or Save window is active, typing shows the usual search popup for the folder that window is showing, direct children only. The list fits that window the same way it already fits a resized File Explorer window: the existing `PopupPlacement` module, through the existing `PositionNearExplorer` path, with the picker window as the host. One pixel in from the bottom and right, shrink when the window is smaller, do not stretch when it is larger, and stay inside the monitor work area. The picker itself does not change size. Typing in the file-name box, the address bar, the file-type box, or on a button does nothing new. Enter does not choose a file yet.

**Blocked by:** 01 — Read the dialog without changing what the owner sees.

**Status:** ready-for-agent

**Spec:** `docs/File-Dialog-Search-Spec.md` sections 2, 4.3, 4.6, 4.7, user stories 27 and 28, and decision D8.

**Module:** This fit is not a new feature. It is `PopupPlacement` plus `PositionNearExplorer`, the module that already runs when File Explorer is resized. Pass the picker HWND into that path. Do not add a dialog placement function, a dialog-only inset, or a copy of the math. Do not change the Explorer rules inside `PopupPlacement`. Existing `PopupPlacement` tests stay the contract. Add a host-size case only when a small Open-window size is not already covered.

**How to build:** Follow `/clean-maintainable-code` and `/comprehensive-test-coverage` for this ticket. Placement math is the logic category and is already owned by `PopupPlacement` tests; do not re-test it as a second suite. After the implementation is claimed done, run `/devils-advocate` on the diff and the test output, not on the summary. The review must say whether a second placement copy was added. Write that review to the path in the last criterion. A Fix-first verdict blocks the next ticket. A Stop verdict ends the job.

**Out of scope:** Enter highlighting a file, stepping into a folder, or filling the Save file-name box (ticket 03). Subfolder search inside a dialog. Changing how Explorer itself is fitted. A new menu or a new saved setting.

- [ ] Eligible file-list typing starts a dialog session bound to that window and that folder. A folder change inside the dialog ends the session instead of searching the old folder. Match mode and max results are the ones already configured. The Include-subfolders switch is ignored: dialog results are direct children only.
- [ ] A dialog session places the popup only by calling `PositionNearExplorer` with the picker HWND, which calls `PopupPlacement`. There is no second placement function. Existing `PopupPlacement` tests still pass unchanged, including shrink, no-stretch, the 1px inset, and the work-area overlap.
- [ ] High-DPI stays on `ComputePhysical`. The picker does not get its own pixel path.
- [ ] The file-name box, address bar, buttons, a `?` confirmation, and Properties never open the popup. The first list keystroke still reaches the dialog once, same as Explorer. Delete and Shift+Delete do not delete a file. Esc closes the search and leaves the dialog as it was.
- [ ] Enter in this ticket only ends the search. It does not launch a file, does not press Open or Save, and does not write the file-name box.
- [ ] Quick Switch does not steer a dialog while a search session is active on it. With no search open, Quick Switch tests pass unchanged.
- [ ] If the folder cannot be read, or focus cannot be classified, the key goes to the dialog and no popup appears.
- [ ] UI state tests show the fitted size came from that module. No new UI-driver framework. Track 2 steps: open Notepad's Open window, click the file list, type, confirm the list sits inside the window the way it does in a resized Explorer window, make the window smaller than the list and confirm the list shrinks and stays inside, make it larger and confirm the list returns to its normal size without stretching, type in the file-name box and confirm no popup.
- [ ] `dotnet build -p:Platform=x64 -warnaserror` and `dotnet test -p:Platform=x64` pass. No existing test is weakened. New tests fail before the behaviour exists and pass after.
- [ ] `/devils-advocate` review is written to `.scratch/file-picker-search/reviews/02.md` and the verdict is Clear.
