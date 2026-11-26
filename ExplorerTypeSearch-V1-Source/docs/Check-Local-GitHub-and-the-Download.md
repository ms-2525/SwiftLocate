# Check that this PC, GitHub, and the download match

This guide is for SwiftLocate. It uses ordinary words first, then the exact commands that answer the question. You do not need to know Git already. Each command says what it does, what to look at, and what that result means.

Run the commands in PowerShell. Paste one command at a time. On this PC, `&&` between commands does not work.

Two folders matter:

| What | Path |
|---|---|
| The saved history (run `git` and `gh` here) | `C:\Users\mayan\CascadeProjects\Search Windows Explorer` |
| The program source and the build scripts | `C:\Users\mayan\CascadeProjects\Search Windows Explorer\ExplorerTypeSearch-V1-Source` |

Open PowerShell, then go to the history folder before any `git` or `gh` command:

```powershell
Set-Location "C:\Users\mayan\CascadeProjects\Search Windows Explorer"
```

You can also ask in chat: “check whether this PC, GitHub, and the download match.” The assistant should follow this document and fill in the checklist in section 8.

## The four things that are easy to mix up

These four are checked separately. Matching one of them does not prove the others match.

| Name in this guide | What it actually is for SwiftLocate |
|---|---|
| Latest save | The newest stored snapshot on the `main` line. On 26 September 2026 that save is `5b0af8f`. |
| Version label | A name stuck to one save, such as `v13.2.0`. A label does not move by itself when a newer save is made. |
| GitHub download | The zip files people download, `SwiftLocate-Release-v13.2.0-win-x64.zip` (the program to run) and `SwiftLocate-Dev-v13.2.0-win-x64.zip` (the diagnostics copy). Uploading a new save does not replace this file. |
| Program on this PC | The running copy in the Release `publish` folder. Building it does not upload it, and uploading it does not change the files on this PC. |

A save, a label, a download, and the program on this PC can each point at a different moment. This guide shows how to see which moment each one is on.

---

## 1. Purpose

Use this document whenever you need a straight answer to these questions:

1. Which save is in the project folder on this PC?
2. Which save is on GitHub?
3. Are this PC and GitHub the same?
4. If they differ, which saves are missing on which side, and which files are only on this PC?
5. What is the latest GitHub download, and what version label does it use?
6. Which save does that label point at?
7. Was the download built from the save we intended?
8. Is the program on this PC the same build as that download?
9. If something is behind, which one has to be updated: the folder, GitHub, the label, or the download?

“Up to date” means all of the following are true at the same time:

- The project folder has no unsaved edits.
- The newest save on this PC and the newest save on GitHub are the same save.
- The version label for the download points at that same save.
- The zip on GitHub is the zip that was built from that save, proven by its checksum.
- The program folder on this PC is that same zip, unpacked, or it was built from that same save and its checksum matches.

Until those are all checked, do not treat “latest save”, “v4”, and “the program I am running” as one thing.

---

## 2. Words used in this guide

**Project folder.** The files on this PC: `C:\Users\mayan\CascadeProjects\Search Windows Explorer`.

**Local project.** Those same files, as they are right now, including edits that have not been stored as a save yet.

**Git repository.** The project folder plus a hidden `.git` folder that remembers every stored snapshot. Deleting the project folder deletes that memory from this PC. GitHub still has the copy that was sent there.

**GitHub repository.** The copy of that history on GitHub: https://github.com/ms-2525/SwiftLocate . It is private. Only a signed-in account that has access can see it. On this PC that account is `ms-2525`.

**Commit, called a save in this guide.** One stored snapshot of the files. It has a long id (the hash), a date, and a message such as “Add Open and Save file-list search…”. A short id is the first seven characters, for example `5b0af8f`. The long id for that save is `5b0af8f84fd91da8b23d8a2b48e978a7f1f52579`. Either form is the same save.

**Branch, called a line of saves.** `main` is the only line this project uses. New saves are added to the end of `main`.

**Version.** For this project the public version is the label on the download, such as `v5.0.0`. The program file also carries an internal number `1.0.0`. That internal number does **not** change when the download is called v5. Do not compare `1.0.0` with `v5.0.0` and call that a mismatch. Read section 7 before judging the number inside the program.

**Tag, called a label.** A sticky name on one exact save. `v5.0.0` is a label. Making a new save does not move the label. Someone has to move it on purpose.

**GitHub Release, called the download page.** The page that offers the zip. SwiftLocate v13 is that page: https://github.com/ms-2525/SwiftLocate/releases/tag/v13.2.0 . The page and the zip are not the same as the newest save unless the label points at that save and the zip was built from it.

**Published app.** The zip, and the folder you get after unzipping it. SwiftLocate is not a single program file. `SwiftLocate_Release.exe` must stay in the folder with the other files, including `Everything64.dll`. A one-file copy crashes as soon as it starts. There is no installer and no separate app store.

**Working tree, called unsaved edits.** Files you have changed on this PC that are not part of a save yet. GitHub does not have those edits. A build made from unsaved edits can contain newer behavior than the last save.

**Remote.** Another copy of the history. For this project there is one remote.

**origin.** The name of that remote. Here, `origin` means https://github.com/ms-2525/SwiftLocate.git .

