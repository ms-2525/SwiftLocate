# Feature: Snippets (system-wide text expansion)
**App:** SwiftLocate (Windows Explorer type-to-search utility)
**Status:** APPROVED — built 2026-11-13 (`dotnet build -p:Platform=x64 -warnaserror` 0 warnings; `dotnet test -p:Platform=x64 --filter Category!=Live` 2381 passed).
**Owner request:** 2026-11-13

## 0. Settled Domain Terms (synced to `docs/GLOSSARY.md`)
- **Snippet:** one saved pair of a trigger and the text it expands to.
- **Trigger:** the exact text typed in any app that fires a snippet, e.g. `@gm@`. 1–32 characters, no spaces.
- **Expansion:** the text typed in place of the trigger, e.g. `gmail.com`. 0–4000 characters, may be multi-line.
- **Typing buffer:** the recent characters typed in the app in front, kept only to the length of the longest saved trigger.
- **Master switch:** the one ON/OFF choice for the whole feature (`snippets.enabled`). OFF removes the listener and writes nothing.
- **Snippet pause:** the per-snippet ON/OFF choice. A paused snippet stays in the list and never fires.
- **Snippets page:** the standalone window opened from the tray row; add, edit, pause, delete, reorder, and the master switch.
- **Expansion moment (owner decision):** a trigger fires the instant its last character is typed — no Space or Enter needed, even when the trigger ends in a letter or digit.

## 1. Inputs & Triggers
- **Who / What triggers this:**
  - The owner types characters in any app while SwiftLocate is running and the master switch is ON.
  - The owner clicks the tray row **Snippets…** to open the Snippets page.
- **Required inputs (Snippets page):**
  - Trigger (trimmed, 1–32 characters, no whitespace).
  - Expansion (0–4000 characters, multi-line allowed; empty means "delete the trigger").
