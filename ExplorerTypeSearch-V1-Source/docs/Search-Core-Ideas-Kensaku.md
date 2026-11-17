# Search Core Ideas from Kensaku — research note

**Status:** research note / backlog, not approved, **not part of Step 1**
**Source:** [yjid/kensaku](https://github.com/yjid/kensaku) (MIT), checked 17/11/2026
**Why this exists:** the owner asked whether Kensaku's speed can inspire SwiftLocate. This note records what it does, what is worth borrowing, what is not, and how to prove any of it before changing the app.

> **Do not mix this with Step 1.** Step 1 is the UI work already approved in
> `docs/Global-Search-Phased-Loading-Logic.md` (quiet wait, two stages, skeleton,
> lag-free input). The only item from this note that belongs in Step 1 is the
> **first-frame skeleton** in Section 6.

---

## 1. What Kensaku does

Kensaku is a Rust + Tauri launcher. It owns its index; it does not ask another
program for results on each keystroke.

| Layer | What it uses |
|---|---|
| Durable metadata | SQLite in WAL mode |
| Hot filename path | A compact in-memory arena: a 64-byte node per file, concatenated folded names, a path index, and a 64-bit character bloom per name |
| Filename matching | `nucleo-matcher` fuzzy search over the arena, with the character bloom as a prefilter and top-k selection |
| Content | Tantivy BM25 index, extractors, OCR, static semantic vectors |
| Updates | Its own walker, filesystem watcher, SQLite delta buffer, rename/delete handling |
| Clients | Desktop app, CLI, MCP |

Why it is fast: a keystroke scans an in-process array. There is no per-keystroke
IPC, no 50,000-row path copy from another process, and no global engine gate.

### Its own measured numbers

| What | Result |
|---|---|
| Name search, 100k files, Windows, default threads | 17–19 ms average (best 8.3 ms) |
| Same, 4 threads | 3.1 ms average |
| Name search, 100k files, Linux warm | 1.3 ms average |
| Metadata, 100k files | 12.2 MB (128 bytes per entry) |
| 1M-entry metadata arena | ~91 MB RSS delta |
| 100k full query path | ~24 ms |
| 1M full query path | p50 ~207 ms (isolated fuzzy 3.5–5.2 ms) |
| Windows fresh walk, 100k files | 9.3–10 s |
| 1M files | **extrapolated, not measured** |

The vendor is explicit: the 1M figures are a planning budget, not a guarantee.
At 1M, a full query path is ~207 ms, not 3 ms. Do not read “100k in milliseconds”
as “3.4M in milliseconds”.

---

## 2. What SwiftLocate does today (the measured bottleneck)

From the live log on this machine (17/11/2026):

| Stage | Time |
|---|---|
| Name band (2 rows) | 34–64 ms |
| Existing safety pause before the path scan | 250 ms |
| Everything path scan (4,583 rows) | 279–302 ms |
| Ranking | 11–56 ms |
| Keys waiting to reach the window | up to 580 ms |

The index lookup inside Everything is not the main cost. The cost is the SDK
copying every matching full path into the app and the client ranking after a
name-sorted, capped fetch. The 50,000 / 4× / 5,000 / 20,000 windows exist to
keep that copy bounded.

Kensaku removes that cost by keeping the filename metadata in its own process
and searching it directly.

---

## 3. What is worth borrowing

| Idea | Why it helps SwiftLocate | Risk |
|---|---|---|
| **Character bloom per name** | A 64-bit mask of the characters in a name rejects most entries before any scoring. Cheap, small, easy to port to C#. | Needs a local index to scan; useless while the rows still come from the SDK. |
| **Top-k selection** | Keep the best 85 rows while scanning instead of sorting 50k. Makes a much larger candidate set affordable. | The current ranker is only 11–56 ms; this is a smaller win than removing the path copy. |
| **Arena layout** | A 64-byte node + concatenated names + a path index is far smaller than a `string` per path. At 3.4M entries, expect roughly 300–500 MB, not 12 MB. | Memory; 3.4M is 34× Kensaku's 100k reference. |
| **File-ID identity + delta buffer** | If we ever build a mirror, a rename must update one row, not re-index a subtree. This is how a mirror stays correct. | Needs a watcher or the USN journal; that is the hard part. |
| **Exact/prefix first, fuzzy later** | We already have tiers; Kensaku confirms the order. | None. |
| **Fuzzy typo tolerance** | A future product feature; nice, not the current pain. | Fuzzy over 3.4M paths is more expensive than exact/contains; measure before adding. |

## 4. What is **not** worth borrowing

- **OCR, full-text, semantic search, MCP** — a different product, not the
  bottleneck.
- **A Rust/Tauri rewrite** — a different app, not an optimisation.
- **A full crawler beside Everything** — duplicates the one thing Everything
  already does well, including USN-journal updates.
- **The 100k performance claims at 3.4M** — Kensaku's own docs warn against
  extrapolating.
- **SQLite FTS5 trigram as the filename index** — their own 1M benchmark shows
  ~918 MB and 22 s to build; too heavy for a launcher.

---

## 5. How it would help SwiftLocate (to be measured, not promised)

A read-only **in-memory mirror of Everything's names and paths** could:

1. Remove the per-keystroke Everything path scan and the SDK row copy.
2. Remove the static-gate contention that makes keys wait up to 580 ms.
3. Let the app search the **whole** name/path answer and keep the best 85 with
   top-k, instead of relying on a capped, name-sorted window.
4. Make the existing caps display/candidate heuristics rather than the only way
   a late-named row can be seen.

Expected, **not measured yet**:

| Measure | Current | Mirror target (spike) |
|---|---|---|
| Query latency for `vsr papa office` | ~600 ms to final | < 50 ms |
| Per-keystroke SDK copy | 4,583 paths | none |
| Memory | Everything ~319 MB | +300–500 MB estimate |
| Freshness | Everything's index | depends on the update path |

The update path is the gate. A mirror seeded once at startup goes stale the
moment a file is created, renamed or deleted. Kensaku solves that with its own
watcher; SwiftLocate would need the **USN journal** (what Everything uses) or a
reliable sync. Without that, the mirror reintroduces exactly the “required
result not showing” bug.

### Proposed sequence

1. **Step 1** — the UI work already approved: quiet wait, two stages, skeleton,
   lag-free input. No result changes.
2. **Step 2** — the cache and the name-anchor band: keeps Everything fresh,
   removes most repeat scanning, much smaller risk.
3. **A measured spike** — seed a compact in-memory mirror from Everything once,
   answer `vsr papa office` in-process, and measure load time, memory, query
   latency and freshness. Stop if it is over ~400–500 MB or not clearly faster.
4. **Only if the spike wins** — design the USN-journal update path and the
   fallback to Everything. A mirror is a product-level commitment, not a tweak.

**Recommendation:** do Step 1 and Step 2 first. Treat the mirror as a future
architecture decision backed by a measurement, not a replacement for the current
work.

---

## 6. UI: first-frame skeleton and calm loading

This is the one part of this note that belongs in **Step 1**. The owner's report:
when the global hotkey opens the window, the text inside flickers while it
loads. It should open on a stable skeleton instead.

### The cause

The window can paint its previous visual state for one frame before the
controller resets the query and repaints. Rebuilding the whole-disk rows on the
first frame makes that flash longer. The 85-row rebuild is also what blocks the
input while typing.

### The rule

**The first frame is the final state for that moment, never a flash of text that
is about to be replaced.**

- **Hotkey with an empty box:** the window opens with the search box focused and
  the local Favourites / History / alias lists. No skeleton, no old disk rows.
- **Hotkey with a query restored or a search about to start:** the window opens
  with the search box focused and the **skeleton** in the whole-disk area. The
  old disk rows from the previous session are never shown first.
- **Typing:** the first key clears the old disk rows and shows the skeleton; the
  text and caret stay immediate.
- **Skeleton shape:** 3–5 fixed-height rows, no icons, not selectable, no layout
  shift, no spinner that moves the list. A gentle opacity pulse is allowed.
- **Arrival:** the skeleton is replaced by the name rows, then the path rows
  below the divider. A short fade-in is allowed.
- **Reduced motion:** if Windows animations are off, no pulse and no fade; the
  skeleton is static. One presenter owns the animation and the row height.
- **No icon work on the typing path:** text and skeleton first, real Explorer
  icons after, through the existing reveal.
- **First open is pre-warmed:** the window and the global shortcut are prepared
  at startup, so the first `Ctrl Ctrl` does not pay the ~500 ms install seen in
  the log.

### Why it matters

A stable skeleton makes the app feel instant even when the path stage takes
300–600 ms. It also removes the flash of stale text, which is the “wrong result”
the owner is worried about. The skeleton is a placeholder, not a result: it can
never be selected, opened or mistaken for a match.

---

## 7. Bottom line

- Kensaku validates the **own compact index** direction; it is not a drop-in.
- Borrow the character bloom, top-k, arena layout and file-ID/delta discipline.
- Do not borrow the crawler, OCR/content stack, Tauri rewrite or its 100k claims
  at 3.4M.
- Keep Step 1 and Step 2 as the near-term wins; prove a mirror with a spike
  before committing to it.
- Add the **first-frame skeleton** to Step 1 now; it is UI polish with no result
  change and directly fixes the flicker the owner sees.
