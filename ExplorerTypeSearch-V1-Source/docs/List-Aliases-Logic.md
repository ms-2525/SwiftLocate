# Logic Sheet: List aliases — your own @names for picked files and folders

**Status:** APPROVED (16/11/2026)

**In one line:** Type @myexe to see only the apps and folders you picked for that name, then type more to narrow.

**Part of:** a single feature

**What I checked before sending this:**
- Worked all 16 examples again from scratch without reusing the sheet working. Answers match.
- Ran every rule over the edge cases from our talk (empty list, moved file, duplicate add, rename onto a used name, full list, Everything stopped, excluded folder). No two rules disagree and every case has an answer.
- Marked nothing to revisit. Limits are 200 items per list with no cap on lists for this step.

**How to review:** start with the pictures in Section 5, then read Sections 1 to 6. Reply **Approved**, or tell me what to change in your own words (for example "in row 2 the order should be alphabetical"). Section 7 is a note for the AI builder. You can skip it.

---

## 0. Words used in this sheet

- **List alias:** a short name you give to a list you build by hand. Typed with @ in front at the start of the Global Search box, it shows only that list.
- **List scope:** while a list alias is the first word, the search shows only that list. No whole disk search runs.
- **Lists page:** the management page from Global Search settings that shows every list alias you made.
- **Items page:** the page for one list that shows the files and folders inside it, where you add, move and remove rows.
- **Alias green:** the typed query is drawn in the app green while the first word matches a saved list alias. The whole query is green because the scope applies to the whole query.
- **Add order:** the order you added rows in. New rows go at the bottom until you move them or press Sort A to Z.
- **Not found row:** a picked file or folder that is no longer on disk. The row stays greyed so you can see it and remove it.

## 1. What goes in

- **Who starts it, and how:** you type in the Global Search box, or you open Global Search settings and choose My lists and Manage.
- **What you enter or choose:**
  - A list name of 1 to 16 letters, numbers, dash or underscore. Typing @ in front on the add line is allowed and ignored.
  - Files and folders to put in the list, by typing or pasting a path or by choosing Browse and picking one.
  - A new name when you rename a list.
  - Words after @name to narrow the list, with the current folder colon and file colon keywords working the same as today.
- **Filled in automatically unless changed:**
  - New lists and new rows go at the bottom. Nothing is sorted until you press Sort A to Z.
- **Already in the app, reused here:**
  - The Global Search box, green scope signal, Manage page style with Back, Add, cross on each row, up and down arrows, and count text.
  - The same path typing rule as Favourites and History for full path narrowing.
  - The same folder colon and file colon keywords and the same message when both are used together.
  - The same Recent recording for successful opens.
  - The same reserved word recent and the same alias and snippet clash sentences.

## 2. The rules, and what happens in each situation

- **Rule 1 — First word only:** a list alias counts only as the first word starting with @. A later @word stays ordinary text.
- **Rule 2 — Closed list, no disk search:** while a list alias is active, Favourites and History are hidden, any in flight disk answer is cancelled, and no disk query is sent. Everything may be stopped and the list still shows.
- **Rule 3 — One name holds many picked items:** one list alias holds up to 200 files and folders, mixed as you like. The same path may sit in two lists but never twice in the same list.
- **Rule 4 — Names share one space:** alias names are not case sensitive and are kept in lower case. One name is either a folder alias or a list alias, never both. The word recent stays reserved for the built in list.
- **Rule 5 — Green means the list is live:** the whole typed query is green while the first word matches a saved list alias.
- **Rule 6 — Unknown @word is ordinary search:** if the first word starts with @ but is no saved alias of either kind, the box is searched exactly as today with normal colour and Favourites and History shown.
- **Rule 7 — Bare list shows all in your order:** @myexe with no words and no keyword shows every live row in add order, or your moved order after you move rows. The card reads Type to narrow @myexe, or press Enter to open the highlighted item. Pressing Enter opens the highlighted row only, never the whole list.
- **Rule 8 — Typing narrows by full path:** every word after the alias must appear somewhere in the full path, ignoring case. The rows that remain keep your order.
- **Rule 9 — Kind keywords keep working:** folder colon keeps folders only and file colon keeps files only inside the list. Both together show the existing message Use folder: or file:, not both with no rows.
- **Rule 10 — Tilde is ignored:** a tilde attached to the list name and a tilde on its own change nothing. @myexe with a tilde is the same list, and @myexe tilde chrome is the same as @myexe chrome.
- **Rule 11 — Your order, plus a sort button:** rows stay in add order. Up and down arrows on the Items page move a row one place and save at once. Sort A to Z sorts the whole list once from A to Z ignoring case and saves at once. You can still move rows by hand after sorting.
- **Rule 12 — Rename keeps the items:** renaming changes only the alias name. Items, order and counts stay. A rename onto a used or reserved name is refused.
- **Rule 13 — Only real files and folders join:** the same path cleaning as Favourites is used. Missing paths are refused on the page. Duplicates in the same list are refused.
- **Rule 14 — Not found rows stay visible:** a picked path that is missing or unplugged stays as a greyed row marked File not found or Folder not found, with its cross still working. Nothing is auto deleted.
- **Rule 15 — Opening counts in Recent:** a successful Enter or click on a list row opens the file in its normal app or the folder in Explorer, adds one count in Recent, and closes Global Search. Copy path, reveal in Explorer, Properties, pin actions and failed opens never add a count.
- **Rule 16 — Curated lists ignore exclusions:** rows from your list show even when they sit under an Excluded folder. Exclusions still filter disk results elsewhere.
- **Rule 17 — Lists live in Global Search only:** the Explorer popup, the Open and Save dialog search and the folder panel never read list aliases.
- **Rule 18 — Removing forgets only the shortcut:** removing a row forgets only that row. Deleting a whole list forgets only the name and its rows. Files and folders on disk are never touched.
- **Rule 19 — One clash rule for three kinds:** a new list name that is already a folder alias, the built in recent word, or shaped like a saved snippet trigger is refused with its own plain sentence. The folder alias page and the snippet page refuse the reverse in the same way.

