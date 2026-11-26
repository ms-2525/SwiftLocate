# SwiftLocate - User Guide

SwiftLocate helps you find and open files and folders without clicking
through folders. This guide is for everyday use. You do not need any
technical knowledge.

## What SwiftLocate does

SwiftLocate sits quietly in the Windows tray (the small icons near the
clock) and gives you four things:

1. **Type-to-search in File Explorer.** Open a folder, start typing, and a
   small list of matching files and folders appears. Press Enter to open one.
2. **The same in Open and Save windows.** When a program asks you to pick a
   file or a save location, typing in the file list searches that folder.
   An optional side panel lists your favourite and recent folders.
3. **Global Search.** Tap the Ctrl key twice, from anywhere, to search
   your favourite folders, recent folders and the whole PC.
4. **Snippets.** Type a short code such as `@gm@` in any program and it turns
   into a longer piece of text you saved earlier.

## Install and first run

1. If you downloaded the zip from the internet, first right-click the zip
   file, choose **Properties**, tick **Unblock** at the bottom if you see it,
   and press **OK**. Do this before unzipping.
2. Unzip the **whole** folder anywhere you like (for example, your Documents
   folder).
3. Open the folder and double-click **SwiftLocate_Release.exe**.
   Do not move that file out of its folder. It needs the other files
   beside it, and it will not start without them.
4. Windows may show a blue box saying **Windows protected your PC**. This is
   because SwiftLocate is not code-signed.
   Click **More info**, then **Run anyway**.
5. A small SwiftLocate icon appears in the tray. If you do not see it, click
   the small up-arrow near the clock.

**Everything must be installed and running for some features.** SwiftLocate
uses a free program called **Everything (x64)** from voidtools to look inside
subfolders and across the whole PC. Please install the **x64** version and
keep it running. You need it for:

- **Include subfolders** in the Explorer search.
- Names that contain `*` or `?` (wildcards).
- Whole-PC results in Global Search.

A normal name typed in the folder you have open works even without
Everything.

## Start on login and the tray icon

Right-click the tray icon to see the menu. The main rows are:

- **Start on login.** Tick it and SwiftLocate starts by itself when you sign
  in to Windows.
- **Global Search**, **Folder panel** and **Snippets...** to switch these
  features on or off or open their pages.
- **Exit** to close SwiftLocate completely.

If you move SwiftLocate to a new folder (for example, after unzipping a newer
version), turn **Start on login** off and on again so it points at the new
copy.

When SwiftLocate starts, Windows shows one normal notification saying it is
running and naming your Global Search shortcut, for example "SwiftLocate is
running — Global Search: Ctrl Ctrl" (or "Global Search is off" when that
feature is switched off). It is an ordinary Windows notification, so your
notification and Focus assist settings decide whether it appears.

## Search in File Explorer

1. Open any folder in File Explorer and click in the file list.
2. Just start typing a name. A small list appears with matching files and
   folders from that folder.
3. Use these keys:

| Key | What it does |
|---|---|
| Up / Down | Move the highlight through the results |
| Enter | Open the highlighted file or folder |
| Esc | Close the search |
| Backspace | Remove the last letter you typed |
| Left / Right | Move the typing cursor inside your search text |
| Home / End | Jump to the start or end of your search text |
| Delete | Delete the highlighted row (to the Recycle Bin) |
| Shift + Delete | Delete the highlighted row permanently |

Delete works on the row you highlighted, even if it comes from a subfolder.
Windows asks you to confirm first, just as it does in Explorer.

By default the search covers only the files and folders directly inside the
folder you are in. To include everything inside its subfolders, turn on
**Include subfolders** (use the small magnifying-glass button on the search
list). Matches from subfolders appear below a divider line. This needs
Everything to be running.

## Open and Save windows

- Click in the file list of an Open or Save window and start typing. The same
  search list appears, showing items in that folder. Press Enter to pick a
  file, or to step into a folder.
