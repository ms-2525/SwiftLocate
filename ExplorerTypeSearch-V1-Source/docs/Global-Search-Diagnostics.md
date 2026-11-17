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
| `globalsearch.query` | Debug, **Warning when `elapsedMs >= 500`** | `phase`, `elapsedMs`, `rows`, `words`, `chars` | One whole-disk answer from the keystroke to the paint that used it. `phase=partial` is the name band painted before the path tail; `phase=final` is the completed answer. |
| `globalsearch.stages` | Debug, **Warning when `totalMs >= 500` or `pathFailed=True`** | `totalMs`, `nameMs`, `nameRows`, `knownMs`, `partialMs`, `pathMs`, `pathRows`, `finalMs`, `keepMs`, `finalRows`, `matchPath`, `pathSkipped`, `pathFailed` | The source-side breakdown. `nameMs` is the Everything name band; `pathMs` the path-only band; `finalMs` ranking; `keepMs` the hidden-attribute checks on the shortlist; `knownMs` the Recent existence merge. |
| `globalsearch.paint` | Debug, **Warning when `elapsedMs >= 150`** | `elapsedMs`, `rows`, `sections` | One full screen paint: filter + list render + the closed management pages. A paint over the UI budget blocks typing. |
| `globalsearch.query.cancelled` | Debug, **Warning when `elapsedMs >= 500`** | `elapsedMs` | A query superseded by a newer keystroke, and how long the abandoned query had been running. A burst of long cancels means the engine is behind the typist. |
| `key.dispatch` | Debug, **Warning when `queueMs >= 200`** | `queueMs` | Hook-thread to UI-thread wait. A high value means the UI thread was blocked **before** Global Search could even start the query. |
| `globalsearch.search.failed` | Warning | category/type/HRESULT | The whole-disk query failed. Existing event, unchanged. |

The Warning thresholds are private constants in `Services/AppLogger.cs`
(`SlowKeyDispatchMs` 200, `SlowSearchMs` 500, `SlowBandMs` 500,
`SlowPaintMs` 150). They are deliberately above the normal measured range, so
ordinary typing does not fill the log with warnings.

## How to read a slow case

1. **`key.dispatch queueMs` high** — the UI thread was busy before the search
   began. Look for a matching `globalsearch.paint` warning (row building) or
   icon work; the query itself is not the cause.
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

## Where to find it

The shipped exe writes `%LocalAppData%\SwiftLocate\log.md` (rotated as
`log-1.md`, `log-2.md`, … once it reaches about 5 MB). Once `log.md` is full
the live file is a numbered sibling, so read the **newest `log*.md` by
last-write time** (the verification scripts do this), not always `log.md`.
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

## Known gaps not fixed in this pass

- `SHGetFileInfo` icon extraction still runs on the UI thread in the shared
  `IconReveal` batches (AI_LEDGER tech debt 14). It is damage-limited, not
  eliminated; a slow icon can still show up as a `key.dispatch` warning.
- `Directory.Exists`/`File.Exists` checks for Favourites/History/Recent still
  run per paint (local paths are cheap; a dead network path is not). The
  `globalsearch.paint` warning is the trigger to fix this next.
- The 150 ms debounce is gone (2026-11-16): the name band is asked on the
  keystroke, and only the whole-disk path tail waits for a 250 ms quiet window
  inside EverythingGlobalSearchSource (PathBandSettleMs). The Recent
  existence checks now answer from a 2-second memo (StillAlive).
