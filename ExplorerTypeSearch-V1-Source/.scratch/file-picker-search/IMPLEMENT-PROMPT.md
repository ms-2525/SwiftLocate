Implement search inside Windows Open and Save windows end to end. You are the implementer. Do not ask me technical questions. I am a non-coder. The product I already use must keep working. This includes Explorer search and the Include-subfolders switch.

Work in this repo only:

`C:\Users\mayan\CascadeProjects\Search Windows Explorer`

The app code is in `ExplorerTypeSearch-V1-Source`. Read, in this order, before you edit anything:

1. `C:\Users\mayan\.agents\skills\clean-maintainable-code\SKILL.md`
2. `C:\Users\mayan\.agents\skills\comprehensive-test-coverage\SKILL.md`
3. `C:\Users\mayan\.agents\skills\devils-advocate\SKILL.md`
4. `ExplorerTypeSearch-V1-Source\AI_LEDGER.md` and `ExplorerTypeSearch-V1-Source\AGENTS.md`
5. `ExplorerTypeSearch-V1-Source\docs\File-Dialog-Search-Spec.md`
6. The tickets, in order, under `ExplorerTypeSearch-V1-Source\.scratch\file-picker-search\issues\`

## How to work

Do tickets 01, 02, 03, 04 in that order. Finish one completely before starting the next. A ticket is finished only when its acceptance criteria are true, the x64 build and the full test suite pass, and the devil's advocate review of that ticket says Clear.

After each ticket:

1. Stop editing.
2. Review that ticket by following `C:\Users\mayan\.agents\skills\devils-advocate\SKILL.md` against the diff and the test output. Do not review your own summary. Write the review to `ExplorerTypeSearch-V1-Source\.scratch\file-picker-search\reviews\NN.md`.
3. Verdict **Fix first**: fix every blocker, re-run the tests, and review again. Do not start the next ticket.
4. Verdict **Stop**: stop the whole job. Tell me in plain language what is unsafe. Leave dialogs unable to start a search.
5. Verdict **Clear**: you may start the next ticket.

## Locked choices (do not reopen)

- Search starts only when the file list of a native Open or Save window is active. The file-name box, address bar, file-type box, buttons, "Save changes?" boxes, and Properties never start a search.
- Results are files directly in the folder that window is showing. The Include-subfolders switch does not apply here.
- The list inside an Open or Save window uses the same fit I already have when I resize File Explorer. That fit is the existing PopupPlacement module, applied by PositionNearExplorer, with the picker window as the host. One pixel in from the bottom and right. Shrink when the window is smaller. Do not stretch when it is larger. Stay inside the screen's work area. Do not write a second placement function. Do not change how Explorer itself is fitted. Do not resize the picker.
- Enter on a file in Open highlights it. I still press Open.
- Enter on a folder steps the window into that folder.
- Enter on a file in Save puts that name in the file-name box. I still press Save.
- Enter never presses Open or Save and never launches the file.
- Delete during this search does not delete anything.
- If the app is not sure, it does nothing and the key goes to the dialog.

## Do not break the current app

The git working tree may already be dirty. That dirty tree is the current app, including subfolder search. Do not revert it, stash it, or git-clean it. Do not restore a file to the last commit to simplify. Build on the tree as it is.

Before the first edit, write the current commit hash into `reviews\00-baseline.md`. Do not commit unless I ask. Do not push.

Build and test only like this, from `ExplorerTypeSearch-V1-Source`:

`dotnet build -p:Platform=x64 -warnaserror`

`dotnet test -p:Platform=x64`

Never delete or weaken an existing test to get green. New tests must fail before the behaviour exists and pass after it.

When you launch the app, follow the ONE EXE RULE in `AGENTS.md`. The only exe I run is:

`ExplorerTypeSearch-V1-Source\src\ExplorerTypeSearch\bin\x64\Debug\net10.0-windows\win-x64\SwiftLocate.exe`

Stop every running SwiftLocate before you rebuild.

## When you are done

Reply in plain language. Say what I can try, the numbered click steps, what you checked, and what you could not check. If a live Open or Save window could not be tried, say that first and do not call the feature finished.
