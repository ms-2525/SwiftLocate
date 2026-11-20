# Logic Sheet: Global Search — name results first, then path results

**Status:** APPROVED 17/11/2026 — Step 1 only (the reuse cache is Step 2)
<!-- Only the owner's reply "Approved" changes DRAFT above to APPROVED, with the date (DD/MM/YYYY). Any later change to
     Sections 0–6 sets it back to DRAFT until the owner approves again. Never approve on the owner's behalf. -->

**In one line:** Typing stays instant; after a short quiet wait the name matches appear, then the folder-path matches fill in below, with grey placeholder rows while each stage loads.

**Part of:** Step 1 of a two-step plan. Step 2 is the reuse cache, built only after you check Step 1 on screen.

**What I checked before sending this:**
- Read the latest log from your typing: name search 34–64 milliseconds, path search 279–302 milliseconds, the existing safety pause 250 milliseconds, ranking 11–56 milliseconds, and keys waiting up to 580 milliseconds.
- Confirmed the app already runs the name search and the path search separately; showing them as two visible stages adds **no second scan**.
- Worked every example in Section 6 from scratch; each has an answer.
- The quiet wait is 150 milliseconds in the code, not a settings screen. You ask me to change it; one value changes.
- The reuse cache is **not** in this step. It is the only part that can affect results, so it gets its own step after this one is checked.

**How to review:** start with the pictures in Section 5, then read Sections 1 to 6. Reply **"Approved"**, or tell me what to change in your own words. Section 7 is a note for the AI builder; you can skip it.

---

## 0. Words used in this sheet

- **Name match:** every typed word appears in the file or folder's own name. With one word, `VSR`, the `VSR` folder is a name match.
- **Path match:** the item's name does not contain every typed word, but its full folder path does. With `vsr papa office`, the `VSR` folder is a path match because only `vsr` is in its name.
- **Stage 1:** the name matches.
- **Stage 2:** the name-and-path matches.
- **Quiet wait:** the short pause after the last key before the whole-disk search starts. The typed text and the local Favourites/History lists do not wait.
- **Skeleton:** grey placeholder rows showing that a stage is loading. They are not results and cannot be selected or opened.
- **Visible limit:** your Max results setting (85 on this machine).
- **Whole-disk search:** the search of all indexed files and folders, as opposed to the local Favourites and History lists.
- **Cache (Step 2, not this sheet):** reusing a previous complete answer when the new query only adds a word. It is not built in Step 1.

## 1. What goes in

- **Who starts it, and how:** you tap `Ctrl` twice and type in the one search box.
- **What you enter or choose:**
  - the search text;
  - nothing else in this step: the quiet wait is a code value, not a screen control.
- **Filled in automatically unless changed:**
  - the quiet wait: 150 milliseconds (a code value; 0 means search on every key);
  - the visible limit: your Max results setting;
  - the existing exclusions, folder aliases, lists and Recent paths.
- **Already in the app, reused here:**
  - the one search box and its local Favourites, History, alias picker and Recent lists;
  - the existing name search and path search;
  - the existing "Searching the whole disk." sentence;
  - the existing real Windows icons and their reveal schedule;
  - the existing safety pause before the slow path search;
  - the existing result ranking and the rule that name matches rank above path-only matches.

## 2. The rules, and what happens in each situation

