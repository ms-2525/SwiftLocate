# Feature: Favourite Folders — one management page, per-entry Panel / Global Search

**Tool Mode:** Office Workflow (folder navigation)
**Status:** IMPLEMENTED — gate green 2026-11-12 (owner approval 2026-11-12)
**Captured:** 2026-11-12 from the owner request.

## 0. Settled Domain Terms (synced to `docs/GLOSSARY.md`)

- **Favourite:** a folder the owner keeps on purpose. There is **one** shared ordered
  list; the folder panel and Global Search read the same list.
- **Folder panel:** the Open/Save folder switcher at the bottom-left of a file dialog.
- **Global Search:** the centred Raycast-style window opened by the global shortcut.
- **Favourites page:** the management page opened from the Favourites header in either
  surface. Add, remove, sort, and set each favourite's two display switches here.
- **Entry display switches:** `panel` and `globalSearch`, stored **per favourite**.
  A new favourite starts with both ON.
- **Manage button:** the header button that replaces ★. Sliders icon (not a star),
  tooltip `Manage favourites`. Clicking it opens the Favourites page.

## 1. Inputs & Triggers

- **Who / what triggers this:** the owner while the folder panel is on screen, while
  Global Search is open, or from the Global Search settings page.
- **Required inputs:** none.
- **Optional inputs & defaults:**
  - Each favourite's `panel` switch — default `true`.
  - Each favourite's `globalSearch` switch — default `true`.
  - `globalSearch.showHistory` — default `true` when the key is missing (stays a
    whole-section switch for History; Recent is not per-entry). The Open/Save
    folder panel always shows History while the panel feature is ON, so it has
    no section switch (owner decision 2026-11-14).
- **Replaced controls:**
  - The ★ on the Favourites header is **removed** and replaced by the manage button.
  - The two section-level favourites switches (`folderPanel.showFavourites`,
    `globalSearch.showFavourites`) are **removed from the settings page**. Their old
    saved values are used once to hide existing entries on upgrade, then never written.

## 2. Core Business Rules & 4-Path Data Flow

1. **One list, one page.** Both surfaces read the same ordered favourites list. The
   manage button exists on the Favourites header in both surfaces and opens the
   Favourites page for that surface.
2. **Every entry has two switches.** `panel` says "show this favourite in the Open/Save
   folder panel"; `globalSearch` says "show this favourite in Global Search". The two
   switches are independent, per entry. A surface shows only the entries whose switch
   for that surface is ON.
3. **A new favourite starts in both places.** Add always sets `panel = true` and
   `globalSearch = true`. The owner can then turn either one off from the page.
4. **The Favourites page owns management.** The page lists every favourite, in order,
   with its full path and:
   - an add line (type a path, Add / Enter);
   - `PANEL` ON/OFF and `SEARCH` ON/OFF per entry;
   - ▲ / ▼ to sort;
   - × to remove.
   Every action saves immediately and the other surface repaints on its next paint.
5. **The normal rows are for opening.** In the panel and in Global Search, a favourite
   row remains click/Enter to open the folder. ▲/▼/× are no longer drawn on the normal
   rows; they live on the Favourites page. The normal list stays clean.
6. **The header stays reachable.** The Favourites header (count + manage button) is
   shown even when the list is empty (`Favourites · 0`), so the page is always
   reachable. While a query is typed, an empty Favourites section hides like every
   other empty section; clearing the query brings the header back.
7. **Counts mean "shown here".** `Favourites · N` counts the entries this surface is
   actually showing. An entry hidden here is not counted and not listed here, but is
   still counted by the page (which lists everything).
8. **History is a Global Search section switch only.** `globalSearch.showHistory`
   turns the whole History section on or off in Global Search. The Open/Save
   folder panel always shows History while the panel feature is ON (owner
   decision 2026-11-14), so it has no switch. Recent is a separate list and this
   switch never hides it. No per-entry controls for History or Recent.
9. **Immediate and remembered.** Every page action and switch saves through the one
   settings funnel; a restart keeps the list and both flags per entry.
10. **OFF stays inert.** Folder panel OFF: no panel window, no reads, no writes.
    Global Search OFF: no window, no shortcut, no disk query. The list and flags stay
    saved for the next ON.
11. **No secrets in the log.** No folder path, query text, or shortcut is logged.

### 4-Path Shadow Data Check

- **Path 1 (Normal):** open the page from either surface, add `D:\Work\New Folder`,
  both switches start ON, it appears in both surfaces; turn `SEARCH` off and it
  disappears from Global Search only.
