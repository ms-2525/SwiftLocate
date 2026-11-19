# Logic Sheet: type a word to open a page (search commands)

**Status:** APPROVED (19/11/2026)

**In one line:** typing one of five short words in Global Search shows a row at the top that opens that settings page with one Enter or click.

**Part of:** a single feature of Global Search (not a new screen).

**What I checked before sending this:**
- Worked all 12 examples again from what the app already does today, not from this sheet.
- Ran every rule over the edge cases (empty box, capitals, an extra space, a second word, the `~` marker, an `@word`, a real file with the same name, a snippet with the same word); no two rules disagree and every case has an answer.
- Confirmed the five pages and the Snippets window already exist, so no new editor, no new saved setting and no second copy of any list is built.
- Confirmed the five words do not clash with folder aliases, list aliases, `@recent`, or snippet triggers, and that no word has to be reserved.
- Nothing in this feature is blocked, because nothing here can make money wrong, break a law, or lose data. That is stated plainly in Section 3.
- To revisit after you have used it: whether "excluded" is the word you reach for. A word can be changed later with no saved data involved.

**How to review:** start with the pictures (open the preview page `docs/Search-Commands-Logic.html`), then read Sections 1 to 6. Reply **"Approved"**, or tell me what to change in your own words. Section 7 is a note for the AI builder; you can skip it.

---

## 0. Words used in this sheet

- **Command word:** one of five fixed words you can type in the Global Search box — "snippets", "mylists", "myaliases", "favourites", "excluded". It is built into the app, not saved, and cannot be edited or deleted.
- **Command row:** the single row that appears at the top of the list when a command word is typed. It carries the page's name and one line saying what the page is for.
- **Whole word:** the box holds that one word and nothing else, capitals ignored, spaces before or after ignored.

## 1. What goes in

- **Who starts it, and how:** you open Global Search (the usual global shortcut) and type one word in the box.
- **What you enter or choose:** one of the five command words. Nothing else is typed, chosen or confirmed.
- **Filled in automatically unless changed:** nothing. A command word saves no setting, adds nothing to a list, and changes no figure.
- **Already in the app, reused here:**
  - the Snippets window (tray row "Snippets…");
  - the Favourites page (the sliders button on the Favourites header);
  - the Excluded folders page, the Folder aliases page and the My lists page (their **Manage…** buttons in Global Search settings);
  - the existing list row look, the existing Enter and click, the existing Back and Esc, and the existing Global Search settings page — the five words are listed there so you can recall them.

## 2. The rules, and what happens in each situation

- **Rule 1 — Five fixed words:** "snippets" opens the Snippets window; "mylists" opens My lists; "myaliases" opens Folder aliases; "favourites" opens Favourites; "excluded" opens Excluded folders. They are always available, are not saved anywhere, and cannot be renamed or removed on screen.
- **Rule 2 — Only when the whole box is the word:** capitals and spaces before or after are ignored, so "Snippets" and "snippets " work. A part of a word ("snip"), a second word ("snippets gst"), the name marker ("snippets~"), a keyword ("folder:snippets") and an alias spelling ("@snippets") show no command row and behave exactly as they do today.
- **Rule 3 — A row on top, nothing hidden:** the command row sits in a short "Commands" section at the very top and is highlighted first, so Enter opens it. The ordinary search still runs with the same words and paints its files and folders below, unchanged. Down moves into those rows; Up comes back to the command row.
- **Rule 4 — What the row says:** the page's name on the first line and one plain sentence under it, for example "Snippets — Add, edit, pause or delete saved snippets". It carries the same small settings glyph as the gear button, not a folder or file icon.
- **Rule 5 — One Enter, one open:** Enter or a click opens the page once. The four Global Search pages open inside the window exactly as their Manage… buttons do today. "Snippets" closes Global Search first, then opens the Snippets window in the same place (its size is being matched to Global Search in a separate change; this sheet does not touch that).
- **Rule 6 — Back returns to the list:** Back on a page opened by a command word returns to the search list with the typed word still in the box, not to the settings page. Esc keeps today's meaning: it closes Global Search (and closes the Snippets window from itself).
- **Rule 7 — Commands are not search hits:** they never enter Favourites, History or Recent, add no open count, and are not filtered by the folder/file keywords. They are counted as one row in the "N matches" line at the bottom, so typing "excluded" with nothing on disk matching shows the command row and no "No files or folders match" card.
- **Rule 8 — Nothing is reserved or blocked:** a folder alias or list alias called "@snippets" still works as an alias, and a snippet trigger called "snippets" still expands in other apps. A command word is typed without the "@" sign, so no rule has to forbid any word.
- **Rule 9 — Where it works:** Global Search only. The Explorer search popup, the Open/Save dialog popup and the folder panel never show command rows.
- **Rule 10 — Recall:** Global Search settings carries one small reference block listing the five words and what each opens. It cannot be edited there.