**Push.** Send saves from this PC to GitHub. Pushing saves does not upload a new zip.

**Pull.** Bring saves from GitHub into the folder on this PC.

**Fetch.** Look at GitHub and update this PC’s knowledge of it, without changing your files. Always fetch before deciding whether the two sides match. A comparison without a fetch can describe yesterday’s GitHub.

**Clone.** Download the GitHub history into a new folder. This is how a deleted folder is recreated. Clone does not download the Release zip by itself, and it does not recreate files that were never saved.

**Checkout.** Make the project folder show a chosen save or label. Checking out an old label changes the files in the folder to that older snapshot. Do not do that while you are trying to keep the latest work.

### A picture of one release

```text
program on this PC
    is built from one save
        that save is named by a label, such as v13.2.0
            that label is what the GitHub download page uses
                the page offers one zip
                    the zip’s checksum proves it is the intended file
```

If any arrow is unchecked, the chain is not proven.

---

## 3. What is on this PC

Go to the history folder (section 1), then run these.

### Which line, and whether GitHub is ahead or behind

```powershell
git status -sb
```

What it does: a one-line summary of the line of saves, plus any unsaved edits.

What to look at: the first line.

| First line | Meaning |
|---|---|
| `## main...origin/main` | This PC and the last-seen GitHub `main` are the same save. Fetch first (section 5) or this can be stale. |
| `## main...origin/main [ahead 1]` | This PC has 1 save that GitHub does not have yet. The number is how many. |
| `## main...origin/main [behind 2]` | GitHub has 2 saves that this PC does not have yet. |
| `## main...origin/main [ahead 1, behind 1]` | Each side has a save the other does not. They have split. |
| `## HEAD (no branch)` | The folder is parked on an old save or label, not on the moving `main` line. |

Lines under the first line are unsaved edits. No extra lines means there are no unsaved edits.

### The newest save on this PC

```powershell
git log -1 --format="hash %H%ndate %ci%nsubject %s"
```

What it does: prints the newest save in the folder.

What to look at:

- `hash` is the full save id. Record it.
- `date` is when that save was stored. The `+0530` is India time.
- `subject` is the sentence written when it was stored.

Example from 26 September 2026, after the label was moved:

```text
hash 5b0af8f84fd91da8b23d8a2b48e978a7f1f52579
date 2026-09-26 12:30:22 +0530
subject Record that the v4 download label points at this save.
```

The short id `5b0af8f` is the same save.

### The line name by itself

```powershell
git branch --show-current
```

What to look at: `main`. Any other name means the folder is not on the line that GitHub treats as current.

### Unsaved edits, file by file

```powershell
git status --porcelain
```

What it does: lists files that differ from the newest save. No output at all means the folder matches that save.

| Start of the line | Meaning |
|---|---|
| ` M` | A file Git already tracks was edited and not saved. |
| `A ` or `A` in the first column | A new file was staged (marked to go into the next save) but the save was not made yet. |
| ` D` | A tracked file was deleted and that deletion is not saved. |
| `??` | A new file Git does not track yet. It will not go to GitHub until it is saved on purpose. |
| `MM` | A file has both a staged change and a further unsaved edit. |

To see a short count of how large those edits are:

```powershell
git diff --stat
```

What it does: lists unsaved edits that are not staged, with how many lines changed. It does not list brand-new untracked files (`??`). Use `git status --porcelain` for those.

### The version number inside the project

The public version is the GitHub label (`v13.2.0`; the next one will be `v13.3.0`). The same number is kept in the program project file `<Version>`, which the rebuild script reads to name the zips.

The built program’s own number stays `1.0.0`. After the `+` sign, a build adds the save id that was current at the moment of the build. Section 7 shows how to read it. That id is evidence about the build. It is not the public version, and it can name an older save if the build included files that had not been stored yet.

### Saves on this PC that GitHub does not have

Fetch first so the numbers are about GitHub as it is now:

```powershell
git fetch origin
git status -sb
```

`[ahead N]` means N saves exist only on this PC. To list them:

```powershell
git log --oneline origin/main..HEAD
```

What it does: saves that are on this PC and not on GitHub. No output means there is nothing to push.

---

## 4. What is on GitHub

`git fetch origin` only updates this PC’s knowledge. It does not change your files and it does not upload anything.

### The current line and its newest save

```powershell
git fetch origin
git log -1 --format="hash %H%ndate %ci%nsubject %s" origin/main
```

What it does: prints the newest save on GitHub’s `main` line.

`origin/main` means “GitHub’s main, as just fetched.” `HEAD` or `main` with no `origin/` means “this PC.”

This project’s current line is `main`. There is no second line to check.

### Which side is missing which saves

```powershell
git rev-list --left-right --count HEAD...origin/main
```

What it does: prints two numbers.

| Output | Meaning |
|---|---|
| `0` then `0` | Same save on both sides. |
| `1` then `0` | This PC has 1 save that GitHub does not. |
| `0` then `2` | GitHub has 2 saves that this PC does not. |
| `1` then `1` | Each side has a different save. History has split. |

List the actual saves, not just the count:

```powershell
git log --oneline HEAD..origin/main
```

Saves on GitHub that this PC does not have. No output means GitHub has nothing extra.

```powershell
git log --oneline origin/main..HEAD
```