- **Path 2 (Blank):** the page is open with no favourites → plain
  `No favourites yet — type a folder path above and click Add.` Adding an empty line
  does nothing and shows the existing full-path hint.
- **Path 3 (Zero / boundary):** every entry hidden in a surface → that surface shows
  `Favourites · 0` with the manage button and no rows; the page still lists them and
  can turn them back on. A query that matches nothing hides the section; clearing it
  restores the header. A dead pin still shows `Folder not found`, Enter paints
  `That folder was not found.` and Global Search stays open, × removes it.
- **Path 4 (Storage error / bad path):** a failed save keeps the screen on the new
  choice for this session (existing fail-soft rule) and never loses the list. A wrong
  or non-existent path is refused in the page with
  `That folder was not found.` A duplicate says `That folder is already in favourites.`

## 3. Materiality Filter

- **Bucket 1 — Hard Enforce (code + tests):**
  - One shared favourites list; no per-surface copy.
  - `panel` and `globalSearch` are stored per entry, default ON for a new entry.
  - Every page action persists immediately.
  - The header/manage button is reachable when the surface shows zero favourites.
  - OFF surfaces stay inert.
  - No folder path in the log.
- **Bucket 2 — Soft Warning:** none needed.
- **Bucket 3 — Owner responsibility (guide only):**
  - Which entries to show in which surface.
  - Which folders are worth keeping as favourites.
  - The page is the only place to change those choices.

## 4. Out of Scope (not built in this task)

- Per-row display chips on the normal list (management lives on the page).
- Per-entry controls for Recent/History.
- Pinning from Explorer's context menu, drag-and-drop pinning, pinning a file.
- A second favourites list or per-surface copies.
- Changing folder navigation, Global Search disk search, or shortcuts.
- Windows 11 Explorer tab enumeration limits (known issue).

## 5. Workflow Diagram

```mermaid
flowchart TD
    A["Favourites header in panel or Global Search: count + manage button"] --> B{"Owner clicks the sliders button"}
    B --> P["Favourites page opens: add line + every favourite"]
    P --> Add{"Add a path"}
    Add -- "exists and new" --> A1["Append; panel=true; globalSearch=true; save"]
    Add -- "missing" --> E1["Inline: That folder was not found."]
    Add -- "duplicate" --> E2["Inline: That folder is already in favourites."]
    P --> Toggle{"Click PANEL or SEARCH on a row"}
    Toggle --> T1["Flip that entry's switch for that surface; save; both surfaces repaint"]
    P --> Sort{"▲ / ▼"}
    Sort --> S1["Move the entry in the one shared order; save"]
    P --> Remove{"×"}
    Remove --> R1["Remove the entry from the one list and its flags; save"]
    P --> Back{"Back / Esc"}
    Back --> A
    T1 --> A
    S1 --> A
    R1 --> A
    A1 --> A
```

## 6. Concrete Walkthrough Table (non-tautological executable spec)

Fixture:
- Favourites, in order: `D:\Work\Clients`, `D:\Work\GST Returns`
- History: `E:\Compliance\GST Notices`
- Open folders: `C:\Users\mayan\Documents`
- Folder panel ON; Global Search ON; both history switches `true`.
- Both favourites start with `panel=true`, `globalSearch=true`.

