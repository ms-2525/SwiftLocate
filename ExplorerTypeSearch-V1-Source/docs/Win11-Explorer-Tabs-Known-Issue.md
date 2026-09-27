# Win11 Explorer extra tabs — known issue (parked)

**Status:** known issue. Extra tabs in the same Explorer window resolve to tab 1.
**Shipped behaviour:** first `Shell.Windows` row whose HWND equals the Explorer frame; folder from that row's `LocationURL`.
**Do not re-add** title matching or `QueryActiveShellView` without a live proof that the *visible* tab has its own `Shell.Windows` row.

Owner decision 2026-09-12: keep the working first-tab / single-window path, delete the unused extra-tab picker, park the research here.

---

## What the user sees

1. One Explorer window, tab 1 only (or several *separate* Explorer windows): Open/Save picker follows the last Explorer folder. Search types into the shown folder. This works.
2. Same Explorer window, two or more tabs: focusing tab 2 then returning to the picker still jumps to tab 1's folder. Typing in tab 2 still searches tab 1's folder.

Listary-style Quick Switch and in-Explorer search should follow the *visible* tab (`docs/Listary-Behaviour-Matrix.md` row 24, UNVERIFIED). They do not, on current Windows 11.

---

## Why this is hard (Win11, live)

Windows 11 File Explorer (`CabinetWClass`) can host several tabs in **one frame HWND**.

- Child tabs are `ShellTabWindowClass`. Several can report `visible=True` at once.
- `Shell.Application.Windows()` (`IWebBrowser2`) is the only folder source V1 is allowed to trust for a path (`docs/TDD.md` §8.3: match HWND, read `LocationURL`, **never infer a path from the window title**).
- That COM list does **not** reliably contain one row per tab.

Two live shapes were observed on this machine (STA probe, same APIs as production):

| Mode | What `Shell.Windows` shows | Extra tab in COM? | Frame title example |
|------|----------------------------|-------------------|---------------------|
| **A** | Two `IWebBrowser2` with the **same** frame HWND | Yes | `This PC and 1 more tab - File Explorer` |
| **B** | **One** `IWebBrowser2` for the frame | No — extra tab is only a `ShellTabWindowClass` child | `Downloads and 1 more tab - File Explorer` |

Mode B is common. No locator that only walks `Shell.Windows` can see tab 2 there. Fail-closed to tab 1 is then the only honest answer.

Win11 multi-tab titles look like `{Name} and {N} more tab(s) - File Explorer`, not the older `{Name} - File Explorer`. A dash-only title matcher therefore misses Mode A as well.

---

## What production does now (keep this)

Owner: `Services/ShellWindowLocator.UseSessionWindow`.

1. `Shell.Application` → `Windows()`.
2. First row whose `HWND` equals the session HWND.
3. Callers:
   - `ExplorerContextService.TryResolveFolder` — `LocationURL` → `file:///` path; `Directory.Exists` or empty.
   - `ExplorerSelectionService.TryNavigateExistingWindow` / `TrySyncSelection` — `Navigate` / `FolderView.SelectItem` on that same row.
4. Fail-closed, never throws. STA only; never from the hook thread.

This is the path that already works for tab 1, single-tab windows, and separate Explorer windows. Dialog Quick Switch (`DialogFolderSyncService` + `RefreshExplorerFolder`) sits on top of `TryResolveFolder` and must not be rewritten for tabs.

---

## What was tried and still failed

Tried in production (then removed 2026-09-12). Unit tests for the matchers were green; **owner retest of tab 2 was not**.

### 1. Title pick among HWND-siblings (`TitleMatchesTab`)

Idea: several `Shell.Windows` rows share the frame HWND (Mode A). The visible tab is the row whose `LocationName` matches the frame title. Path still comes from that row's `LocationURL` (not from the title).

Matchers:

- Exact `LocationName`.
- `{Name} {dash} …` with ASCII/en/em dash.
- Remainder regex `^and\s+\d+\s+more\s+tabs?(?:\s*[-\u2013\u2014]\s*File Explorer)?\s*$` so `Doc` cannot win `Documents`.

Why it failed in use:

- **Mode B:** there is no second row to pick. Fallback = first HWND = tab 1.
- **Mode A:** even with two rows, the first row is often tab 1; the title matcher either misses (old dash form) or still does not change what the owner sees. Custom path-as-title (a full filesystem path in the title instead of a short name) was never verified.
- TDD §8.1 already forbids identifying Explorer by title; using the title as a *row picker* is a cousin of that and is easy to get wrong (`Doc` vs `Documents`).

Do not restore this without a live log showing two HWND-sibling rows **and** `dialog.commit` / search folder hashing to tab 2.

### 2. `IPersistIDList` / `IPersistFolder2` QI on `IShellView`