Saves on this PC that GitHub does not have. No output means this PC has nothing extra.

If both commands print rows, read both lists. That is the exact difference. “They are different” is not enough.

### Labels on GitHub

```powershell
git fetch origin --tags
git ls-remote --tags origin
```

What it does: lists labels on GitHub and the save id each label is stuck to.

Example shape (the id is whatever save the label is stuck to; for this project it must equal `origin/main`):

```text
this save id must equal origin/main    refs/tags/v13.2.0
```

The long id must be identical to `origin/main` if that label is meant to mean “the latest save.” Older labels were removed on 17/11/2026 and again on 26/11/2026, so `v13.2.0` is the only label. When a newer one is published, the older label and its zips are removed in the same way. The `v13.2.0` label was moved forward onto the notes-only save that follows the build commit `ea8943d`, so `git log --oneline v13.2.0..origin/main` now prints nothing. (Moving a label is allowed only onto the built save or a later save that changed notes and not program files.)

### How far a label is behind the newest save

```powershell
git log --oneline v13.2.0..origin/main
```

What it does: saves that are on GitHub’s `main` but are not the save named `v13.2.0`.

No output means the label is on the newest save. Each printed line is one save the label does not include. Replace `v13.2.0` with whatever `gh release list` shows as the latest label.

---

## 5. Are this PC and GitHub the same?

Do these in order. Do not skip the fetch.

```powershell
Set-Location "C:\Users\mayan\CascadeProjects\Search Windows Explorer"
git fetch origin --tags
git status -sb
git rev-list --left-right --count HEAD...origin/main
git status --porcelain
```

### How to read the combination

| What you see | Are the files in sync? | What “in sync” requires next |
|---|---|---|
| First line `## main...origin/main`, counts `0 0`, and porcelain prints nothing | Yes. The folder and GitHub’s `main` are the same save, with no unsaved edits. | Still check the label and the zip (sections 6 and 7). |
| `[ahead N]`, counts start with a number other than 0 | No. This PC has saves GitHub lacks. | Those saves need to be pushed before GitHub can match. |
| `[behind N]`, the second count is not 0 | No. GitHub has saves this PC lacks. | This PC needs those saves brought down (`git pull`) before the folder matches GitHub. |
| `[ahead N, behind M]`, both counts are not 0 | No. The histories have split. | Do not guess. List both `git log` directions from section 4 and decide which side to keep. Do not force one side over the other. |
| Porcelain prints any lines | No, even if the counts are `0 0`. | The newest save matches, but this PC has edits that were never stored. GitHub does not have them. A program built now would not match the last save. |
| `HEAD (no branch)` and the hash equals some old label | The files match that old label, not necessarily GitHub’s newest save. | The histories are not “the same line.” The folder was switched onto an old snapshot. |

### Same files, different history

Counts `0 0` plus an empty porcelain list means the stored files and the history match.

These are different situations that can look similar:

- Porcelain is empty, but `HEAD` and `origin/main` differ. The folder is sitting on another save. Compare the two hashes from section 3 and section 4.
- Porcelain has lines, but a quick look at the app “seems the same.” The unsaved lines are still a real difference. Read `git diff --stat`.
- The hashes match, but the label `v13.2.0` points somewhere else. The folder and GitHub’s code match each other. The download label does not. That is section 6, not a failure of this section.

Pushing and pulling are how the two sides are made the same. This document does not tell you to push or pull on your own during a check. A check only reports the numbers. Updating is a separate decision.

---

## 6. The download page and the label

The download page is not the newest save. The label is a name pinned to one save. The zip is a file attached to that page.

### What is the latest download?

```powershell
gh release list --repo ms-2525/SwiftLocate
```

What it does: lists download pages. The first line is the one GitHub calls latest.

On 26 September 2026 the first line was SwiftLocate v4, label `v4.0.0`. On 28 September 2026 the first line was SwiftLocate v5, label `v5.0.0`, and the v4 download was removed. On 11 October 2026 the first line was SwiftLocate v6, label `v6.0.0`, and the v5 download was removed. On 24 October 2026 the only download page was SwiftLocate v9, label `v9.0.0`, and the v8 page was removed. Later the same day the only download page was SwiftLocate v10, label `v10.0.0`, and the v9 page was removed. On 26 October 2026 the only download page is SwiftLocate v11, label `v11.0.0`, and the v10 page was removed. Older labels may still exist as names in the history and have no zip.

Details of that page:

```powershell
gh release view v13.2.0 --repo ms-2525/SwiftLocate --json tagName,targetCommitish,assets
```

What to look at:

- `tagName` is the label, `v13.2.0`.
- `targetCommitish` is often the word `main`. That only means “whatever `main` was when you look,” if the label was later moved onto `main`. Do not stop there. Resolve the label itself:

```powershell
git fetch origin --tags
git log -1 --format="hash %H%ndate %ci%nsubject %s" v13.2.0
```

That hash is the save the label points at. Compare it, character for character, with `origin/main` from section 4.

| Comparison | Meaning |
|---|---|
| The two hashes are identical | The download label points at the newest save. |
| `git log --oneline v13.2.0..origin/main` prints rows | The label is behind. Those rows are the saves missing from the label. The zip was not rebuilt just because those saves exist. |
| The label hash is newer than you expected | Someone moved the label forward. Confirm the zip checksum in section 7 still belongs to that save. |