- Delete does not delete files here. It only edits your search text.
- You can turn on the **Folder panel** from the tray menu. It appears beside
  the Open or Save window with three sections: **Open** (folders open in
  Explorer), **Favourites** (folders you pinned) and **History** (folders you
  visited recently). Click a folder to jump the window there. Click the
  search box in the panel to filter it.

## How results are ordered (plain English)

Two things decide what sits at the top of a list. They are separate, and the
first one always wins.

**1. How well the name matches** — this happens automatically, always:

| Your typing | What ranks first |
|---|---|
| `gst` | a folder called exactly `gst`, then `gst-notes`, `gst returns`, then anything with `gst` in the middle |
| `gst returns` | a name holding both words, then one holding only one |
| either | a name match always beats a folder-path match (`D:\Work\GST\x` never outranks a file called `GST`) |
| `publish` | `publish.cmd` beats a folder called `Publishing` — a copy suffix like `…-01a84ce0` also loses to the clean name |

**2. The Order setting** — only when two results match equally well:

- **Best match** (default) — the shorter name in alphabetical order wins.
- **Shortest path** — the result higher up the disk wins. `C:\Work\x` beats
  `C:\Work\a\b\c\x`.

This setting is a *sorting* preference, so it applies in **both** Global
Search and the Explorer popup. Change it once; both follow.

### The two switches people mix up

| Switch | Where | What it does |
|---|---|---|
| **Order** → Best match / Shortest path | Global Search settings | Only settles ties. Never lifts a worse match above a better one. |
| **Match all words / Match any word** | Popup lens menu (top-right of the search list) | Changes *which results appear*. "All words" needs every word; "any word" needs just one. |

**Your open counts are separate again.** Items you opened from Global Search
come first *there*, because that list answers "what do I use most". The
Explorer popup ignores them and answers "what in this folder matches what I
typed" — so an item you open daily does not jump to the top of the popup.

### One special case

If you type a `*` or `?`, Everything itself decides what matches, and the app
can no longer re-score those rows. Adding one `*` can therefore reorder a list
even though the text looks nearly the same. This is expected.

## Global Search

Tap the **Ctrl** key twice, quickly, to open Global Search. Type to search.
Tap Ctrl twice again, or press Esc, to close it.

What you see, from top to bottom:

- **Favourites** - folders you pinned (shown with a pink folder).
- **History** - folders you opened recently (grey folder).
- **Search results** - files and folders found anywhere on the PC.

**While you type:** every character and the caret appear at once, and the
whole-PC rows from the previous words disappear. Three grey placeholder rows
show that the search is running; they are not results and cannot be opened.
A moment after you stop typing, the name matches appear under **Search
results**. If more items match through their folder paths, they fill in below
the thin **Also matching folder paths** line. The name rows never move, and a
new path row can be opened as soon as it appears.

The short pause before the whole-PC search starts is fixed at 150
milliseconds in the code, not a settings screen. Favourites, History and the
folder aliases still filter on every key without waiting. Every search is
fresh - nothing is reused from the previous words yet - and if the name
matches already fill your Max results setting, the folder-path search is
skipped.

Press Up/Down to choose, then Enter to open. Enter on a folder brings forward
the Explorer window that is already showing that folder, or opens a new one.

Handy tricks:

- **`~` before a word** (for example `~invoice`) searches names only,
  not the folders they sit in.
- **`folder:` or `file:`** at the start limits results to folders or files
  only. For example `folder: gst`.
- **`@recent`** shows the files and folders you opened from Global Search
  before, most-used first. Type more words after it to narrow the list.
- **Run-count circle.** A small circle at the right of a row shows how many
  times you opened that item from Global Search.
- **Folder aliases.** Give a folder a short name such as `od` for your
  OneDrive folder. Then `@od invoice` searches only inside it, and `@od`
  alone opens it.
- **My lists.** Make your own short lists of files and folders you use
  often (for example `@myexe`) and type the name to see just those.
- **Excluded folders.** Folders you add here are left out of search results.
- **Type a word to open a page.** Type one of these five words on its own in
  the box and a row appears at the top; press Enter (or click it) to open that
  page: `snippets` (the Snippets window), `mylists`, `myaliases`,
  `favourites`, `excluded`. Your normal results still show below the row, so a
  real folder named like the word is still there. Only the whole word counts;
  `snip` or `snippets gst` stay ordinary searches. The same five words are
  listed in Global Search settings so you can look them up.

