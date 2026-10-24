Both earlier blockers are fixed. A Shift character is taken from the key that was actually held, not from the screen thread, and the backup listener can be started again without crashing the test run. The non-live suite that died before now finishes clean. This build is safe to keep.

**Verdict:** Clear

**Blocker 1 — shifted characters.** Fixed. The hook and the backup listener now record Ctrl, Alt, Win, and Shift with `GetAsyncKeyState` (`KeyboardHookService.cs:103`, `FileWindowListener.cs:216`). `Translate` uses those press-time flags and that same async down-state, and a set Shift flag forces the Shift key into the character lookup (`KeyboardHookService.cs:189-203`). It no longer asks the screen thread whether Shift is down. `KeyboardEventTests.Translate_PressTimeShift_ChangesTheCharacter_OnAnotherThread` checks that Shift+hyphen and plain hyphen are different characters when Shift is not held on the thread that does the lookup.

**Blocker 2 — collected window procedure.** Fixed. One static procedure, `ClassProc`, is kept for the life of the process (`KeyBackupListener.cs:29`). Dispose removes the window from the map and does not drop that procedure (`KeyBackupListener.cs:109-123`). `FileWindowListenerTests.Start_AfterDispose_InstallsAgain` starts a listener, disposes it, and starts another. The suite that previously aborted with "a callback was made on a garbage collected delegate" now completes.

**Regression scan.** The same non-live command was run again: `dotnet test -p:Platform=x64 -warnaserror --filter Category!=Live --nologo`. Result: Passed 1952, Failed 0, Skipped 0, Total 1952, exit 0. Warnings-as-errors did not fail the build. Ctrl, Alt, and Win still count as modified before a character is made, so those chords do not turn into letters. The ledger's latest "Last verified" sentence now says the keyboard hook is repaired through `FileWindowListener.Repair` on the listener thread.

Clear