### Does the page contain the intended code?

The page contains a zip, not the source files. “The release contains the intended code” means:

1. The label’s hash is the save you intended to ship.
2. The zip’s checksum is the checksum recorded when that zip was built from that save.
3. You did not edit program files after the build and then forget to rebuild.

A label moved onto a later save does not change the bytes inside the zip. Section 7 is the check for the bytes.

---

## 7. The program and the zip

SwiftLocate’s published form is a folder inside a zip. The GitHub file is `SwiftLocate-Release-v13.2.0-win-x64.zip` (the next one will be `SwiftLocate-Release-v13.3.0-win-x64.zip`, same pattern `SwiftLocate-Release-v<version>-win-x64.zip`; a `SwiftLocate-Dev-v<version>-win-x64.zip` goes with it). After unzip, `SwiftLocate_Release.exe` stays in that folder with every other file. Moving only the exe out of the folder produces a program that will not run.

The copy on this PC that matches the finished v13 release is:

`ExplorerTypeSearch-V1-Source\src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\`

The login shortcut should point at `SwiftLocate_Release.exe` inside that folder. The rebuild script (`scripts\Rebuild-SwiftLocate.ps1`, or the command file beside it) stops the running program, publishes a fresh Release copy through `scripts\Build-Release.ps1` and a Debug dev copy through `scripts\Build-Dev.ps1`, retargets the login shortcut to the Release exe, deletes every other exe copy, writes both repo-root zips, `SwiftLocate-Release-v<version>-win-x64.zip` and `SwiftLocate-Dev-v<version>-win-x64.zip`, from the publish folders, and finally starts the Release program (owner request 2026-11-20; it was publish-only per 2026-10-11 until then). Rebuilding again makes a new folder that will not match the v13 zip byte-for-byte — compare against the zip only before you rebuild, and re-record the fingerprint after you rebuild, because the zip has been rewritten.

### The number inside the program

```powershell
$dll = "C:\Users\mayan\CascadeProjects\Search Windows Explorer\ExplorerTypeSearch-V1-Source\src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Release.dll"
[System.Diagnostics.FileVersionInfo]::GetVersionInfo($dll).ProductVersion
(Get-Item $dll).LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss")
```

What it does: reads the version baked in at build time, and the file’s clock time.

What you will see: `1.0.0` plus a save id, for example `1.0.0+5db9aafcb95492f02323b344e9f8e3d7b0dfe768`.

How to read it:

- `1.0.0` is the internal number. It is not `v6.0.0`. Seeing `1.0.0` on a v6 download is expected.
- The id after `+` is the newest **stored** save at the moment the build started.
- If program files had been edited but not stored yet, the program contains those edits, while the id still names the older save. The id is then a clue, not a proof.
- A later save that only changes a note, such as `AI_LEDGER.md`, does not change the program. The id inside the program will still name the save that was current when it was built.

### The zip’s checksum

The checksum is a fingerprint of the whole zip. If the fingerprint matches, the file is the same file. This is the proof that the download on GitHub is the intended zip.

GitHub’s fingerprint for the current download:

```powershell
gh release view v13.2.0 --repo ms-2525/SwiftLocate --json assets --jq ".assets[] | {name,size,digest}"
```

On 26 November 2026 the recorded files are:

| Item | Value |
|---|---|
| File | `SwiftLocate-Release-v13.2.0-win-x64.zip` |
| Size | `90740016` bytes |
| Fingerprint | `sha256:08304ce83b67dd5a52cdefbc05f03cf3c277bac4e3156ab2de1315fef5b6e077` |
| File | `SwiftLocate-Dev-v13.2.0-win-x64.zip` |
| Size | `90786975` bytes |
| Fingerprint | `sha256:713fc344fd150bad6f9e78037c770653c2cf4938bd30ee973c04897522c47323` |

To check a zip you already have:

```powershell
Get-FileHash "C:\path\to\SwiftLocate-Release-v13.2.0-win-x64.zip" -Algorithm SHA256
```

Ignore capital letters. The fingerprint must match `08304ce83b67dd5a52cdefbc05f03cf3c277bac4e3156ab2de1315fef5b6e077` for this v13.2.0 Release file. Any other fingerprint is a different zip, even if the name is the same. The older fingerprints are in the snapshots below.

### What was true for the v4 zip

Recorded so a later check has something to compare. This is a snapshot of 26 September 2026, not a live value. Re-run the commands before trusting it on a later day.

| Fact | Value |
|---|---|
| Zip built | 26 September 2026, about 12:01 India time |
| Id inside `SwiftLocate.dll` | `1.0.0+c9185966e901ea7f55f2c96c45cad5a26aad1f16` |
| Why that id is older than the label | The Open and Save files were not stored as a save yet when the zip was built. The program contains them. The id names the previous save. |
| Save that stored those program files | `91afca8` at 12:11, “Add Open and Save file-list search, with the file-type filter and the folder path above the box.” |
| Save the label was moved to | `5b0af8f` at 12:30, “Record that the v4 download label points at this save.” |
| What `5b0af8f` added after the build | One sentence in `AI_LEDGER.md`. That note is not inside the program. |
| Program files changed after the build | None. No program source file is newer than the built program. |

So for this v4 zip: the download label and GitHub’s newest save match (`5b0af8f`). The zip matches the program code in that save. The id inside the program is the earlier id `c918596…`, for the reason in the table. That older id is not, by itself, proof that the zip is stale. The v4 zip is no longer on the download page.

### What was true for the v5 zip

Recorded so a later check has something to compare. This is a snapshot of 28 September 2026, not a live value. Re-run the commands before trusting it on a later day.

| Fact | Value |
|---|---|
| Zip built | 28 September 2026, 15:16 India time |
| Public label | `v5.0.0`, page SwiftLocate v5 |
| Save the label points at | `073b5be57ef47ae90d2ee59e8c925b10fbdb8e5c`, 2026-09-28 15:13 +0530, “Leave hidden files out of search, including Documents' My Music, My Pictures, and My Videos.” |
| Id inside `SwiftLocate.dll` | `1.0.0+073b5be57ef47ae90d2ee59e8c925b10fbdb8e5c` |
| Why that id matches the label | The folder was clean when the Release folder was built. No program file was edited after that build. |
| Zip | `SwiftLocate-v5.0.0-win-x64.zip`, 80994874 bytes, sha256 `b30f486a5b9fcc91101ccf46b601c5941f39162fb9856a74d0e0daa93025ddbd` |
| Program file time | 2026-09-28 15:16:47 |

### What was true for the v6 zip

Recorded so a later check has something to compare. This is a snapshot of 11 October 2026, not a live value. Re-run the commands before trusting it on a later day.

| Fact | Value |
|---|---|
| Zip built | 11 October 2026, 10:46 India time |
| Public label | `v6.0.0`, page SwiftLocate v6 |
| Save the label points at | `5db9aafcb95492f02323b344e9f8e3d7b0dfe768`, 2026-10-11 10:42 +0530, “Keep an Open/Save window beside the folder panel however late an app moves it back.” |
| Id inside `SwiftLocate.dll` | `1.0.0+5db9aafcb95492f02323b344e9f8e3d7b0dfe768` |
| Why that id matches the label | Every program file was committed as `5db9aaf` before the build, and no program file was edited after that build. |
| Zip | `SwiftLocate-v6.0.0-win-x64.zip`, 81020395 bytes, sha256 `6d45b4314dcc0b038b8655fb5200a5bfab197263d4054e0a3590c192fb953475` |
| Program file time | 2026-10-11 10:45:48 |

### What was true for the v9 zip

Recorded so a later check has something to compare. This is a snapshot of 24 October 2026, not a live value. Re-run the commands before trusting it on a later day.

| Fact | Value |
|---|---|
| Zip built | 24 October 2026, 16:00 India time |
| Public label | `v9.0.0`, page SwiftLocate v9 |
| Save the label points at | `886b3a096d7a3561413ba7c485656922ba42e1c1`, 2026-10-24 15:58 +0530, “Read the open folder for a normal search and keep typing alive on its own thread.” |
| Id inside `SwiftLocate_Release.dll` | `1.0.0+886b3a096d7a3561413ba7c485656922ba42e1c1` |
| Why that id matches the label | The Release folder was built after that save, and no program file was edited after that build. |
| Zip | `SwiftLocate-v9.0.0-win-x64.zip`, 81006407 bytes, sha256 `9dd2f234ac5ae59d18a7fdba63f191035eaaf0fc032ed6cb235162bb458a8d28` |
| Program file time | 2026-10-24 16:00:30 |
| Other download pages | Removed. v8 was the only older page, and it was deleted. |

### What was true for the v10 zip

Recorded so a later check has something to compare. This is a snapshot of 24 October 2026, not a live value. Re-run the commands before trusting it on a later day.

| Fact | Value |
|---|---|
| Zip built | 24 October 2026, 18:20 India time |
| Public label | `v10.0.0`, page SwiftLocate v10 |
| Save the label points at | `f596124d5c2c04ae0ffe55bc96dd71095f10616f`, 2026-10-24 18:19 +0530, “Keep search listening for a file window that was already open.” |
| Id inside `SwiftLocate_Release.dll` | `1.0.0+f596124d5c2c04ae0ffe55bc96dd71095f10616f` |
| Why that id matches the label | The Release folder was built after that save, and no program file was edited after that build. |
| Zip | `SwiftLocate-v10.0.0-win-x64.zip`, 81007245 bytes, sha256 `97a203e2f519e18171acee553cd540e83b064e9f6a285f15da55ead3acd235a2` |
| Program file time | 2026-10-24 18:20:45 |
| GitHub digest | `sha256:97a203e2f519e18171acee553cd540e83b064e9f6a285f15da55ead3acd235a2` |
| Other download pages | Removed. v9 was the only older page, and it was deleted. |

### What was true for the v11 zip

Recorded so a later check has something to compare. This is a snapshot of 26 October 2026, not a live value. Re-run the commands before trusting it on a later day.

| Fact | Value |
|---|---|
| Zip built | 26 October 2026, 22:08 India time |
| Public label | `v11.0.0`, page SwiftLocate v11 |
| Save the label points at | `9d5fce5150cabca9c7de91f2a628bc4bff975502`, 2026-10-26 22:03 +0530, “Fill result-row icons twice as fast after typing pauses.” |
| Id inside `SwiftLocate_Release.dll` | `1.0.0+9d5fce5150cabca9c7de91f2a628bc4bff975502` |
| Why that id matches the label | The Release folder was built after that save, and no program file was edited after that build. |
| Zip | `SwiftLocate-v11.0.0-win-x64.zip`, 81007222 bytes, sha256 `fd6c7a36a4514358c85dcd6752e9d4a42360ceb2f01e13c8159e526221e484af` |
| Program file time | 2026-10-26 22:07:48 |
| GitHub digest | `sha256:fd6c7a36a4514358c85dcd6752e9d4a42360ceb2f01e13c8159e526221e484af` |
| Other download pages | Removed. v10 was the only older page, and it was deleted. |

### When the program on this PC is older than GitHub

The program is older than the project when any of these is true:

- Program source files (`.cs`, `.xaml`, the project file) are newer than `SwiftLocate_Release.dll` in the publish folder.
- `origin/main` has saves that change program files, and the publish folder was not rebuilt after those saves.
- The zip fingerprint on GitHub is not the fingerprint recorded for the build you intended.

Notes and this guide can change without a new program. A change to program source requires a new build before the program can match.

### What to write down for every future download

Before calling a download finished, record one row:

| Field | Where it comes from |
|---|---|
| Public version | The label, such as `v4.0.0` |
| Save id the label points at | `git log -1 --format=%H v13.2.0` |
| Save message and date | the same command as section 3 |
| Zip file name and size | `gh release view` |
| Zip fingerprint | the `sha256` from that command, confirmed with `Get-FileHash` on the file that was uploaded |
| Id inside `SwiftLocate.dll` | section 7 |
| Time the dll was written | section 7 |
| Whether any program file was edited after that time | compare file times, as in the final procedure |

Store that row in this document, or in the release notes, at the time of the upload. Later, the row is how the zip is traced back to a save.

Recommended order for the next upload, so the id inside the program matches the label:

1. Store the program edits as a save and push that save.
2. Build the Release folder only after that save exists.
3. Read the id inside `SwiftLocate.dll` and confirm it is that save.
4. Zip the publish folder. Do not zip a lone exe. (`log.md` no longer lands beside the exe — single home `%LocalAppData%\SwiftLocate\log.md` — so there is nothing to leave out.)
5. Upload the zips to the next label (`v13.2.0` is the current one; the next will be `v13.3.0`). Point the label at that same save. `v13.2.0` is the current download.
6. Remove the previous zip from the download page so only one download remains.
7. Write the checksum row before deleting the local copy of the zip.

---

## 8. Checklist

Copy this table once per check. Fill “Current value” from the commands. Fill “Expected value” only from a decision you have already made (“we intend the download to be the newest `main` save”) or from the written row in section 7. “Same?” is Yes only when the two values are identical.

| Item | Current value | Expected value | Same? |
|---|---|---|---|
| Local line | `git branch --show-current` | `main` | |
| Local save | full hash, date, and message from section 3 | the intended save | |
| Unsaved edits | `git status --porcelain` (empty, or the file list) | empty | |
| GitHub line | `origin/main` | `main` | |
| GitHub save | full hash from section 4 | same as the local save | |
| Counts | the two numbers from section 5 | `0` and `0` | |
| Latest label | `gh release list` first line, then `git log -1` on that label | the intended label, on the intended save | |
| Latest download | zip name, size, fingerprint | the row recorded in section 7 for that label | |
| Label’s save | hash of the label | hash of `origin/main`, if the download is supposed to be the newest save | |
| Id inside the program | `ProductVersion` from section 7 | the save the zip was built from, knowing the v4 exception in section 7 | |
| Program file time | dll time from section 7 | not older than the last program-file save you intended to ship | |

Worked example, filled on 26 September 2026 after the v4 label was moved. Re-run the commands before reusing these cells.

| Item | Current value | Expected value | Same? |
|---|---|---|---|
| Local line | `main` | `main` | Yes |
| Local save | `5b0af8f84fd91da8b23d8a2b48e978a7f1f52579`, 2026-09-26 12:30 +0530, “Record that the v4 download label points at this save.” | that save | Yes |
| Unsaved edits | none | empty | Yes |
| GitHub line | `main` | `main` | Yes |
| GitHub save | same hash as local | same as local | Yes |
| Counts | `0` `0` | `0` `0` | Yes |
| Latest label | `v4.0.0` on that same hash | `v4.0.0` on that hash | Yes |
| Latest download | `SwiftLocate-v4.0.0-win-x64.zip`, 73805088 bytes, sha256 `cc9f22d4792d8c17a2c5f3d40f8fda38012c0398b90c94d0e6a8beb6f5ea95ab` | that fingerprint | Yes |
| Label’s save | `5b0af8f…` | newest `main` | Yes |
| Id inside the program | `1.0.0+c9185966e901ea7f55f2c96c45cad5a26aad1f16` | explained in section 7: the build id is older because the Open and Save files were stored after the build; the program files match save `91afca8`, and `5b0af8f` only changed a note | Yes, with that note |
| Program file time | 2026-09-26 12:01 | before the note-only save, after the program files | Yes |

Worked example, filled on 28 September 2026 when v5 was published. Re-run the commands before reusing these cells. The label stays on the save that was built.

| Item | Current value | Expected value | Same? |
|---|---|---|---|
| Local line | `main` | `main` | Yes |
| Local save | `073b5be57ef47ae90d2ee59e8c925b10fbdb8e5c`, 2026-09-28 15:13 +0530, “Leave hidden files out of search, including Documents' My Music, My Pictures, and My Videos.” | that save | Yes |
| Unsaved edits | none | empty | Yes |
| GitHub line | `main` | `main` | Yes |
| GitHub save | same hash as local | same as local | Yes |
| Counts | `0` `0` | `0` `0` | Yes |
| Latest label | `v5.0.0` on that same hash | `v5.0.0` on that hash | Yes |
| Latest download | `SwiftLocate-v5.0.0-win-x64.zip`, 80994874 bytes, sha256 `b30f486a5b9fcc91101ccf46b601c5941f39162fb9856a74d0e0daa93025ddbd` | that fingerprint | Yes |
| Label’s save | `073b5be…` | the save that was built | Yes |
| Id inside the program | `1.0.0+073b5be57ef47ae90d2ee59e8c925b10fbdb8e5c` | the same save | Yes |
| Program file time | 2026-09-28 15:16:47 | the publish time | Yes |

---

## 9. How to keep a download traceable

Use one chain and do not skip a link:

```text
zip checksum
  → download page (SwiftLocate v13)
    → label (v13.2.0)
      → one save id
        → the files in that save