Idea: `QueryActiveShellView` then persist-QI the view for the current PIDL.

Live result: `E_NOINTERFACE` (`0x80004002`) on current Win11. Empty path → production fell back to `LocationURL` of the first HWND match (tab 1).

Never retry persist-QI on `IShellView`.

### 3. `IFolderView.GetFolder(IPersistFolder2)` + `GetCurFolder`

Working COM chain **for the window you already have** (not for "the visible tab"):

1. `IServiceProvider.QueryService(SID_STopLevelBrowser, IID_IShellBrowser)` — S_OK. Direct QI of `IShellBrowser` on `IWebBrowser2` is `E_NOINTERFACE`.
2. `IShellBrowser.QueryActiveShellView` — vtable **slot 15** — S_OK.
3. `IFolderView.GetFolder(IID_IPersistFolder2)` — vtable **slot 5** — S_OK.
4. `IPersistFolder2.GetCurFolder` — vtable **slot 5** — S_OK for a filesystem PIDL of **that** `IWebBrowser2`.
5. `SHGetPathFromIDListW`.

Critical: `IPersistFolder2` slot **4** is `Initialize`. Never call it.

`IShellBrowser.GetWindow` returns **that COM object's** tab HWND, not the frame-active tab.

So this chain is a `LocationURL`-empty fallback on an *already-matched* row (virtual folders still fail `Directory.Exists`). It is **not** a way to discover a tab that has no `Shell.Windows` row. Shipping it did not change tab-2 behaviour and added ~150 lines of vtable COM. Removed.

### 4. External consultant snippet (not merged)

Rejected as a drop-in. It would have broken the working path:

- Changed `UseSessionWindow` to `IWebBrowser2? UseSessionWindow(IntPtr, string, IEnumerable<IWebBrowser2>)` — callers are `ExplorerContextService` + `ExplorerSelectionService` (`Navigate` / `SelectItem`).
- Wrong `IServiceProvider` GUID.
- `IFolderView2` with `GetFolder` as the first method (wrong vtable).
- `internal static partial class`.

Behavioural intent only. Do not paste it.

### 5. UIA on the Open/Save dialog

Unrelated, already proven: UIA is blind to the dialog bottom pane. Folder follow uses the Win32 address bar only (`FileDialogNavigator`) — never the filename box, and never Enter unless the address edit has real keyboard focus. Do not use UIA to "fix tabs" via the picker.

---

## Constraints if this is revisited

Hard:

- **Do not break tab 1 / single-window / separate-windows.** That path is `UseSessionWindow` first HWND + `LocationURL`. Keep the API `UseSessionWindow<T>(hwnd, onMatch, noMatch, continueOnWindowError)`.
- TDD §8.3: never invent a folder path from the title.
- No sleeps as synchronization. No blocking work on the UI or hook thread.
- Fail-closed: if the visible tab cannot be proven in COM, keep tab 1. Do not guess.

Mode B (the usual miss) needs a **new** live spike, not another locator guess:

- Enumerate `ShellTabWindowClass` children of the frame.
- Find which child is the *active* tab (not merely `visible=True`).
- Bind that child to a filesystem path **without** a `Shell.Windows` row — if that is even possible on this Windows build.
- Until that binding is proven live, extra tabs stay fail-closed.

Suggested proof before any code returns: STA probe that prints, for one frame, every `Shell.Windows` HWND/`LocationName`/`LocationURL`, every `ShellTabWindowClass` child, and the path Quick Switch would use. Then an owner run of: tab 2 filesystem folder → Open/Save → picker shows tab 2, `log.md` `dialog.commit` hashes that folder — and a control run of tab 1 still working.

---

## Code map (after the strip)

| Piece | Role |
|-------|------|
| `Services/ShellWindowLocator.cs` | First HWND match; `Warmup` |
| `Services/ExplorerContextService.TryResolveFolder` | `LocationURL` → path |
| `Services/ExplorerSelectionService` | Navigate / selection mirror on that row |
| `Services/DialogFolderSyncService` | Quick Switch; not a tab picker |
| This file | Research + parked next spike |

---

## Folder panel note (2026-09-26, no live re-check yet)

The panel's Open section (`Services/ExplorerFolderSource`) enumerates `Shell.Windows` rows as reported — one row per entry, path from `LocationURL` via the shared `ExplorerContextService.FileUrlToPath`, existence-gated. It does **not** rewrite the window locator and does no title matching, so the same Mode A/B reality applies: on Mode B (the common shape) only the first tab per window is visible to the panel, exactly like Quick Switch. This was recorded from the code contract, not from a live tab run — the live Open/Save proving run is still outstanding (locked session), and a tab-2-vs-panel check belongs in that run, not in a locator rewrite here.

Ledger debt #9 points here.