**What the user sees:**
- **Normal entry:** type "mylists" — a "Commands" section with one highlighted row, "My lists — Add, rename or remove saved lists and their items", and the ordinary search results below it.
- **Something left blank:** the empty box looks exactly as it does today (Favourites, History, aliases when they exist). No command rows.
- **Zero or an edge value:** "snippets gst" is an ordinary two-word search; "snip" is an ordinary search; "Snippets" and "snippets " work like the plain word; "snippets~" and "@snippets" are ordinary searches; a folder really named "Snippets" appears as its own row under the command row.
- **Something goes wrong:** if the page cannot open (no screen under the mouse for the Snippets window), the list stays exactly as it was and the row stays, so pressing Enter again retries. If the Snippets window is already open, Enter brings that same window forward; it never opens a second copy.

## 3. How strict the app is

- **The app must block it** (it would make the money wrong, break the law, or lose data):
  - Nothing. This feature opens pages that already exist; it saves nothing, deletes nothing and changes no search result.
- **The app warns, but the user may go ahead:**
  - Nothing to warn about.
- **Users need to be aware of it** (written in the user guide, not checked by the app):
  - The five words are listed in Global Search settings, because they cannot be discovered by browsing.
  - Command rows are the only rows in Global Search that are not a file or folder, and they are counted in the "N matches" line.
  - Commands are Global Search only; the Explorer popup, the Open/Save popup and the folder panel never show them.
  - The five words are fixed; changing one needs a new build.
  - Snippets still starts closed; the command row opens the page, not the switch.

## 4. Not included this time

- Short forms or a second spelling ("snip", "lists", "aliases"): one word each, so nothing has to be remembered twice.
- The "@" form as a command ("@mylists" stays an ordinary alias word).
- Command rows in the Explorer popup, the Open/Save popup or the folder panel.
- Command rows for on/off switches (Folder panel, Start on login, Diagnostics, the Global Search and Snippets master switches): one stray Enter would silently flip a setting.
- Editing the five words on screen, or any new "commands" settings screen.
- Any change to the Snippets window's size or position (a separate change owns that).

## 5. The feature at a glance, and its steps

**Mind map** (the whole feature on one page):

```mermaid
mindmap
  root((Type a word to open a page))
    What goes in
      One of five words in Global Search
      Nothing chosen or confirmed
    Rules
      Five fixed words
      Whole box only
      Row on top, search still runs
      One Enter, one open
      Back returns to the list
      Not search hits
    The app blocks
      Nothing
    The app warns
      Nothing
    Users should know
      Words listed in settings
      Global Search only
      Words are fixed
    Not this time
      Short forms or @ forms
      Switch commands
      Popup and panel rows
```

**Flowchart** (from typing to the page):

```mermaid
flowchart TD
    Start(["You open Global Search and type"]) --> Check1{"Is the whole box one of the five words?"}
    Check1 -- "No" --> Normal["Ordinary search, exactly as today: no command row"]
    Normal --> Results(["Files and folders below\nthe box"])
    Check1 -- "Yes" --> Top["Commands section on top, row highlighted;\nthe ordinary search still runs below"]
    Top --> Act{"Enter or click on that row?"}
    Act -- "No" --> Navigate["Down, Up, typing, Esc all work as today"]
    Navigate --> Results
    Act -- "Yes" --> Which{"Which word?"}
    Which -- "snippets" --> Close["Global Search closes, Snippets window opens"]
    Which -- "mylists / myaliases /\nfavourites / excluded" --> InPlace["That page opens inside Global Search"]
    InPlace --> Back["Back returns to the list with the word still in the box"]
    Back --> List(["The same list you typed in"])
    Close --> Page(["Snippets page: add, edit, pause or delete"])
```

The same two pictures are drawn for reading at `docs/Search-Commands-Logic.html`.

## 6. Worked examples