```

Rules that keep the chain true:

- One download page is the latest. The previous zip is removed when a new one is published, so an old file cannot be mistaken for the new one.
- The current public version is v13 (`v13.2.0`); the next one will be `v13.3.0`, with zips named `SwiftLocate-Release-v13.3.0-win-x64.zip` and `SwiftLocate-Dev-v13.3.0-win-x64.zip`. `v13.2.0` is the current download.
- The label is moved only onto the save that was built, or onto a later save that changed notes and not program files. If program files change, build again and then move the label.
- The checksum is written down in section 7 at upload time.
- Pushing `main` does not publish a zip. Building a folder does not publish a zip. The zip is a separate upload.
- The internal `1.0.0` is left as it is. The public version stays on the label.

---

## 10. If the project folder is deleted

GitHub can restore every file that was stored in a save and pushed. It cannot restore the rest. Read section 11 before you assume the new folder is a complete computer.

### What comes back

- Program source, tests, docs, and scripts that were pushed.
- The history of saves, including old labels.
- The download zip, from the GitHub download page, as long as that page was not deleted.

### What does not come back from the clone

- Edits that were never stored, or saves that were never pushed.
- `bin\`, `obj\`, and the `publish\` folder. Those are rebuilds, not source. They are left out of Git on purpose.
- `Everything64.dll` in `src\ExplorerTypeSearch\Native\`. It is left out of Git. The script below downloads it again.
- Settings at `%LocalAppData%\SwiftLocate\settings.json` (Include subfolders, result limit, popup size).
- The login shortcut in the Startup folder.
- `log.md` beside a built program.
- This PC’s GitHub sign-in. That lives in Windows, not in the project.
- The Everything app itself. SwiftLocate only talks to it.

### Restore steps

1. Install Git for Windows from https://git-scm.com/download/win if `git` is not found.
2. Install GitHub CLI from https://cli.github.com/ if `gh` is not found. Sign in with `gh auth login` using the account that can see the private repository. On this PC that account is `ms-2525`.
3. Install the .NET 10 SDK from https://dotnet.microsoft.com/download/dotnet/10.0 . In a new PowerShell window, `dotnet --version` should print a version that starts with `10.`.
4. Install Everything 64-bit from its publisher, with **Install Everything Service** turned on. Everything Lite will not work.
5. Clone into a new folder. This creates a folder named `SwiftLocate` in whatever folder you are in:

```powershell
Set-Location "C:\Users\mayan\CascadeProjects"
git clone https://github.com/ms-2525/SwiftLocate.git
Set-Location "C:\Users\mayan\CascadeProjects\SwiftLocate"
```

The old path was `Search Windows Explorer`. The new folder can use another name. After a clone, run later `git` commands in that new folder.

6. Confirm you received the newest line, not an old label:

```powershell
git status -sb
git log -1 --format="hash %H%ndate %ci%nsubject %s"
git rev-parse origin/main
```

The first hash and `origin/main` must match. The first line of `git status -sb` should be `## main...origin/main`.