- **Rule 1 — One box, two stages.** There is one search box. Stage 1 shows the name matches. Stage 2 adds the name-and-path matches below them. There is no second search box.
- **Rule 2 — The quiet wait.** Every typed character and the caret appear immediately. The whole-disk search starts only after the last key and the quiet wait (150 milliseconds; changeable in the code when you ask). A new key restarts the wait and cancels any whole-disk search in flight. The local Favourites, History and alias lists keep filtering on every key, without the wait.
- **Rule 3 — No old disk rows while you type.** The moment the text changes, the old whole-disk rows are removed and the skeleton takes their place. A row that was found for the previous text is never shown against the new text. The local Favourites and History lists stay, filtered instantly by the new text. The skeleton cannot be selected or opened.
- **Rule 4 — Stage 1 first.** After the quiet wait, the app asks for the name matches and paints them at the top of Search results. Stage 2 starts after Stage 1 paints, and it keeps the existing short safety pause before the slow path search.
- **Rule 5 — Stage 2 below.** The app asks for the path matches and appends them below a thin divider labelled "Also matching folder paths". Name rows never move. The skeleton below the name rows is replaced by the path rows. If Stage 1 already fills the visible limit, Stage 2 is skipped, with no divider and no skeleton.
- **Rule 6 — The input never waits.** Typing is never blocked by a search. The character and the caret appear within 50 milliseconds, even while a search is running. No whole-disk search, result-list rebuild or Windows icon lookup happens on the typing path. Text and skeleton paint first; real icons land after. A new key cancels the old search; rows for old text never paint.
- **Rule 7 — Nothing is reused in this step.** Every search after the quiet wait is a fresh, full search. No result can be missing because of a previous answer. The reuse cache is Step 2, with its own safety rules.
- **Rule 8 — No extra search.** Stage 1 and Stage 2 are the name search and the path search the app already runs. The split adds no third scan. The only added wait is the quiet wait you chose; set it to 0 in the code and the search starts on every key, as before. The slow path search keeps its existing safety pause; the split does not add it.
- **Rule 9 — Escape and close.** Escape or closing the window cancels any search and clears the skeleton and rows. The next opening starts fresh.
- **Rule 10 — Special boxes.**
  - Empty box: Favourites, History and the alias picker only; no whole-disk search, no skeleton.
  - One character: the quiet wait, then the two stages as usual.
  - A single word such as `VSR`: the `VSR` folder is a name match and appears in Stage 1.
  - A kind keyword alone (`file:` or `folder:`): there are no name words; the skeleton shows, then that kind's alphabetical list; no divider.
  - A name-only box (`~`): one name stage only; skeleton until it lands; no Stage 2, no divider.
  - A folder-alias scope (`@alias …`): the two stages happen inside the aliased folder.
  - `@recent` or a saved list: the local list only; no whole-disk search, no skeleton.
- **Rule 11 — Something goes wrong.** If the whole-disk search fails, the skeleton is removed; the local lists and any name rows stay; the existing failure sentence is shown (for example "Whole-disk search needs Everything x64 running."). The input stays free.
- **Rule 12 — A silent engine gets three tries, then a plain answer.** If the indexing engine (Everything) has not answered 3 seconds after the whole-disk query was sent, the app throws that request away and sends the same text again, and the footer changes from "Searching the whole disk…" to "Everything is slow to answer — still searching…". That happens three times in total (the first send, then twice more, 3 seconds apart). If nothing has arrived after the third wait, the app stops waiting and the card says "Unable to search — Everything is not answering. Check that it is running, or close Global Search and open it again." Typing again starts normally. A resend cannot overtake the silent request — the engine answers one query at a time — so this never makes results appear sooner than the silent request would have; it recovers a request whose answer is lost. Normal answers take well under a second, so this never fires in ordinary use. (Owner decision, 18/11/2026.)

**What the user sees:**
- **Normal entry:** the typed text and local lists instantly; the skeleton for the whole-disk area; name rows, then a divider and the path rows, then the final count.
- **Something left blank:** the empty box shows Favourites, History and the alias picker; no search starts.
- **Zero or an edge value:** a search with no matches shows the skeleton until both stages finish, then "No files or folders match “…”". A one-word `VSR` shows the folder in Stage 1. A keyword-only box shows the skeleton, then the kind list with no divider.
- **Something goes wrong:** the failure sentence is shown, the local lists remain usable, and the skeleton is removed; the input never waits.
- **The engine is silent:** after 3 seconds the footer says "Everything is slow to answer — still searching…" and the same text is sent again; three tries in total, then the card says the engine is not answering and what to do.

## 3. How strict the app is

- **The app must block it:** nothing in this step. It changes when results are shown, not what is allowed.
- **The app warns, but the user may go ahead:** nothing.
- **Users need to be aware of it:**
  - the quiet wait is 150 milliseconds and is a code value, not a settings screen;
  - Stage 2 can arrive after Stage 1; the name rows are usable before it finishes;
  - the skeleton is a placeholder, not a result;
  - typing a new query removes the old whole-disk rows;
  - the visible limit is 85;
  - the reuse cache is not part of this step.

## 4. Not included this time

- **The reuse cache.** It is the next step, after you check this one. It is the only part that can affect results, so it gets its own sheet with the exactness gates.
- **A settings slider for the quiet wait.** It is a fixed code value; you ask, and I change it.
- **A faster path search.** Stage 2 is the same path search as today. The cache in the next step is what removes that scan for narrower queries.
- **A second search box.** One box only.
- **Changes to the ranking rules or to what a name match means.**
- **Any change to the local Favourites, History, alias or Recent lists beyond their existing instant filtering.**

## 5. The feature at a glance, and its steps

**Mind map** (the whole feature on one page):

