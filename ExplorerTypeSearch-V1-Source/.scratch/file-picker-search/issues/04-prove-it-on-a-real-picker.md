# 04 — Prove it on a real Open and Save window

**What to build:** The owner can trust search inside Notepad's Open window and Notepad's Save window. The list stays at the right of that screen, resting on the taskbar, at that screen's DPI. Moving the file window does not move the list. File Explorer search still sits inside the Explorer window. The project notes match what the app does. Explorer search and Quick Switch still behave as they did before this feature.

**Blocked by:** 03 — Enter places the choice and never presses the button.

**Status:** ready-for-agent

**Spec:** `docs/File-Dialog-Search-Spec.md` sections 10 and 11, plus D8 as overridden on 2026-09-23. Update the notes in the same change so they describe the fixed taskbar corner, not a fit inside the file window.

**Module:** Placement math stays in `PopupPlacement`. Explorer still uses `Compute` / `PositionNearExplorer`. Open and Save use `ComputeTaskbarCorner`. Explorer resize-fit tests still pass.

**How to build:** Follow `/clean-maintainable-code` and `/comprehensive-test-coverage` for this ticket. After the implementation is claimed done, run `/devils-advocate` on the diff and the test output, not on the summary. The review must say whether the Open/Save list uses the work-area corner and whether Explorer fit was left alone. Write that review to the path in the last criterion. A Fix-first verdict blocks calling the feature done. A Stop verdict ends the job.

**Out of scope:** Office or browser pickers. Elevated dialogs are fail-closed, not a feature to force. Subfolder search inside dialogs. Raising any speed limit. Changing the Explorer fit rules.

- [x] Live Notepad Open: type in the file list, see matches from the folder the dialog is showing. The list sits at the right of that screen, resting on the taskbar. Move the dialog and confirm the list stays put.
- [x] Live Notepad Save: the same place. Typing in the file-name box never opens the popup. Enter on a file fills the file-name box and does not press Save. Enter on a folder steps in and leaves the file name alone.
- [ ] A "Save changes?" box and a Properties window never show the popup. Esc was checked and closed the list. Alt+Tab, clicking the file-name box while a search is open, and Everything not running were not driven.
- [ ] Quick Switch with no search open was not driven on a live Explorer window. A deeper file inside the dialog folder did not appear in the dialog list. Include-subfolders in Explorer was not clicked.
- [ ] If a live window cannot be driven in this session, say NOT checked. Do not fake a pass. An elevated dialog that Windows will not let the app write to fails closed; do not ask for administrator rights.
- [x] Docs and the ledger updated in the same change: dialog file-list search exists, Enter does not press Open or Save, the Open/Save list rests on the taskbar corner, and Explorer placement was not changed.
- [x] Full x64 build passed with 0 warnings. The suite was run twice. Each run had one live flake that passed when run alone (subfolder speed 3 ms over, then a slow Notepad open). The exe tried was `src\ExplorerTypeSearch\bin\x64\Debug\net10.0-windows\win-x64\SwiftLocate.exe`. It was closed after the try.
- [ ] `/devils-advocate` review is written to `.scratch/file-picker-search/reviews/04.md` and the verdict is Clear.