7. Only if you deliberately need an old download’s source, check out that label. This changes the files to the older save. Skip this step for normal work.

```powershell
git checkout v13.2.0
```

To return to the newest line afterwards:

```powershell
git checkout main
```

8. Put Everything’s library back. From the inner project folder:

```powershell
Set-Location "C:\Users\mayan\CascadeProjects\SwiftLocate\ExplorerTypeSearch-V1-Source"
powershell -ExecutionPolicy Bypass -File scripts\Get-EverythingSdk.ps1
```

9. Build the ship folder:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\Build-Release.ps1
```

The program appears at:

`src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Release.exe`

10. Confirm the restored source matches GitHub, using section 5. Then read the id inside the new program, using section 7. A fresh build’s id should be the save you checked out, because the folder was clean.
11. Start the program from that publish folder. Open a File Explorer window and type a few letters. The search panel should appear.
12. Later edits are stored and sent from the clone folder with the same save-and-push steps as before. A push updates GitHub’s source. It still does not replace the zip.

There is no `.env` file and no API key in this project. Nothing in the clone step asks you to paste a secret into a file.

---

## 11. If this computer is lost

Keep enough outside this PC that another Windows 64-bit PC can rebuild SwiftLocate.

| Keep | Where it already lives | If it were only on this PC |
|---|---|---|
| Source and history | GitHub `main` | Lost if never pushed |
| Labels | GitHub tags | Lost if never pushed |
| The zip | GitHub download page | Lost if never uploaded |
| Checksum row | section 7 of this file, after this file is pushed | Write it into the download notes as well |
| How to build | `scripts\Build-Release.ps1` and this guide | Follow sections 7 and 10 |
| .NET 10 SDK, Git, GitHub CLI | installed on the PC | Reinstall from the sites in section 10 |
| Everything 64-bit with the service | installed on the PC | Reinstall from the publisher |
| `Everything64.dll` for the build | downloaded by `scripts\Get-EverythingSdk.ps1` | Run that script again |
| Include-subfolders and popup size | `%LocalAppData%\SwiftLocate\settings.json` | Not on GitHub. Set them again in the program. |
| GitHub sign-in | Windows credential store | Sign in again. Never put the token in the project. |
| Login shortcut | Startup folder | Turn “start on login” on again after the new program exists |

This project has no database and no cloud account of its own. Search data lives in Everything’s index on the PC, not in SwiftLocate.

Do not copy passwords, tokens, or key files into the repository so that “backup” is easier. A private repository is still the wrong place for them. This project does not need them in the source.

---

## 12. Final check before saying they match

Do this from start to finish. Write the answers into a fresh copy of the section 8 table.

1. Open PowerShell and go to the history folder.

```powershell
Set-Location "C:\Users\mayan\CascadeProjects\Search Windows Explorer"
```

2. Refresh what this PC knows about GitHub, without changing your files.

```powershell
git fetch origin --tags
```

3. Read the local line, the newest local save, and any unsaved files.

```powershell
git status -sb
git log -1 --format="hash %H%ndate %ci%nsubject %s"
git status --porcelain
```

Pass: the first line is `## main...origin/main` with no ahead or behind, and porcelain prints nothing.