**What the user sees:**
- **Normal entry:** green query, one section headed with the alias and a count, rows with name on top and full path below, file rows with the real Windows type icon and folder rows with the purple folder glyph.
- **Something left blank:** on the Lists page with a blank name the line reads Type an alias name to start a list. On the Items page with a blank path the line reads Type a file or folder path to add.
- **Zero or an edge value:** a list with no rows shows This list is empty — add files or folders from Manage. A filter with no match shows No items in @myexe match “chrome”. A keyword only filter with no match shows No items in @myexe match this filter. A full list of 200 on Add shows This list holds 200 items — remove one to add another.
- **Something goes wrong:** a failed open uses the existing That file was not found, That folder was not found, Could not open that file or Could not open that folder lines and adds no Recent count. A failed settings save keeps the list for this session and the old saved list returns after a restart.

## 3. How strict the app is

- **The app must block it:**
  - An alias name outside 1 to 16 letters, numbers, dash or underscore cannot be added.
  - A duplicate alias name ignoring case cannot be added.
  - A list name that is already a folder alias, the built in recent word, or a saved snippet trigger shape cannot be added.
  - A duplicate path in the same list ignoring case cannot be added.
  - Only existing files and folders can be added.
  - A rename onto a used, reserved or badly shaped name cannot be saved.
  - More than 200 rows in one list cannot be added.
  - The first word rule, the closed list with no disk query, your order kept through filtering, green only for a matched list alias, and no path or typed text in the log.
- **The app warns, but the user may go ahead:**
  - Type an alias name to start a list.
  - An alias is 1 to 16 letters, numbers, dash or underscore.
  - That alias is already used.
  - That word is the built-in @recent command — pick a different alias.
  - That word is a folder alias — pick a different name.
  - That word is a snippet trigger — pick a different alias.
  - Type a file or folder path to add.
  - That file or folder was not found.
  - That file or folder is already in this list.
  - This list holds 200 items — remove one to add another.
  - Type a new name first.
  - Type to narrow @myexe, or press Enter to open the highlighted item.
  - This list is empty — add files or folders from Manage.
  - No items in @myexe match “chrome”.
  - No items in @myexe match this filter.
  - File not found and Folder not found on greyed rows.
- **Users need to be aware of it (written in the user guide, not checked in the app):**
  - Pick short alias names that do not clash with words you type in file names.
  - The alias must be the first word.
  - A matching scope hides Favourites and History by design.
  - Counts and last opened times are not shown on list rows. They only order @recent.
  - Deleting a list has no undo. It is a shortcut list, not a backup.
  - A tilde changes nothing on a list alias, unlike a folder alias where it means that folder only.

## 4. Not included this time

- List aliases in the Explorer popup, Open and Save search, or folder panel.
- Combining two list names or a list name plus a folder alias in one query.
- Suggestions or auto complete while typing @.
- Import or export of lists, per list result limits, or per row pause.
- Opening a folder directly from the Items page. Opening happens from the search box only.
- A cap on how many lists you may keep.

