# Glossary

One-line definitions used in code, tests, and owner-facing text.

- **Favourite:** a folder the owner keeps on purpose. One shared ordered list, read by the folder panel and Global Search.
- **Folder panel:** the Open/Save folder switcher at the bottom-left of a native file dialog.
- **Global Search:** the centred Raycast-style window opened by the owner's global shortcut.
- **Favourites page:** the management page opened from the Favourites header in either surface; add, remove, sort, and set each entry's Panel / Global Search switches.
- **Manage button:** the sliders button on the Favourites header that opens the Favourites page (replaces the old ★).
- **Entry display switches:** per-favourite `panel` and `globalSearch` ON/OFF choices; a new favourite starts with both ON.
- **Recent (history):** folders the owner visited in Explorer or opened from either surface, newest first, capped at 20. Still controlled by a whole-section switch per surface. A recent folder that no longer exists is hidden from both surfaces; a dead favourite stays flagged.
- **Path search (`~`):** a `~` anywhere in the Global Search box makes the whole typed query also match anywhere in the folder's full path (folder name included); the `~` itself is only a marker and is never matched.
- **Search keyword:** a typed word ending with `:` that limits a search to folders or files. Defaults `folder:` and `file:`; the owner changes both in Global Search settings, and the Explorer search popup reads the same pair. It matches at the start of any typed word and is never part of the name.
- **File result:** a file row in Global Search's Search results (the real Explorer type icon, from `SystemFileIcons`). Enter/click opens it with its default Windows app; files never enter Favourites or Recent.
- **Row icon:** the icon a row shows at the one shared size/column (`UI/FileIconView`). Curated folder lists keep their defined colour — Favourites pink, Recent grey, folder-panel Open yellow, Favourites pink, History grey — while whole-disk search rows show the real Windows Explorer icon (folder icon on folders, registered type icon on files).
- **Everything macro:** Everything's own `folder:` / `file:` syntax, always literal; typed keywords are translated to it and can never inject query text.
- **Pin / favourite:** the same thing — one shared folder list. Pinning adds the highlighted folder, unpinning removes it, and a new pin starts with both Panel and Search switches ON.
- **Action menu:** the app's Ctrl+K / right-click menu for the highlighted row (Open, Open containing folder, Copy path, Copy name, Properties, Pin to favourites / Remove from favourites on folders only). It is not the Windows shell menu.
- **Reveal:** open the row's containing folder in Explorer with that row selected (Ctrl+Enter or the action menu).
- **Snippet:** one saved pair of a trigger and the text it expands to, typed in any app while SwiftLocate runs.
- **Trigger:** the exact, case-sensitive text typed in any app that fires a snippet (e.g. `@gm@`); 1–32 characters, no spaces, unique ignoring case.
- **Expansion:** the text typed in place of a trigger (e.g. `gmail.com`); 0–4000 characters, multi-line allowed, empty means "delete the trigger".
- **Typing buffer:** the recent characters typed in the app in front, kept only to the length of the longest saved trigger; cleared by navigation keys, modifiers, focus changes, clicks, and our own surfaces.
- **Snippets master switch:** the one ON/OFF choice for the whole Snippets feature; OFF removes the listener and observes nothing.
- **Snippet pause:** the per-snippet ON/OFF choice; a paused snippet stays in the list and never fires.
- **Snippets page:** the standalone window opened from the tray row `Snippets…` — add, edit, pause, delete, reorder, and the master switch.
- **Expansion moment:** a trigger fires the instant its last character is typed, with no Space or Enter needed (owner decision 2026-11-13).
- **Expansion chime:** the bundled short sound (`assets/snippet expanded.mp3`) played once after each successful expansion; it peaks at −13.5 dBFS, the Windows notification chime level, so it plays at full system volume.
- **Excluded folder (exclusion):** a folder in the one app-wide exclusion list. That folder and everything inside it is never returned as a search hit, in any search surface.
- **Exclusions page:** the management page opened from Global Search settings → **Excluded folders** → **Manage…**; add a path, see every excluded path, remove one. Every action saves immediately.
- **Search hit:** any row a typed query produces (Global Search Search results, Explorer popup rows, Open/Save dialog popup rows, file-picker rows). Favourites, Recent, and the folder panel's own lists are not search hits and are never filtered.
- **Path boundary:** an exclusion covers the folder itself and paths continuing after a separator; `D:\Work\node_modules` never hides `D:\Work\node_modules_backup`.
- **Folder alias:** a short name the owner gives one folder; typed as `@name` as the first word of Global Search, it limits the search to that folder.
- **Alias scope:** the search is confined to the aliased folder. `@od <words>` includes every subfolder; `@od~ <words>` means that folder's own files and folders only. A bare `@od` is a jump: Enter opens the folder itself.
- **Aliases page:** the management page opened from Global Search settings → **Folder aliases** → **Manage…**; add an alias and folder path, see every alias, remove one with ×.
- **Alias green:** the typed query is drawn in the app's green while the first word matches a saved alias whose folder exists; an unknown `@word` is an ordinary search word in the normal colour.
- **Alias token:** a typed word shaped `@` plus 1–16 letters, numbers, `-` or `_` (ignoring case and a trailing `~`) — e.g. `@od`, `@OD~`. One word is a folder alias or a snippet trigger, never both.
