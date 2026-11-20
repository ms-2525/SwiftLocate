# Global Search — latency diagnostics

**Why this exists:** the owner reported that a whole-disk Global Search can take
3–4 seconds. The same pipeline measured 70–400 ms on the development machine,
so the slow case is intermittent and must be attributable from the log rather
than guessed at. These events are the evidence trail.

No query text, path, or row name is ever logged. Word count and character
count are enough to identify the shape of a query without exposing what the
owner typed.

## What is logged

| Event | Level | Fields | Meaning |
|---|---|---|---|
| `globalsearch.query` | Debug, **Warning when `elapsedMs >= 500`** | `phase`, `elapsedMs`, `rows`, `words`, `chars` | One whole-disk answer timed from the **last key** (including the 150 ms quiet wait), to the paint that used it. `phase=partial` is the name band painted before the path tail; `phase=final` is the completed answer. A query started by a settings/page refresh (no key) starts its clock at the send. |
| `globalsearch.stages` | Debug, **Warning when `totalMs >= 500` or `pathFailed=True`** | `totalMs`, `nameMs`, `nameRows`, `knownMs`, `partialMs`, `pathMs`, `pathRows`, `finalMs`, `keepMs`, `finalRows`, `matchPath`, `pathSkipped`, `pathFailed` | The source-side breakdown. `nameMs` is the Everything name band; `pathMs` the path-only band; `finalMs` ranking; `keepMs` the hidden-attribute checks on the shortlist; `knownMs` the Recent existence merge. |
| `globalsearch.paint` | Debug, **Warning when `elapsedMs >= 150`** | `elapsedMs`, `rows`, `sections` | One full screen paint: filter + list render + the closed management pages. A paint over the UI budget blocks typing. |
| `globalsearch.icon` | Debug, **Warning when `elapsedMs >= 100`** | `elapsedMs`, `kind` | One shell icon lookup on the STA icon worker. It runs off the UI thread, so this records how slow the shell was, not a UI freeze. |
| `globalsearch.open` | Information | `elapsedMs` | The whole shortcut-open step: local paint + `Show()` + focus. |
| `globalsearch.shown` | Information | `showMs`, `activateMs` | The two halves of a show: WPF `Show()` and the foreground handover. |
| `globalsearch.focus` | Information | `elapsedMs` | A refocus of the already-open window (the toggle path). |
| `globalsearch.query.cancelled` | Debug, **Warning when `elapsedMs >= 500`** | `elapsedMs` | A query superseded by a newer keystroke, and how long the abandoned query had been running. A burst of long cancels means the engine is behind the typist. |
| `key.dispatch` | Debug, **Warning when `queueMs >= 200`** | `queueMs` | Hook-thread to UI-thread wait. A high value means the UI thread was blocked **before** Global Search could even start the query. |
| `globalsearch.search.failed` | Warning | category/type/HRESULT | The whole-disk query failed. Existing event, unchanged. |

The Warning thresholds are private constants in `Services/AppLogger.cs`
(`SlowKeyDispatchMs` 200, `SlowSearchMs` 500, `SlowBandMs` 500,
`SlowPaintMs` 150). They are deliberately above the normal measured range, so
ordinary typing does not fill the log with warnings.

## How to read a slow case

1. **`key.dispatch queueMs` high** — the UI thread was busy before the search
   began. Look for a matching `globalsearch.paint` warning (row building) or a
   slow `globalsearch.icon` lookup (the shell, not the search). The query
   itself is not the cause.
2. **`globalsearch.stages nameMs` high** — Everything's name band was slow.
   This is the engine/index, not the app's ranking.
3. **`pathMs` high** — the path-only band was slow. The name rows should
   already be on screen (`phase=partial`); the owner is waiting only for the
   tail. If `phase=partial` is missing, the name band had no rows.
4. **`keepMs` high** — the hidden-attribute checks on the ranked shortlist were
   slow. This points at result paths on a slow, disconnected, or sleeping
   drive.
5. **`globalsearch.paint elapsedMs` high** — WPF row building or the filter is
   blocking the UI thread. Compare `rows` with the normal 100-row case.
6. **`globalsearch.query phase=final elapsedMs` high with a normal `stages`
   total** — the gap is the queue/UI hop, not the engine.
7. **`globalsearch.query.cancelled` over 3 s with no `globalsearch.stages`
   line for that request** — Everything never answered it. The native call is
   a blocking wait with no timeout, so no stage can be logged; this is the
   engine's own stall, not the app's ranking. Measured three times at
   6.7-11.5 s (2026-11-16 09:59, 2026-11-17 17:45, 2026-11-18 18:48 UTC);
   the same word answered in 0.1-0.3 s minutes later. Since 18/11/2026 the
   controller sends the same text three times, 3 s apart (`EngineAttempts`),
   the footer names the engine (`SlowEngineSentence`), and after the third
   unanswered wait the card carries `SilentEngineSentence`; that give-up
   shows as one `query.cancelled` at about 9 s, because the silent request
   cannot be cancelled.

## Where to find it