- **Optional inputs & defaults:**
  - Per-snippet pause switch (Default: ON / fires).
  - Master switch (Default: OFF — a fresh install expands nothing until the owner turns it on).
  - Row order (Default: newest at the bottom; ▲/▼ reorder inside the row's ON or PAUSED group, saved).

## 2. Core Business Rules & 4-Path Data Flow
- **Rule 1 (Master switch):** ON installs the snippet listener once and keeps it for the whole app run. OFF removes it, forgets the typing buffer, and writes nothing. The Snippets page still opens and still saves snippets while OFF.
- **Rule 2 (Exact tail match, case-sensitive):** a snippet fires when the characters just typed END with its trigger, exactly as saved. `@gm@` fires; `@GM@` does not.
- **Rule 3 (Instant fire, owner decision):** the final character of the trigger fires the snippet immediately. No Space, Enter, or Tab is needed and none is added.
- **Rule 4 (Replace, do not swallow):** the typed trigger stays in the app as normal text. SwiftLocate then sends exactly one Backspace per trigger character and types the expansion in its place. The target app therefore sees a normal edit it can undo.
- **Rule 5 (Buffer shape):** only printable characters build the buffer. Backspace removes the last character. Any of these clears it: Enter, Tab, Esc, arrows, Home/End, Page Up/Down, Insert, Delete, any key held with Ctrl/Alt/Win, a focus change, a mouse click, or opening one of our own surfaces. Shift is allowed (so `@` and capitals work).
- **Rule 6 (Never in our own house):** no expansion while the app in front is SwiftLocate, and none while one of our focus-less surfaces owns the keyboard (search list, folder panel filter, lens menu). Those keys are our own UI, not the app's text.
- **Rule 7 (One trigger, one snippet):** a trigger is unique ignoring case. Adding `@GM@` when `@gm@` exists is refused: **"That trigger is already used."** The page shows that sentence and dims **Add** as soon as the typed trigger matches an existing snippet (editing a snippet's own trigger is never a duplicate). Editing an existing snippet and saving it with its own unchanged trigger is always allowed.
- **Rule 8 (Trigger hygiene):** blank trigger → **"Type a trigger first."** Trigger containing a space → **"A trigger cannot contain spaces."** Trigger over 32 characters → **"Keep the trigger to 32 characters or fewer."** More than 200 snippets → **"200 snippets is the limit."**
- **Rule 9 (Longest wins):** if several saved triggers end the buffer, the longest one fires. Row order never changes which snippet fires.
- **Rule 10 (Self-expansion is impossible):** SwiftLocate's own injected characters are marked and ignored, and the buffer is cleared after every expansion. A snippet whose expansion re-creates its own trigger (`aa` → `aaa`) fires exactly once.
- **Rule 11 (Safe injection):** the expansion is typed as Unicode characters; a line break is sent as Enter and a tab as Tab. Nothing goes through the clipboard, so the owner's clipboard is never touched.
- **Rule 12 (Fail-soft):** unreadable settings load as master OFF with no snippets. A Windows refusal to install the listener or to inject never crashes the app and is never retried in a loop.
- **Rule 13 (Audible confirmation):** every successful expansion plays the bundled chime once (`assets/snippet expanded.wav`, 1.03 s, peak −16.8 dBFS — just under the Windows notification chimes' −9.8 to −12.2 dBFS, so it plays at full volume with no attenuation, at whatever level Windows is set to). One pre-loaded `SoundPlayer` owns playback, so the chime starts within milliseconds of the expansion. If audio cannot play, the expansion still completes silently; the chime never touches the buffer or the injection.
- **Rule 14 (A word is an alias or a snippet — never both):** a typed trigger shaped like a folder-alias token (`@` plus 1–16 letters, numbers, `-` or `_`, ignoring case and a trailing `~`) is refused when a saved alias owns that word: **"That word is a folder alias — pick a different trigger."** The Aliases page refuses the mirror case with **"That word is a snippet trigger — pick a different alias."** Both pages dim Add before it can be pressed, both stores refuse the save, and pausing a snippet does not free its word. Editing an existing snippet's text never trips the rule (its trigger is unchanged). The documented snippet shape `@gm@` can never collide, because an alias name cannot contain a second `@`.
- **Rule 15 (Date/time variables, owner request 2026-11-28):** `{date}`, `{time}`, `{datetime}` expand to the system short date / short time / short both; `{date:<format>}`, `{time:<format>}` use that .NET custom format with the current culture (e.g. `{date:dd-MM-yyyy}`, `{time:hh:mm tt}`). Resolution happens once at expansion moment with the current time — the saved template is never rewritten. Unknown names, bad formats, and a missing `}` stay literal; `{{date}}` types a literal `{date}`. `MM` is month, `mm` is minute. The page shows a live `Will type: …` preview while the expansion holds a variable and an ⓘ button lists every code.

- **4-Path Shadow Data Check:**
  - **Path 1 (Normal valid input):** with `@gm@` saved, typing `@gm@` in Notepad leaves `gmail.com` and the trigger is gone.
  - **Path 2 (Blank / missing input):** Add with an empty trigger is refused with **"Type a trigger first."**; an empty expansion is accepted and simply deletes the trigger it replaces. Master ON with zero snippets installs the listener and nothing ever fires.
  - **Path 3 (Zero / boundary input):** a one-character trigger `@` fires after every typed `@`; a 32-character trigger fires only on a full match; a 4000-character expansion is typed in full; the 201st saved snippet is refused with **"200 snippets is the limit."**
  - **Path 4 (Upstream / system error):** typing a trigger in an elevated app while SwiftLocate is not elevated leaves the trigger as typed and changes nothing else; Windows dropping the listener is repaired by the existing one-second repair pattern; a corrupt `settings.json` yields master OFF and an empty list; a second Add click on the same trigger is refused by Rule 7.

## 3. Materiality Filter (Enforce vs. Warn vs. User Guide)
- **Bucket 1: Hard Enforce (app refuses, tests pin it)**
  - One trigger, one snippet (case-insensitive); no whitespace in a trigger; 1–32 characters; expansion ≤ 4000; ≤ 200 snippets.
  - A word is a folder alias or a snippet trigger, never both (Rule 14); each page refuses with its own sentence.
  - The built-in `@recent` command owns its exact trigger shapes: a new trigger `@recent` or `@recent~` (any case) is refused with **That trigger is the built-in @recent command — pick a different trigger.**; `@recent2` and `@recently` stay ordinary triggers, and a legacy saved `@recent` may still edit its text.
  - Never expand in our own process or while our focus-less surfaces own the keyboard.
  - Never re-expand SwiftLocate's own injected output.
  - Master OFF installs no listener and writes no snippet data.
  - The trigger is never swallowed from the target app; only Backspace + expansion are injected.
- **Bucket 2: Soft Warning (yellow one-line note, save still allowed)**
  - Saving a trigger whose last character is a letter or digit shows: **"This trigger fires the moment you finish typing it — it will also fire inside a longer word."** (Owner chose instant expansion for every trigger.)
- **Bucket 3: User Responsibility (Features card + README only, never coded)**
  - Do not use snippets as passwords or type them in password fields — the owner chose expansion everywhere except our own windows.
  - Elevated apps, some games, and some console hosts ignore injected text.
  - Dead-key/IME layouts may delete one character too many when the trigger is replaced.
  - Undo after an expansion is whatever the target app supports.

## 4. Out of Scope (Not Built in This Task)
- Clipboard placeholders, rich text, or images.
- Case propagation (`@gm@` → `Gmail.com` when shifted).
- Per-app or per-window enable rules, password-field detection.
- Import/export or cloud sync of the snippet list.
- Expanding inside elevated apps, games, or secure desktop prompts.
- A dedicated per-snippet hotkey or a search field on the Snippets page.

---

## 5. Workflow Diagram

```mermaid
flowchart TD
    Start(["App runs with the master switch ON"]) --> Type["Owner types a character in any app"]
    Type --> Own{"Is SwiftLocate in front, or does our search list / folder panel / lens menu own the keyboard?"}
    Own -- "Yes" --> Clear["Clear the typing buffer. No expansion."]
    Own -- "No" --> Buffer["Add the character to the typing buffer"]
    Buffer --> Back{"Was it Backspace?"}
    Back -- "Yes" --> Drop["Remove the last character, then stop"]
    Back -- "No" --> Match{"Does the buffer end with a saved, unpaused trigger?"}
    Match -- "No" --> Stop1["Nothing happens. Key reaches the app normally."]
    Match -- "Yes (longest trigger)" --> Check{"Same app still in front, and no Ctrl / Alt / Win held?"}
    Check -- "No" --> Clear
    Check -- "Yes" --> Inject["Send one Backspace per trigger character, then type the expansion"]
    Inject --> Settle["Clear the buffer and ignore our own injected keys"]
    Settle --> Done(["Owner sees the expansion in place of the trigger"])
    Type --> Master{"Master switch OFF?"}
    Master -- "Yes" --> Nothing["Listener is not installed. No character is observed."]
    Master -- "No" --> Type
```

---

## 6. Concrete Walkthrough Table (Non-Tautological Executable Spec)

Expected outcomes are literals, so the domain test copies these exact rows.

| # | What the owner does | Saved state | Exact expected outcome | Bucket |
| :--- | :--- | :--- | :--- | :--- |
| **1. Happy path** | Types `@gm@` in Notepad | `@gm@` → `gmail.com`, unpaused | `gmail.com` in the document; the trigger is gone | Bucket 1 |
| **2. Multi-line** | Types `sig` in Notepad | `sig` → `Best regards,` newline `Mayan` | Two lines: `Best regards,` then `Mayan` | Bucket 1 |
| **3. Instant letters** | Types `sig` (nothing else) | `sig` → `Best regards,` | Expands on the `g`; typing `signature` becomes `Best regards,nature` | Bucket 2 (warned) |
| **4. Case sensitive** | Types `@GM@` | `@gm@` → `gmail.com` | Trigger stays as typed: `@GM@` | Bucket 1 |
| **5. Backspace rebuild** | Types `@gmxx`, presses Backspace twice, types `@` | `@gm@` → `gmail.com` | `gmail.com` (fires once) | Bucket 1 |
| **6. Longest wins** | Types `gm@` | `@` → `AT`, `gm@` → `gmail.com` | `gmail.com` | Bucket 1 |
| **7. Paused snippet** | Types `@gm@` | `@gm@` → `gmail.com`, paused | Unchanged text: `@gm@` | Bucket 1 |
| **8. Master OFF** | Types `@gm@` | `@gm@` → `gmail.com`, master OFF | Unchanged text: `@gm@`; no listener installed | Bucket 1 |
| **9. Own window** | Types `@gm@` in the Snippets page trigger box | `@gm@` → `gmail.com` | Box holds `@gm@`; no expansion, no window change | Bucket 1 |
| **10. Search list** | Types `@gm@` into the visible search list | `@gm@` → `gmail.com` | Query shows `@gm@`; the file list behind Explorer is untouched | Bucket 1 |
| **11. Duplicate** | Adds trigger `@GM@` | `@gm@` → `gmail.com` | Refused, line shows `That trigger is already used.` | Bucket 1 |
| **12. Space** | Adds trigger `gm ail` | empty list | Refused, line shows `A trigger cannot contain spaces.` | Bucket 1 |
| **13. Self-overlap** | Types `aa` | `aa` → `aaa` | `aaa` typed once; no second expansion | Bucket 1 |
| **14. Empty expansion** | Types `zz` | `zz` → empty | The two typed characters are deleted; nothing is typed | Bucket 1 |
| **15. Modifier held** | Types `@gm@` with Ctrl held | `@gm@` → `gmail.com` | No expansion; buffer cleared | Bucket 1 |
| **16. Elevated target** | Types `@gm@` in an elevated app | `@gm@` → `gmail.com`, SwiftLocate not elevated | Trigger stays as typed; no error dialog | Bucket 3 |
| **17. Hard cap** | Adds the 201st snippet | 200 saved | Refused, line shows `200 snippets is the limit.` | Bucket 1 |
| **18. Edit unchanged** | Opens `@gm@` → `gmail.com`, changes only the text to `Gmail`, saves | `@gm@` → `gmail.com` | Saved; row reads `@gm@` → `Gmail`; no duplicate refusal | Bucket 1 |

---

## 7. Snippets Page (owner-facing spec for visual review)

- One standalone window, dark theme, **the same size as Global Search** (1352 × 858 DIPs at 100%, shrunk to fit a smaller work area), centred horizontally and placed one-third of the way down the monitor under the mouse (the same placement and size as Global Search). Single instance, created lazily; Esc or × hides it and the next open reuses it.
- **Page measure:** the header, body and footer share one content column capped at **1040** and centred, so a row's actions stay near the row's text on a wide monitor. The add/edit card is capped at **640**.
- **Header band (draggable):** title **Snippets**, count line **(3 snippets)**, the master switch pill **ON / OFF**, and a close **×** on the right. The pill carries the app's secondary-button surface so OFF reads as a switch, not a status badge, and sits 16px clear of ×.
- **× colour:** every × in the app — this close, a row delete, and a remove favourite/exclusion — is the shared **CloseGlyph red** (`#F87171`), brightening to `#FCA5A5` on hover.
- **List toolbar:** **Saved snippets** on the left and **+ Add snippet** on the right. The add form is hidden until **+ Add snippet** is pressed (or a row's text is clicked to edit), so the list is the default view.
- **Add / edit card (revealed on request):** a one-line **Trigger** box, a three-line **Expansion** box, the action button **Add** (becomes **Save** while editing), and **Cancel**, which closes the form in both modes. The card title reads **New snippet** or **Editing @gm@**. Esc closes the card before it closes the window.
- **List:** one table, split into an **ON** group and a **PAUSED** group, each in saved order — the state is never mixed down the list. Column headings **TRIGGER · EXPANSION · ACTIONS** sit above the rows and thin rules separate them. Each row shows the trigger (highlight colour) with a one-line preview of the expansion beside it, then the **ON / PAUSE** chip and **▲ ▼ ×**. ▲ and ▼ reorder inside the row's own group and are dimmed at that group's first and last row. Clicking anywhere on the row opens it for editing; the chip and glyphs act on their own.
- **Delete asks first (owner decision 2026-11-20):** the row's **×** arms that row instead of removing it — the chip and move arrows give way to **Delete** and **Keep**, and the row takes the danger hairline. **Delete** removes; **Keep**, Esc, a click on the row, or any controller repaint cancels. Nothing is ever deleted by one click.
- **Empty list:** **No snippets yet. Use + Add snippet to create one.**
- **Duplicate trigger:** typing a saved trigger (ignoring case) shows **That trigger is already used.** and dims the Add/Save button before it can be pressed; the save is still refused by the store.
- **A folder alias's word:** typing an alias-shaped trigger that a saved alias owns shows **That word is a folder alias — pick a different trigger.** and dims Add the same way. The trigger box still types normally; the hint only refuses the save.
- **The built-in `@recent` word:** typing exactly `@recent` or `@recent~` (any case) shows **That trigger is the built-in @recent command — pick a different trigger.** and dims Add the same way; editing a legacy saved `@recent` snippet's text is still allowed.
- **Master OFF:** the list stays editable; a line reads **Snippets are off. Nothing expands.** **ON:** a line reads **Type a trigger anywhere.**
- **Warnings:** the yellow mid-word note appears only while the trigger being saved ends in a letter or digit.
- **Error line:** red, under the card, for the exact sentences in Rules 7–8.
- **Tray:** one new row **Snippets…** after Global Search and before Diagnostics, and it opens this page. It carries no tick, because clicking opens rather than toggles; the master switch lives on the page.

## 8. Stored Shape (`settings.json`)

```json
"snippets": {
  "enabled": false,
  "items": [
    { "trigger": "@gm@", "text": "gmail.com", "enabled": true },
    { "trigger": "sig", "text": "Best regards,\nMayan", "enabled": false }
  ]
}
```

- Factory default is omitted, exactly like `folderPanel` and `globalSearch`.
- `items` is the saved order. An unreadable file yields master OFF and no items.
- No snippet text is ever logged. Log lines carry counts and lengths only.

## 9. Owner Decisions Recorded (overrides the AI recommendation)

- **2026-11-13 — Instant expansion for every trigger.** The AI recommended firing instantly only for triggers ending in a symbol. The owner chose instant for all triggers; the mid-word consequence is a Bucket 2 warning, never a block.
- **2026-11-13 — Expand everywhere except SwiftLocate's own windows.** The AI recommended skipping password managers and elevated apps. The owner chose a single exception (our own windows); password-field safety is Bucket 3.
- **2026-11-13 — Chime on every expansion.** The owner supplied the chime and asked for a confirmation sound at Windows-notification level; it plays once per successful expansion and failure to play is silent.
- **2026-11-21 — The chime arrives with the expansion.** The owner reported the sound landing ~2 s after the text. A fresh `MediaPlayer` still cost that long because `Open` decodes the MP3 asynchronously before `Play` can start. The shipped asset is now the same sound as a PCM wav (`assets\snippet expanded.wav`) played through one pre-loaded `SoundPlayer`, which starts in milliseconds; the file name to replace when changing the chime is the wav.
- **2026-11-20 — Delete asks on the row, and the page gets a reading measure.** A one-click red × could destroy a snippet used in client email; the row now asks Delete / Keep. The content column is capped at 1040 and the add/edit card at 640 so a row's actions stay near its text on a 1352-wide window.
- **2026-11-20 — New chime, and no more late chime.** The owner replaced the mp3 in place (`assets\snippet expanded.mp3`, same name: 1.03 s, peak −16.8 dBFS, a touch under the Windows notification chimes). The old code replayed one `MediaPlayer`; after that player had finished or sat idle the chime arrived seconds late, so each chime now closes the old player, opens a fresh one and plays. The chime plays at the Windows volume — the app adds no attenuation.

---

## 10. Internal AI Handoff Contract (Owner Can Ignore)

- **Pre-agreed pure test seam:** `src/ExplorerTypeSearch/Services/SnippetMatcher.cs` (+ `SnippetTextBuffer`) tested by `tests/ExplorerTypeSearch.Tests/SnippetMatcherTests.cs`, asserting the literal rows in Section 6. No internal mocks.
- **Planned vertical slices:**
  1. **Domain proof:** `SnippetMatcher` + `SnippetTextBuffer` + `SnippetStore` (validation/ordering) + tests from Section 6.
  2. **Persistence:** `SnippetSettings` (`Read` / `MergeSavedJson` / `IsFactoryDefault`) + round-trip and corrupt-file tests; root `snippets` key wired into `SearchSettings`.
  3. **Expansion engine:** `SnippetExpander` (own always-on `GlobalHook` on its own `ListenerThread`, one-second repair, buffer, match, foreground + own-surface guards) and `SnippetInjector` (the sole `SendInput` owner, `dwExtraInfo` marker, Unicode, newline → Enter). Injection is an injected `Func<string, bool>` so tests never call `SendInput`.
  4. **Page and wiring:** `SnippetsController` + `ISnippetView` seam + `UI/SnippetWindow` (header, master switch, add/edit card, list, ▲▼×) + tray row `Snippets…` in `AppController` + `CreateDefault` wiring + `extraDisposables`.
- **Boundaries:** no `SendInput` outside `SnippetInjector`; no hook work on the screen thread; no blocking on the hook callback; no logging from the hook callback; settings writes only through the existing `PersistSettings` funnel; all colours from `App.xaml` tokens read through `AppTheme`.
- **Hook traps (must hold):**
  - The snippet hook is observational — it **always chains and never swallows**. Replacement is Backspace + typing, so the target app sees a normal edit.
  - Install it on its own `ListenerThread`, never the screen thread (the existing dropped-hook trap), and run the same one-second repair while the master switch is ON.
  - `SnippetInjector` stamps every event with a magic `dwExtraInfo` value; the hook ignores that value, clears the buffer, and holds a ~150 ms cooldown after an expansion.
  - The foreground HWND is captured at match time and re-checked just before injecting; a changed or own-process HWND aborts silently.
  - Never call `SendInput` from the hook callback — hand it to the thread pool and return immediately.
  - The own-surface guard is a `Func<bool>` wired from `AppController` (search list visible, folder panel owns the keyboard, lens menu open). A foreground-process check alone cannot see those NOACTIVATE windows.