## 5. The feature at a glance, and its steps

**Mind map** (the whole feature on one page):

```mermaid
mindmap
  root((List aliases))
    What goes in
      Alias name 1 to 16
      Picked files and folders
      Words after alias narrow
      folder colon file colon
    Rules
      First word only
      Closed list no disk query
      Green while live
      Full path narrowing keeps order
      Your order plus Sort A to Z
      Rename keeps items
      Not found stays greyed
      Opens count in Recent
      Ignores exclusions
      One name one kind
    The app blocks
      Bad shape duplicate or reserved name
      Missing path or duplicate row
      Full list of 200
      Rename onto used name
    The app warns
      Type a name or path first
      Already used or not found
      Empty list or no match lines
      Bare list hint line
    Users should know
      Alias must be first
      Hides Favourites and History
      Delete has no undo
      Tilde changes nothing
    Not this time
      No Explorer or dialog use
      No combining two names
      No import or export
```

**Flowchart** (typing a list search):

```mermaid
flowchart TD
    A([You type in the Global Search box]) --> B{"First word starts with @ ?"}
    B -- "No" --> C["Today's search with Favourites History and disk results"]
    B -- "Yes" --> D{"Name is a saved list alias ?"}
    D -- "No" --> E{"Name is a saved folder alias or @recent ?"}
    E -- "Yes" --> F["That scope as today"]
    E -- "No" --> C
    D -- "Yes" --> G["Box turns green Favourites and History hidden No disk query"]
    G --> H{"Any words or kind keyword after the name ?"}
    H -- "No" --> I["Show all live rows in your order with hint line"]
    H -- "Yes" --> J{"Both folder colon and file colon ?"}
    J -- "Yes" --> K["Show Use folder colon or file colon not both"]
    J -- "No" --> L["Keep rows whose full path holds every word and the chosen kind"]
    L --> M{"Any rows left ?"}
    M -- "No" --> N["Show no match line"]
    M -- "Yes" --> O["Show rows in your order"]
    I --> P{"Enter pressed ?"}
    O --> P
    P -- "Yes on a live row" --> Q["Open file or folder count one in Recent and close"]
    P -- "Yes on a not found row" --> R["Show That file or folder was not found No count"]
```

Managing lists:

```mermaid
flowchart TD
    S(["Global Search settings page"]) --> T["Choose My lists Manage"]
    T --> U["Lists page with name box Add and rows with count Rename Open and cross"]
    U --> V{"Add pressed ?"}
    V -- "Blank name" --> W["Line Type an alias name to start a list"]
    V -- "Bad shape" --> X["Line An alias is 1 to 16 letters numbers dash or underscore"]
    V -- "Used or reserved" --> Y["Line That alias is already used or the reserved word line"]
    V -- "Valid and free" --> Z["Append list and save"]
    U --> AA{"Rename pressed ?"}
    AA -- "Free and valid" --> AB["Rename list keep items and save"]
    AA -- "Used or reserved" --> AC["Refuse with the same line"]
    U --> AD{"Open pressed ?"}
    AD --> AE["Items page with path box Browse Add rows with up down and cross and Sort A to Z"]
    AE --> AF{"Add pressed ?"}
    AF -- "Blank path" --> AG["Line Type a file or folder path to add"]
    AF -- "Missing" --> AH["Line That file or folder was not found"]
    AF -- "Duplicate" --> AI["Line That file or folder is already in this list"]
    AF -- "Full at 200" --> AJ["Line This list holds 200 items"]
    AF -- "Valid" --> AK["Append row and save"]
    AE --> AL{"Back pressed ?"}
    AL --> U
    U --> AM{"Back pressed ?"}
    AM --> S
```

## 6. Worked examples

Setup S — two lists:
- @myexe holds in this add order: C:\Tools\ShareX\ShareX.exe folder C:\Tools\Notepad++\notepad++.exe file C:\Tools\Paint.NET\paintdotnet.exe file
- @work holds: D:\Work\GST folder D:\Work\Notes.txt file

