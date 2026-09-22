# 02 — Typing in the file list shows a search that fits inside the picker

**What to build:** While the file list of a native Open or Save window is active, typing shows the usual search popup for the folder that window is showing, direct children only. The popup stays entirely inside that window. It uses the picker's current width and height as its ceiling. Its largest size is the size the owner already sees in Explorer. A smaller picker makes the popup narrower and shorter so it still fits. A larger picker does not stretch the popup. The popup sits flush in the picker's bottom-right corner. Moving or resizing the picker moves and resizes the popup with it, still inside. The picker itself does not change size. Typing in the file-name box, the address bar, the file-type box, or on a button does nothing new. Enter does not choose a file yet. Explorer's popup stays where it is today.

**Blocked by:** 01 — Read the dialog without changing what the owner sees.

**Status:** ready-for-agent

**Spec:** `docs/File-Dialog-Search-Spec.md` sections 2, 4.3, 4.6, 4.7, user stories 27 and 28, and decision D8. Placement math is a new pure function on the existing placement owner. The Explorer function and its tests stay as they are.

**Out of scope:** Enter highlighting a file, stepping into a folder, or filling the Save file-name box (ticket 03). Subfolder search inside a dialog. Changing Explorer placement. A new menu or a new saved setting.

- [ ] Eligible file-list typing starts a dialog session bound to that window and that folder. A folder change inside the dialog ends the session instead of searching the old folder. Match mode and max results are the ones already configured. The Include-subfolders switch is ignored: dialog results are direct children only.
- [ ] Placement tests, table-driven: picker larger than the popup keeps the normal size inside the bottom-right; picker smaller than the popup shrinks width and height so every edge is inside the picker; a sliver-sized picker never produces a negative size and never draws outside; moving the picker moves the popup by the same amount; Explorer placement cases from the existing tests still return the same numbers.
- [ ] High-DPI uses the existing physical-pixel path with the picker rectangle as the ceiling, not the monitor work area.
- [ ] The file-name box, address bar, buttons, a `?` confirmation, and Properties never open the popup. The first list keystroke still reaches the dialog once, same as Explorer. Delete and Shift+Delete do not delete a file. Esc closes the search and leaves the dialog as it was.
- [ ] Enter in this ticket only ends the search. It does not launch a file, does not press Open or Save, and does not write the file-name box.
- [ ] Quick Switch does not steer a dialog while a search session is active on it. With no search open, Quick Switch tests pass unchanged.
- [ ] If the folder cannot be read, or focus cannot be classified, the key goes to the dialog and no popup appears.
- [ ] UI state tests cover fitted, shrunk, and Explorer-unchanged. No new UI-driver framework. Track 2 steps: open Notepad's Open window, click the file list, type, confirm the popup is inside the window, resize the window smaller than the popup and confirm the popup shrinks and stays inside, resize it larger and confirm the popup returns to its normal size still inside, type in the file-name box and confirm no popup.
- [ ] `dotnet build -p:Platform=x64 -warnaserror` and `dotnet test -p:Platform=x64` pass. No existing test is weakened. New tests fail before the behaviour exists and pass after.
- [ ] `/devils-advocate` review is written to `.scratch/file-picker-search/reviews/02.md` and the verdict is Clear.
