Implement subfolder search end to end. You are the implementer. Do not ask me technical questions. I am a non-coder. I want the product I already use to keep working, and I want this switch added exactly as specified.

Work in this repo only:

`C:\Users\mayan\CascadeProjects\Search Windows Explorer`

The app code is in `ExplorerTypeSearch-V1-Source`. Read, in this order, before you edit anything:

1. `C:\Users\mayan\.agents\skills\clean-maintainable-code\SKILL.md`
2. `C:\Users\mayan\.agents\skills\comprehensive-test-coverage\SKILL.md`
3. `C:\Users\mayan\.agents\skills\devils-advocate\SKILL.md`
4. `ExplorerTypeSearch-V1-Source\AI_LEDGER.md` and `ExplorerTypeSearch-V1-Source\AGENTS.md`
5. `ExplorerTypeSearch-V1-Source\docs\Subfolder-Search-Spec.md`
6. The tickets, in order, under `ExplorerTypeSearch-V1-Source\.scratch\subfolder-search\issues\`

The picture to copy for the list is `ExplorerTypeSearch-V1-Source\prototype-subfolder-wireframe.html`.

## How to work

Do tickets 01, 02, 03, 04 in that order. Finish one completely before starting the next. A ticket is finished only when its acceptance criteria are true, the x64 build and the full test suite pass, and the devil's advocate review of that ticket says Clear.

After each ticket:

1. Stop editing.
2. Review that ticket by following `C:\Users\mayan\.agents\skills\devils-advocate\SKILL.md` against the diff and the test output. Do not review your own summary. Write the review to `ExplorerTypeSearch-V1-Source\.scratch\subfolder-search\reviews\NN.md`.
3. Verdict **Fix first**: fix every blocker, re-run the tests, and review again. Do not start the next ticket.
4. Verdict **Stop**: stop the whole job. Tell me in plain language what is unsafe. Leave the switch defaulting to off.
5. Verdict **Clear**: you may start the next ticket.

## Locked choices (do not reopen)

- Include subfolders is off until I turn it on, and the choice is remembered.
- On: direct files, then a divider, then deeper files with the extra path and no arrow. Half the result slots for each group. No slider. Depth is whatever Everything has indexed.
- If the deeper search fails, I still see the direct files.
- If any timed step is more than 50 ms slower with the switch on, the feature is not done. Do not raise that limit.
- Do not build search inside Open or Save windows. That is a different document.

## Do not break the current app

The git working tree is already dirty with other work that is part of the current app. Do not revert it, stash it, or git-clean it. Do not restore a file to the last commit to "simplify". Build on the tree as it is.

Before the first edit, write the current commit hash into `reviews\00-baseline.md`. Do not commit unless I ask. Do not push.

Build and test only like this:

`dotnet build -p:Platform=x64 -warnaserror`

`dotnet test -p:Platform=x64`

Run those from `ExplorerTypeSearch-V1-Source`. Never delete or weaken an existing test to get green. New tests must fail before the behaviour exists and pass after it.

When you launch the app, follow the ONE EXE RULE in `AGENTS.md`. The only exe I run is:

`ExplorerTypeSearch-V1-Source\src\ExplorerTypeSearch\bin\x64\Debug\net10.0-windows\win-x64\SwiftLocate.exe`

Stop every running SwiftLocate before you rebuild.

## When you are done

Reply in plain language. Say what I can try, the numbered click steps, what you checked, and what you could not check. If the speed numbers failed the 50 ms rule, say that first and do not call the feature finished.