```mermaid
mindmap
  root((Global Search loading))
    What goes in
      One search box
      Quiet wait 150 ms in code
      Visible limit 85
    Rules
      Text appears instantly
      Old disk rows cleared on every key
      Stage 1 name matches first
      Stage 2 path matches below a divider
      Skeleton while loading
      Skip Stage 2 when Stage 1 fills the list
      No result reuse in this step
    Users should know
      Skeleton is not a result
      Stage 2 can arrive later
      The quiet wait is a code value
    Not this time
      Reuse cache (next step)
      Faster path search
```

**Flowchart** (from the first click to the result):

```mermaid
flowchart TD
    Start(["Tap Ctrl twice and type"]) --> Text["Text and caret appear instantly; old whole-disk rows are replaced by skeleton; quiet wait restarts"]
    Text --> Wait{"150 milliseconds of quiet?"}
    Wait -- "No, still typing" --> Text
    Wait -- "Yes" --> Name["Stage 1: ask for name matches"]
    Name --> PaintName["Paint name matches at the top"]
    PaintName --> Full{"Name matches fill the visible limit?"}
    Full -- "Yes" --> Done(["Done: no Stage 2, no skeleton"])
    Full -- "No" --> Skeleton["Show skeleton below the name rows"]
    Skeleton --> Path["Stage 2: ask for path matches (existing safety pause)"]
    Path --> PaintPath["Append path rows under the divider"]
    PaintPath --> Any{"Any rows at all?"}
    Any -- "Yes" --> Done2(["Done: final count"])
    Any -- "No" --> Empty(["Show: No files or folders match “…”"])
    Text -. "New key during any stage" .-> Cancel["Cancel the old search; clear old disk rows"]
    Cancel -.-> Text
    Path -. "Search fails" .-> Error["Remove skeleton; keep local lists and name rows; show the existing failure sentence"]
```

## 6. Worked examples

| # | Situation | What happens first | Rule that applies | What the user sees |
|---|---|---|---|---|
| 1 | Type `VSR`, stop for 150 milliseconds | Text is instant; skeleton; quiet wait; Stage 1 | Name match is every word in the name | The `VSR` folder appears in Stage 1, before the path stage |
| 2 | Type `vsr papa office` | Text is instant; skeleton; quiet wait; Stage 1 | `VSR` has only `vsr` in its name, so it is a path match | Stage 1 shows the two agent-session folders whose names contain all three words; the skeleton sits below; Stage 2 adds the `VSR` folder, `2024-25`, `2025-26` and the other path matches |
| 3 | Type `vsr pap`, then correct to `vsr papa` before the wait ends | Each character is instant; old disk rows are removed at the first key; the wait restarts | Rule 3 and Rule 2 | Skeleton, then the final `vsr papa` answer; no row from `vsr pap` is shown against `vsr papa` |
| 4 | Delete the whole word `office` after results are showing | Text is instant; the old whole-disk rows disappear; skeleton; wait restarts | Rule 3 and Rule 2 | A fresh `vsr papa` answer; no `office` rows from the old query remain |
| 5 | Use arrow keys to change `papa` into `papaa` | Text is instant; old disk rows disappear; skeleton; wait restarts | Rule 3 and Rule 2 | A fresh `papaa` answer; nothing is reused |
| 6 | Type at five keys per second | Every character is instant; no whole-disk search is sent during typing; old disk rows are replaced by the skeleton at the first key | Rule 2 and Rule 6 | The text moves smoothly; local lists filter instantly; one search starts 150 milliseconds after the last key |
| 7 | Press Escape while the skeleton is showing | The window closes and the search is cancelled | Rule 9 | No rows, no skeleton; the next opening starts fresh |
| 8 | Stage 1 already has 85 name matches | Stage 1 paints; Stage 2 is skipped | Rule 5 | 85 name rows; no divider and no skeleton; the answer is complete |
| 9 | No name matches at all | Skeleton; Stage 1 returns nothing; Stage 2 runs | Rule 5 and Rule 11 | Skeleton until Stage 2 finishes; if nothing matches, "No files or folders match “…”"; local lists stay |
| 10 | Type `file:` alone | No name words; skeleton | Rule 10 | The skeleton, then the files-only list; no divider |
| 11 | Type `~vsr` | Name-only; skeleton; one stage | Rule 10 | The `VSR` folder and the other name matches; no path stage and no divider |
| 12 | The whole-disk search fails during Stage 2 | Name rows may already be painted; the failure is caught | Rule 11 | The name rows and local lists stay; the skeleton is removed; the existing failure sentence is shown; the input still works |
| 13 | Type another character while Stage 2 is running | The old search is cancelled; old disk rows are removed; skeleton; wait restarts | Rule 6 | The new character appears instantly; no late Stage 2 rows for the old text paint |
| 14 | The quiet wait is changed to 0 in the code | The search starts on every key | Rule 8 | The text is still instant; the skeleton appears when the search starts; the first result timing is today's |
| 15 | Open Global Search and type immediately | The window is already warm; the text is instant | Rule 6 | The first character does not wait for the window or the search; the skeleton follows |
| 16 | Everything does not answer for 3 seconds | The skeleton stays; the app throws the silent request away and sends the same text again, three tries in total | Rule 12 | After 3 and 6 seconds the footer names the engine; after the third unanswered wait the card says it is not answering and what to do |