To change anything, click the small gear button at the bottom of Global
Search. Settings has pages for Favourites, Excluded folders, Folder aliases
and My lists. Beside each section title it also shows how many entries that
list holds right now, so you can see at a glance whether it is empty. While
you are on a settings page, Global Search stays open even
if you click elsewhere. Press **Esc** (or the **Back** button) to leave. On
a page with a text box, the first Esc clears the box and the next one goes
back.

If the shortcut you want is already used by another program, SwiftLocate says
so in Global Search settings. Choose a different shortcut there. Global Search
can always be opened from the tray menu too.

## Snippets

Snippets turn a short code into longer text, in any program.

1. Right-click the tray icon and choose **Snippets...**.
2. Switch the feature **ON** (it is off until you do this).
3. Press **+ Add snippet**, type a trigger such as `@gm@`, type the full text
   it should become, and press **Add**.
4. Now type `@gm@` anywhere. The moment you finish typing it, the code is
   replaced by your text.

Tips: a trigger cannot contain spaces, and keep it distinctive (the `@...@`
style avoids accidents). You can pause a single snippet without deleting it.
Do not use snippets to store passwords.

## Where your data lives

SwiftLocate keeps everything in one folder:

`%LocalAppData%\SwiftLocate`

(Paste that into the Explorer address bar to open it.) It holds two files:

- **settings.json** - your choices, Favourites, aliases, lists and snippets.
- **log.md** - a short activity log for troubleshooting. It does not record
  the text of your snippets.

If settings.json is ever damaged, SwiftLocate keeps a copy named
`settings.corrupt-<date-time>.json` in the same folder and starts with default
settings. Your Favourites, aliases, lists and snippets are still inside that
copy. To get them back, exit SwiftLocate from the tray, delete or rename the
new settings.json, rename the copy to **settings.json**, and start
SwiftLocate again.

## Only one copy runs

Only one SwiftLocate can run at a time. The Release and Dev copies share one
lock, so if you want to switch from one to the other, choose **Exit** from the
tray of the first before starting the second. If you start a second copy while
one is running, nothing visible happens: the new one simply closes.

## How SwiftLocate looks

Every SwiftLocate window now shares one look: a single flat dark-grey panel
with a fine edge, the app's usual monospaced font for names and paths, and a short
list of keyboard hints in small chips. The row you have chosen is a soft light
band with a thin bar on its left, rather than a bright blue block. Windows
fade in over a fraction of a second and the first results settle into place.
If you prefer no movement, turn off **Windows Settings → Accessibility →
Visual effects → Animation effects**: everything then appears already in
place, with nothing lost.

## Uninstall

1. Right-click the tray icon and turn **Start on login** off.
2. Choose **Exit**.
3. Delete the SwiftLocate folder you unzipped.
4. Optional: delete `%LocalAppData%\SwiftLocate` too. That removes your saved
   Favourites, aliases, lists and snippets for good.

## Known limits

- Only items opened **from Global Search** count toward the run-count circle.
- **Recent** remembers the last 50 items. An old item can drop off the list
  and lose its circle.
- Files never appear in **History**. History holds folders only.
- **Excluded folders** hide search results, but they do not hide items you
  put in **My lists** or **Favourites** on purpose.
- If an Explorer window has **two or more tabs**, SwiftLocate never reuses
  it. Opening a folder from Global Search opens a new window instead.
- Windows 11 Explorer tabs: only the first tab of a window is understood, so
  typing in a second tab can search the first tab's folder (details in
  `docs/Win11-Explorer-Tabs-Known-Issue.md`).
- Windows of programs that were **run as administrator** cannot be searched
  or moved by SwiftLocate.
- On **mapped or offline network drives**, lists can be slow to appear.
- A snippet with several lines types **Enter** for each new line. In chat
  programs, that sends the message at the first line break.