| # | Situation | What happens first | Rule that applies | Answer |
|---|---|---|---|---|
| 1 | Bare list | Type @myexe | Bare list shows all in your order | **Green query. Section @myexe · 3 with all three rows in add order and the line Type to narrow @myexe, or press Enter to open the highlighted item. No disk query.** |
| 2 | Narrow | Type @myexe sharex | Full path narrowing | **Green query. Section @myexe · 1 of 3 with only C:\Tools\ShareX\ShareX.exe.** |
| 3 | Case | Type @MYEXE Paint | Names ignore case | **Green query. Same as @myexe paint with paintdotnet.exe shown.** |
| 4 | Kind | Type @myexe folder colon | Kind keeps folders only | **Green query. Section @myexe · 1 of 3 with only the ShareX folder row.** |
| 5 | Both kinds | Type @myexe folder colon file colon | Both kinds refused | **Green query. Line Use folder: or file:, not both with no rows.** |
| 6 | Unknown name | Type @nope gst | Unknown is ordinary search | **Normal colour. Favourites and History shown. Whole box searched as ordinary words. No list line.** |
| 7 | Not first | Type gst @myexe | First word only | **Normal colour. Ordinary search. No list scope.** |
| 8 | Missing item | Delete C:\Tools\Paint.NET\paintdotnet.exe from disk then type @myexe | Not found stays greyed | **Green query. Section @myexe · 3 with paintdotnet.exe greyed and marked File not found. Cross removes only that row.** |
| 9 | Duplicate add | On the @myexe Items page add C:\Tools\ShareX\ShareX.exe again | Same list duplicates refused | **Stays on the Items page and shows That file or folder is already in this list. Count stays 3.** |
| 10 | Bad name | On the Lists page add name my exe with D:\Work | Shape blocked | **Shows An alias is 1 to 16 letters, numbers, dash or underscore. No list added.** |
| 11 | Clash | On the Lists page add name od while folder alias od exists | One name one kind | **Shows That word is a folder alias — pick a different name. No list added.** |
| 12 | Rename | Rename @myexe to @apps | Rename keeps items | **Lists page shows @apps with 3 items in the same order. Typing @apps shows the same three rows. @myexe is now ordinary text.** |
| 13 | Rename onto used | Rename @apps to @work | Rename onto used refused | **Shows That alias is already used. Name stays @apps.** |
| 14 | Reorder and sort | On the @myexe Items page press Sort A to Z then move notepad++.exe up once | Sort plus hand order | **Rows save in sorted order then your move. Bare @myexe shows the moved order. Typing @myexe paint still finds paintdotnet.exe.** |
| 15 | Open counts | Open notepad++.exe from @myexe then type @recent | Opens count in Recent | **@recent lists notepad++.exe with its count raised by one. Global Search closed after the open.** |
| 16 | Excluded and stopped engine | Exclude C:\Tools and stop Everything then type @myexe sharex | Curated lists ignore exclusions and need no engine | **Green query. ShareX.exe still shown. No disk engine line. Favourites and History stay hidden.** |

---

## 7. Note for the AI builder (you can skip this)

- **Where this sheet lives:** docs/List-Aliases-Logic.md with CURRENT_STATE.md carrying LOGIC_SHEET docs/List-Aliases-Logic.md so the gate finds it.
- **The tested function:** pure rules in Services/ListAliases.cs with function Parse plus filter ApplyList tested by ListAliasesTests with the Section 6 rows as literal answers and no internal mocks. Use the repo own folders from AGENTS.md Project layout. C# NET 10 WPF repo. Pure rules live in src/ExplorerTypeSearch/Services and xUnit tests in tests/ExplorerTypeSearch.Tests.
- **Existing code to reuse:** Services/GlobalSearchQuery.cs alias aware Parse and RecentScope reserved word, Services/GlobalSearchFilter.cs scoped Apply with N and N of M headers, Services/GlobalSearchRecent.cs closed list ordering and full path NameMatcher filtering, Services/FolderAliases.cs name shape normalisation and clash sentences, Services/ExcludedPaths.cs ignored by design here, GlobalSearchController green aliasScoped paint plus empty text plus no disk query path.
- **Planned slices (each at most 3 production files):**
  1. The pure ListAliases store plus SearchSettings root key and load save round trip.
  2. Parser plus filter closed list narrowing with kind keywords and tilde ignored.
  3. Controller scope resolution green paint empty lines no disk query plus Recent recording on list opens plus settings wiring.
  4. GlobalSearchWindow Lists page plus Items page with Add Browse Rename Open cross up down Sort A to Z plus render tests plus docs GLOSSARY Global-Search-Spec AI_LEDGER CURRENT_STATE.
- **Owner-language check:** Sections 0 to 6 contain no file names, code, field names or symbols such as less than, double equals or star. Money in rupees with Indian grouping and dates in day month year form do not apply to this feature. Exact on screen lines are quoted word for word for tests.