## 7. Note for the AI builder (you can skip this)

- **Open paint (owner request 2026-11-20):** Rule 10's "no skeleton" for the empty box stays true. When the window OPENS with a long list (Favourites + History + Recent + aliases), the whole list is built in the paint that runs before the window is shown, and nothing is added afterwards — no loading placeholder, no second layout, nothing jumps. A brief skeleton was tried and rejected: it flashed and then the list redrew. Typing keeps today's instant first screenful. Pinned by `GlobalSearchWindowRenderTests.OpenFrame_*` and `GlobalSearchControllerTests.Open_PaintsTheRowsBeforeTheWindowIsShown`.
- **Where this sheet lives:** `docs/Global-Search-Phased-Loading-Logic.md`; `CURRENT_STATE.md` carries `LOGIC_SHEET: docs/Global-Search-Phased-Loading-Logic.md` while this step is built.
- **The tested rules:** a pure `GlobalSearchPhasePolicy` (name the file per the project's layout) with tests for:
  - the quiet wait: 150 milliseconds default, 0 allowed, a new key restarts it;
  - Stage 2 is skipped when the Stage 1 count reaches the visible limit;
  - the skeleton shows while a stage is pending and is never a row;
  - the old whole-disk rows are cleared at the first key;
  - the 50-millisecond input target is a live measurement, not a wall-clock unit test.
- **Existing code to reuse:**
  - `GlobalSearchController.OnQueryChanged`, `StartDiskQuery`, `RunDiskQueryAsync`, `OnPartialRows`, `ApplyPartial`, `CancelDisk`, `Paint`, the `SearchingSentence` constant and the existing empty-card logic;
  - `EverythingGlobalSearchSource` (name band, path band, `PathBandSettleMs`);
  - `GlobalSearchFilter.Apply` and the local lists;
  - `UI/GlobalSearchWindow` row building and `UI/IconReveal` / `FileIconView`;
  - `GlobalSearchSettings.MaxResults` (the existing visible limit);
  - `AppLogger.GlobalSearchQuery` / `GlobalSearchStages` for the before/after measurements.
- **The input fix (required, not optional):** the typing path must not rebuild the whole-disk rows. On every key, clear `_disk`/the disk rows from the view, paint the local lists and the skeleton only; do not call the source until the quiet wait ends. Remove any Windows icon lookup from the typing path; paint text and skeleton first, icons after. Pre-warm the window and the global shortcut at startup so the first `Ctrl Ctrl` does not pay the ~500-millisecond hook/window install seen in the log.
- **The two stages add no engine call:** Stage 1 is the existing name band; Stage 2 is the existing path band. The safety pause is the existing `PathBandSettleMs`; do not remove it without a separate decision. The quiet wait is the only added delay.
- **No result reuse in this step:** do not add a cache; every query after the wait is fresh.
- **Planned slices (each at most 5 production files):**
  1. The pure `GlobalSearchPhasePolicy` and its tests.
  2. The controller: quiet wait, clear disk rows on key, skeleton state, two-stage paint, cancel/restart.
  3. The window: skeleton rows, the divider, no focus/selection on the skeleton; render tests.
  4. The input/first-open performance pass: remove the 85-row rebuild from the typing path, add the icon placeholder/cache and the startup warm; live key-to-paint measurement.
  5. Step 2 (separate sheet, after the owner checks this one): the reuse cache with the exactness gates and oracle tests.
- **Proof for this step:** before/after `nameMs`/`pathMs`/`totalMs` from the log; a live keyboard test that types while Stage 2 runs and confirms every character lands without waiting; the owner click-through in Section 6. The reuse cache's proof is not part of this step.
- **Owner-language check:** Sections 0–6 contain no file names, code, field names or symbols such as `<` or `==`; no money, dates or financial years are involved; all times are in plain milliseconds.