| # | Action | Exact expected result |
|---|--------|-----------------------|
| 1 | Open the folder panel on an Open dialog | Header reads `Favourites · 2`; the sliders manage button is on that header; no ★. Rows `Clients` and `GST Returns` are clickable to open. |
| 2 | Open Global Search | Header reads `FAVOURITES · 2`; the sliders manage button is on that header; no ★. |
| 3 | Click the panel's manage button | The panel switches to the Favourites page: back button, `Favourites · 2`, add line, and both entries with `PANEL ON`, `SEARCH ON`, ▲, ▼, ×. |
| 4 | On `GST Returns`, click `SEARCH` | That entry's `globalSearch=false` is saved; the pill reads `SEARCH OFF`. Back in the panel list it still shows. Global Search's next paint shows `FAVOURITES · 1` (only `Clients`). |
| 5 | On `Clients`, click `PANEL` | `panel=false`; the panel list now shows `Favourites · 1` (`GST Returns`). Global Search still shows `1` (`Clients`). |
| 6 | Open Global Search's manage button | Same two entries with their current pills: `Clients` = `PANEL OFF`, `SEARCH ON`; `GST Returns` = `PANEL ON`, `SEARCH OFF`. |
| 7 | In Global Search's page, click `SEARCH` on `GST Returns` | `globalSearch=true`; Global Search's list now shows both; panel still shows `GST Returns` only. |
| 8 | Add `D:\Work\New Folder` (exists) from the page, Add | Entry appended last; `PANEL ON`, `SEARCH ON`; both surfaces show `3` after their next paint. The add line clears. |
| 9 | Add `D:\Nope` from the page | Inline `That folder was not found.`; the list stays at 3 entries. |
| 10 | Add `D:\Work\Clients` again | Inline `That folder is already in favourites.`; the list stays at 3. |
| 11 | Click ▲ on `New Folder` | It moves one row up; the order is saved and both surfaces show the new order. |
| 12 | Click × on `Clients` | Row disappears; both surfaces lose it; the page count drops to `2`; its flags are removed. |
| 13 | Hide every entry for the panel (`PANEL` OFF on all) and close the page | Panel shows `Favourites · 0` and the manage button, no rows. Global Search is unchanged. The page still lists every entry so they can be turned back on. |
| 14 | Type `gst` in the panel while it shows `Favourites · 0` | The empty Favourites header hides; matching Open/History rows only. Esc clears the query; `Favourites · 0` + manage button return. |
| 15 | Remove the last favourite | Both surfaces show `Favourites · 0` + manage button; the page shows `No favourites yet — type a folder path above and click Add.` |
| 16 | Turn the folder panel OFF in the lens menu | The panel window disappears; Global Search and the saved list/flags are unchanged. |
| 17 | Turn Global Search OFF | No window/shortcut; panel and saved list/flags unchanged. |
| 18 | Old `settings.json` has `folderPanel.showFavourites=false` and `globalSearch.showFavourites=false`, with two favourites | On upgrade both entries start `PANEL OFF`, `SEARCH OFF`; the page shows the switches OFF. New entries still start both ON. The old keys are no longer written. |
| 19 | Old `settings.json` without any show keys | Both entries start `PANEL ON`, `SEARCH ON`. Nothing is rewritten just by opening. |

## 7. Internal AI Handoff Contract (Owner can ignore)

- **Data owner:** `Services/FolderPanelFavourites.cs` becomes the one owner of
  `FavouriteEntry(path, panel, globalSearch)`; add/remove/reorder/flags all live here.
  Persisted shape stays inside `folderPanel`:
  ```json
  "favourites": ["D:\\Work\\Clients", "D:\\Work\\GST Returns"],
  "favouriteDisplay": {
    "D:\\Work\\GST Returns": { "panel": true, "globalSearch": false }
  }
  ```
  Only non-default (`false`) flags are written; missing entries read as both ON.
  Old `showFavourites` strings are read once as upgrade input and are not written again.
- **Pure filters:**
  - `FolderPanelFilter.Apply` keeps its shape; the controller passes only the entries
    whose `panel` flag is ON.
  - `GlobalSearchFilter.Apply` drops the `showFavourites` parameter; the controller
    passes only entries whose `globalSearch` flag is ON. `showHistory` stays.
- **View seams:**
  - `IFolderPanelView` / `IGlobalSearchView` gain a favourites-page state method, a
    `FavouritesManageRequested` event, and two per-entry toggle events
    (`FavouritePanelVisibilityRequested`, `FavouriteGlobalVisibilityRequested`).
    The ★ add event is removed; the existing add/move/remove events are raised from
    the page.
  - `FolderPanelController` owns `_favouritesPageOpen` and the page's add line;
    `GlobalSearchController` owns `_favouritesPageOpen` and the page's add box.
  - `AppController` keeps both surfaces in step: any favourites change raises the
    existing `Changed` / a new panel event, and the other surface repaints if visible.
- **Planned vertical slices (max 3 production files each):**
  1. Favourites model + settings persistence + migration (+ tests).
  2. Folder panel page (`FolderPanelController`, `IFolderPanelView`,
     `UI/FolderPanelWindow`) + fakes/render tests.
  3. Global Search page (`GlobalSearchController`, `IGlobalSearchView`,
     `UI/GlobalSearchWindow`) + fakes/render tests.
  4. Composition (`AppController`), settings-page cleanup, docs, `AI_LEDGER.md`,
     `CURRENT_STATE.md`, full gate.
- **Gate:** `dotnet build -p:Platform=x64 -warnaserror` then
  `dotnet test -p:Platform=x64`; no test deleted or weakened.
