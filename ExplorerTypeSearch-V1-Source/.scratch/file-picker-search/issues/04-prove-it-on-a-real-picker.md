# 04 — Prove it on a real Open and Save window

**What to build:** The owner can trust search inside Notepad's Open window and Notepad's Save window, including a picker that is shorter or narrower than the normal popup. The project notes match what the app does. Explorer search and Quick Switch still behave as they did before this feature.

**Blocked by:** 03 — Enter places the choice and never presses the button.

**Status:** ready-for-agent

**Spec:** `docs/File-Dialog-Search-Spec.md` sections 10 and 11, plus D8. Update the notes in the same change so they do not still say dialogs never search, and so they do not claim the popup is clipped to the screen.

**Out of scope:** Office or browser pickers. Elevated dialogs are fail-closed, not a feature to force. Subfolder search inside dialogs. Raising any speed limit.

- [ ] Live Notepad Open: type in the file list, see matches from the folder the dialog is showing, popup fully inside the dialog. Shrink the dialog below the normal popup size and confirm the popup shrinks and stays inside. Enlarge it and confirm the popup returns to its normal size, still inside, without stretching to fill the dialog. Move the dialog and confirm the popup moves with it.
- [ ] Live Notepad Save: the same fit. Typing in the file-name box never opens the popup. Enter on a file fills the file-name box and does not press Save. Enter on a folder steps in and leaves the file name alone.
- [ ] A "Save changes?" box and a Properties window never show the popup. Esc, Alt+Tab, and clicking the file-name box end the search. Everything not running shows the same engine message as Explorer.
- [ ] Quick Switch with no search open still follows the last Explorer folder. Include-subfolders still works in Explorer and does not add deeper rows inside a dialog.
- [ ] If a live window cannot be driven in this session, say NOT checked. Do not fake a pass. An elevated dialog that Windows will not let the app write to fails closed; do not ask for administrator rights.
- [ ] Docs and the ledger updated in the same change: dialog file-list search exists, Enter does not press Open or Save, the popup fits inside the picker, Explorer placement is unchanged.
- [ ] Full x64 build and full test suite pass. The report names the exe launched, following the one-exe rule in `AGENTS.md`: `src\ExplorerTypeSearch\bin\x64\Debug\net10.0-windows\win-x64\SwiftLocate.exe`. Stop every running SwiftLocate before rebuilding.
- [ ] `/devils-advocate` review is written to `.scratch/file-picker-search/reviews/04.md` and the verdict is Clear.