4. Read GitHub’s newest save and the two counts.

```powershell
git log -1 --format="hash %H%ndate %ci%nsubject %s" origin/main
git rev-list --left-right --count HEAD...origin/main
```

Pass: the hash equals step 3, and the counts are `0` `0`.

5. If either count is not zero, list the saves before you call anyone “behind.”

```powershell
git log --oneline HEAD..origin/main
git log --oneline origin/main..HEAD
```

The first list is only on GitHub. The second list is only on this PC. Stop here if either list has rows. The folder and GitHub are not the same.

6. Read the latest download and the save its label points at.

```powershell
gh release list --repo ms-2525/SwiftLocate
git log -1 --format="hash %H%ndate %ci%nsubject %s" v13.2.0
git log --oneline v13.2.0..origin/main
```

Pass: the list shows one current download, and the label hash is the save named in the current section 7 row. If the last command prints rows, those saves are not inside the zip. Notes in this guide do not by themselves make the zip stale. A program file in those saves does.

7. Read the zip fingerprint from GitHub and compare it with the row in section 7, or with `Get-FileHash` of the zip file you still have.

```powershell
gh release view v13.2.0 --repo ms-2525/SwiftLocate --json assets --jq ".assets[] | {name,size,digest}"
```

Pass: one zip, and the fingerprint is the one recorded for that label.