The shipped exe writes `%LocalAppData%\SwiftLocate\log.md`. Logs rotate as a
3-file ring — `log.md` (live), `log-1.md` (previous), `log-2.md` (oldest) —
and each file holds about 5 MB, so at most 15 MB is kept. When `log.md` is
full the oldest file is deleted, the other two shift down one name, and a new
`log.md` starts, so **`log.md` is always the newest** (the verification
scripts read it directly).
The Release exe logs Information and above, so a genuinely slow case is
present as a **Warning**;
the Dev exe also logs the Debug lines. Search the file for
`globalsearch.query`, `globalsearch.stages`, `globalsearch.paint`, or
`key.dispatch`.

A complete slow answer looks like this (real measurement, 2026-11-16):

```text
Debug globalsearch.stages totalMs=71;nameMs=56;nameRows=1431;knownMs=0;partialMs=0;pathMs=0;pathRows=0;finalMs=13;keepMs=2;finalRows=85;matchPath=True;pathSkipped=True;pathFailed=False
Warning globalsearch.stages totalMs=539;nameMs=52;nameRows=7;knownMs=0;partialMs=0;pathMs=451;pathRows=340;finalMs=34;keepMs=4;finalRows=84;matchPath=True;pathSkipped=False;pathFailed=False
```

The second line is the rare-word case: the name band had only 7 rows, so the
path band was fetched (451 ms). The early paint now shows those 7 name rows
while the tail is still running.

## What changed to make the slow case less likely

- **Early name-band paint** (`IPartialGlobalSearchSource`): the source ranks
  and reports the name band before asking for the path-only band. The
  controller paints it, then replaces it with the final answer. A rare word no
  longer waits for the slow tail before showing anything.
- **Window warm-up** (`GlobalSearchController.Warm`, called from
  `AppController.Warmup`): the Global Search window is built at idle, so the
  first shortcut does not pay the cold XAML/JIT bill (measured 276 ms in a
  fresh process).
- **Narrower 1–2 character name window**: a single letter asks for 5,000 name
  rows instead of 50,000; two characters ask for 20,000. From three characters
  on, the full 50,000-row window is kept, because that is where the owner's
  exact-name cases live (`publish` needed 1,000 rows on 2026-11-15).
- **Path-band fail-soft**: if the path tail fails after the name band has
  rows, the name rows stay on screen and the failure is logged at Warning
  (`pathFailed=True`). If the name band is also empty, the failure propagates
  so the existing "needs Everything" sentence is painted.
- **Slow-engine resend** (owner decision 18/11/2026,
  `GlobalSearchPhasePolicy.SlowEngineMs`/`EngineAttempts`): a whole-disk
  request still unanswered at 3 s is abandoned and the same text is sent
  again, three sends in total; the footer says the engine is slow, and after
  the third unanswered wait the card says it is not answering and what to do.
  It cannot jump the engine boundary's one-at-a-time queue, so it buys
  recovery from a lost reply, not a faster answer to a slow one.

- **Rows paint one screenful at a time** (18/11/2026): `globalsearch.paint`
  times only the row build; the WPF layout after it was the real freeze
  (85 rows = 410-780 ms in one block, twice per search). `GlobalSearchWindow.Render`
  now lays out the first 10 rows and queues the rest in 10-row batches at
  Background priority, below input, so no block exceeds ~55 ms.
- **Path break points only where needed** (18/11/2026, profiled per row
  part): the zero-width break after every `\` was two thirds of a row's
  layout (85 rows: 270-326 ms with, 90-140 ms without; wrap mode, font,
  tooltip, highlight runs and formatting mode made no difference).
  `FolderPathText.MayWrap` adds them only to a path that could overflow its
  line, so a path that fits looks the same and takes the fast text path.
- **Cached icons paint with the row** (18/11/2026): icons never blocked
  typing (whole icon phase: 48-126 ms of UI time, longest step 35 ms), but
  every row went through the worker and the 4-per-15 ms reveal, so 85 icons
  took 0.7-1.9 s to appear. `SystemFileIcons.TryGetCached` (dictionary only,
  no shell or disk call) now fills a seen type in the build: 85 cached icons
  in 4 ms. Only a miss (a new type, an unseen `.exe`/`.lnk`) goes to the
  worker.

## Known gaps not fixed in this pass

- (Closed 17-18/11/2026: `SHGetFileInfo` runs on the STA icon worker, and a
  cached icon needs no shell call at all.)
- `Directory.Exists`/`File.Exists` checks for Favourites/History/Recent still
  run per paint (local paths are cheap; a dead network path is not). The
  `globalsearch.paint` warning is the trigger to fix this next.
- The 150 ms debounce that delayed every paint was removed (2026-11-16). The
  owner's 2026-11-17 phased-loading step adds a different pause: a 150 ms
  **quiet wait** before the whole-disk query only
  (`GlobalSearchPhasePolicy.QuietWaitMs`; the local lists and the skeleton
  paint on the key). The name band is then asked, and the whole-disk path tail
  keeps its 250 ms quiet window inside `EverythingGlobalSearchSource`
  (`PathBandSettleMs`). The Recent existence checks answer from a 2-second
  memo (`StillAlive`). A key that returns after more than 50 ms is now a
  defect, not the expected debounce.