| # | You type | What is on screen | Enter on the highlighted row | Answer |
|---|---|---|---|---|
| 1 | "snippets" | "Commands": Snippets row first and highlighted; search results below | Opens the Snippets page | **Snippets window opens; Global Search closes** |
| 2 | "Snippets" (capitals) | The same single row | Same | **The same page opens** |
| 3 | "mylists " (trailing space) | The same single row | Opens My lists | **My lists page, inside Global Search** |
| 4 | "snippets gst" | No Commands section; ordinary two-word results | Opens the highlighted result | **Only search results; no page opens** |
| 5 | "snip" | No Commands section | Opens the highlighted result | **Only search results; no page opens** |
| 6 | "snippets~" | No Commands section; name-only search | Opens the highlighted result | **Only search results; no page opens** |
| 7 | "@mylists" (no such alias) | No Commands section; ordinary search word in the normal colour | Opens the highlighted result | **No page opens** |
| 8 | "favourites", and a folder really named "Favourites" exists | Commands row first, the folder row under it | Opens the page; Down then Enter opens the folder | **Two rows, command first; the folder is still reachable** |
| 9 | "excluded", nothing on disk matches | Only the Commands row; no "No files or folders match" card | Opens Excluded folders | **One row, footer reads "1 match"** |
| 10 | "snippets", and a snippet trigger named "snippets" is saved | The Commands row; nothing expands inside Global Search | Opens the Snippets page | **Page opens; the same trigger still expands in Notepad** |
| 11 | "myaliases", and a folder alias "@myaliases" is saved | Commands row on top; the alias is not scoped (no "@" typed) | Opens Folder aliases | **Page opens; the alias keeps working when typed as "@myaliases"** |
| 12 | "favourites", page open, then Back | The search list returns | — | **List with "favourites" still in the box** |

---

## 7. Note for the AI builder (you can skip this)

- **Where this sheet lives:** `docs/Search-Commands-Logic.md`. After approval, `CURRENT_STATE.md` carries `LANE: feature` and `LOGIC_SHEET: docs/Search-Commands-Logic.md`. Do not overwrite the concurrent Snippets-window sizing work: this change touches no Snippets window size, position or XAML.
- **The tested function:** `Services/SearchCommands.cs` — `Match(string box)` returns the one command (word, page, title, one-line description) or null, and `All` feeds the settings reference. Pure, no window, no disk. Tests `SearchCommandsTests` use the Section 6 rows as literal answers (words 1–3, 5–7 and the capitals/spaces table); no mocks.
- **Existing code to reuse:**
  - `GlobalSearchController.OpenFavouritesPage` / `OpenExclusionsPage` / `OpenAliasesPage` / `OpenListsPage` already set page state and repaint — call them, do not reimplement;
  - `SnippetsController.Open()` (already works while the switch is off, re-shows one instance) through a settable `GlobalSearchController.OpenSnippets` callback wired in `AppController.CreateDefault` after `snippets` exists (a ctor parameter would churn the five test call sites);
  - `GlobalSearchController.CloseAfterOpening` already suppresses the foreground hand-back; use the same suppression when closing Global Search before Snippets opens;
  - the `FolderAlias` picker branch in `UI/GlobalSearchWindow.BuildRow` + the keyboard activate path are the precedent for a row that does not open a path (new `CommandRequested(word)` event, gear glyph branch, click + Enter both routed);
  - `BuildShortcutReference` / `SettingsGroup` / `SettingsRow` in `UI/GlobalSearchWindow` for the settings reference block;
  - `IGlobalSearch.ShowSettings` paint path and the existing Back handlers for Rule 6 (one `_commandPage` flag: when set, Back clears `_settingsOpen` instead of setting it).
- **Wiring:** `Paint` prepends the Commands section and its row to `result.Sections` / `result.FlatRows` after `GlobalSearchFilter` returns (keep the filter path-only; it must not learn about commands). Selection, Up/Down, the count line and the empty card then follow with no special cases. `GlobalSearchSectionKind.Commands` is the new kind; `KindBrush` is not used for it.
- **Planned slices** (each at most 5 production files):
  1. `SearchCommands` + `SearchCommandsTests` (Section 6 matching rows literal).
  2. Controller: prepend section, open the four pages, Snippets callback, `_commandPage` Back rule; controller tests for rows 1, 8, 9, 12 + the negative rows 4–7.
  3. Window: command row build + activate/render branches, settings reference block; `GlobalSearchWindowRenderTests` pins the row text, the gear glyph, one-open and the reference block.
  4. Docs: `AI_LEDGER.md`, `docs/GLOSSARY.md`, `docs/Global-Search-Spec.md`, `docs/USER_GUIDE.md`, Features-card sentence, `CURRENT_STATE.md`.
- **Owner-language check:** Sections 0–6 contain no file names, field names or code symbols; the only backticks are the preview page path in the review line, which is a file for you to open, not code.