8. Read the program on this PC.

```powershell
$dll = "C:\Users\mayan\CascadeProjects\Search Windows Explorer\ExplorerTypeSearch-V1-Source\src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Release.dll"
[System.Diagnostics.FileVersionInfo]::GetVersionInfo($dll).ProductVersion
(Get-Item $dll).LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss")
```

Pass for the 11 October 2026 v6 zip: the id is `1.0.0+5db9aafcb95492f02323b344e9f8e3d7b0dfe768`, the time is 10:45 that day, and the fingerprint is the v6 row in section 7. The v5 and v4 ids are history only. Pass for a later zip: the id after `+` is the save you built, and the fingerprint matches the row you wrote down for that upload.

9. Confirm no program file is newer than that dll. No output means none are newer.

```powershell
$dllTime = (Get-Item $dll).LastWriteTime
Get-ChildItem "ExplorerTypeSearch-V1-Source\src\ExplorerTypeSearch" -Recurse -Include *.cs,*.xaml,*.csproj -File |
  Where-Object { $_.FullName -notmatch "\\(bin|obj)\\" -and $_.LastWriteTime -gt $dllTime } |
  ForEach-Object { $_.FullName }
```

10. Declare them synchronized only when every pass line above is true: same save on this PC and on GitHub, no unsaved edits, the download label on that save, the zip fingerprint equal to the recorded fingerprint, and the program either matching that build’s recorded id or rebuilt from that save.

If one pass fails, name the failed step. That step is the thing to update. The other steps can still be fine.
