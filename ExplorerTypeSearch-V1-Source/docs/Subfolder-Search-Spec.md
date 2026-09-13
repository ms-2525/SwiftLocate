> **GATE — READ FIRST:** Ship this feature ONLY if it costs **≤ 50 ms extra
> anywhere** (every keystroke-to-paint path, ON vs OFF on the same machine):
> if any measured path regresses by more than 50 ms, the feature does NOT
> ship — it stays behind the default-OFF toggle or is removed per §4.
> This gate outranks every other requirement in this doc.

# Subfolder Search — End-to-End Spec (for AI agents)

> **Status:** SPEC ONLY — no production code changed.
> **Authority:** additive to `docs/BRD.md` / `docs/TDD.md` / `docs/TEST-PLAN.md`.
> Where this doc conflicts with the current direct-children-only rule, this doc
> wins **only when the subfolder toggle is ON**; when OFF, shipped behaviour
> (`parent:` direct-children-only) is byte-identical.
> **Prototype (final visual reference):** `prototype-subfolder-wireframe.html`
> (repo root of `ExplorerTypeSearch-V1-Source`) — single polished Variant A,
> interactive (type/filter, ↑/↓, lens menu with working subfolder toggle).
> What the prototype shows wins on visual detail.

## 1. Requirement (owner discussions, consolidated)

1. **Toggle in the lens (search-icon) menu:** "Subfolders ON/OFF".
   Default **OFF**, **remembered across restarts** (persisted).
2. **When ON:** results = direct-children hits FIRST, then a **divider**,
   then subfolder (recursive) hits — never interleaved.
3. **Subfolder rows show the extra path** from the current folder
   (e.g. `recent\new\`) in a **different (muted) color**; matched words in
   that path highlight the same blue as name matches.
4. **Match scope for subfolder rows:** file name **AND** extra relative path
   from the current window (AND/OR mode still applies per word).
   Example: current folder `...\pdfs\`, file
   `...\pdfs\recent\new\finder.pdf`, query `recent finder` with AND →
   MUST match (`recent` hits the relative dir, `finder` hits the file name).
5. **Split:** reserved 50/50 of `MaxResults` by default — e.g. limit 20 →
   up to 10 direct + up to 10 subfolder. The 50% is a **single tunable
   constant** (`SubfolderShare`), changeable to `0` for overflow mode:
   `0` = no reservation; direct fills up to `MaxResults` first, subfolder
   rows show **only in leftover slots**.
6. **Modularity:** the feature is removable by deleting its files plus its
   clearly-marked integration regions, **without touching the existing
   code path** (OFF = single direct-children query, today's exact behavior).
7. **Speed:** no filesystem walk, no custom index — Everything indexed
   queries only. No UI-thread blocking, no hook-thread work.

## 2. UX contract

- Lens menu row (same two-line + pill chrome as Match/Max/Size rows,
  placed after the Max-results row): title `Include subfolders`,
  subtitle `OFF · Click to turn on` / `ON · Click to turn off`, pill
  `OFF`/`ON`.
  AutomationIds: `ExplorerTypeSearch.SubfoldersToggle`
  (+ row `ExplorerTypeSearch.Subfolders`).
- Divider row: non-selectable, non-activatable, skipped by Up/Down/Home/End.
  Text: `Subfolders · N of M` (thin rules either side, hint-colored label).
  AutomationId: `ExplorerTypeSearch.SubfolderDivider`.
- Subfolder row: line 1 = file name (existing highlight); line 2 =
  `<relative-dir>\` (e.g. `recent\new\`) — NO arrow/glyph prefix — in
  `SubPathForeground` token (new App.xaml token, muted blue-gray `#8DA2B8`,
  12px semi-italic), matched words in `MatchHighlight`.
  AutomationId per row: existing pattern + `...SubPath` on the path line.
- Keyboard/mouse activation identical to direct rows
  (`ExplorerSelectionService`: files `OpenPath`, folders navigate/select).
- Status bar: `Showing A+B=N` when both groups present (all three numbers
  bold; subfolder count `B` additionally semi-italic, echoing the italic
  subpath rows; NO spaces around `+`/`=`). Single-group cases keep the
  existing `N results` / `Showing the top N` wording unchanged.
- Empty states: OFF → today's cards. ON with zero hits in both groups →
  `No match found`. ON with direct-only hits → no divider rendered.
- Popup scale transform applies to new rows/divider (inside `RootScaleHost`);
  lens `ContextMenu` transform unchanged.

## 3. Search semantics

- **OFF (default):** single query, today's exact string:
  `parent:"<folder>\" w1 w2 …` (per-word escaped AND join).
- **ON:** two scoped Everything queries, serialized through the existing
  STATIC SDK gate, same `CancellationToken`:
  - Q1 direct: `parent:"<folder>\" w1 w2 …` (unchanged builder).
  - Q2 recursive: `"<folder>\" w1 w2 …` (bare quoted scope = recursive;
    same per-word escaping; new `SubfolderQueryBuilder`, no raw concat).
  - OR mode: existing fan-out stays in the orchestrator; the decorator
    applies per-word single-word scoped calls for Q1/Q2 identically —
    no OR-query syntax is ever emitted.
- **Client-side ground truth** (both groups, in-memory over ≤200 rows):
  - Direct group: today's `SearchResultRanker` name-only filter/rank.
  - Subfolder group (`SubfolderRanker`): keep a candidate iff **every**
    (AND) / **any** (OR) word appears in `FileName ∪ RelativeDir`
    (case-insensitive; `RelativeDir` = parent path minus folder prefix,
    e.g. `recent\new\`). Rank: whole-phrase-in-name → phrase-in-name-or-path
    → all-words-in-order (across name+path) → all-words-any-order →
    (OR partials), then alphabetical. **Direct group always renders above
    the subfolder group** regardless of tier.
- **Split math** (single owner: `SubfolderSearchOptions`):
  `subCap = floor(MaxResults * SubfolderShare)`,
  `directCap = MaxResults - subCap`, with `SubfolderShare` default `0.5`,
  range `[0, 0.9]`. `Share = 0` = overflow mode: direct takes up to
  `MaxResults`, subfolder fills only `MaxResults - directShown` leftover
  slots. Fetch budget per group = 100 (existing `FetchLimit`), then
  group-rank, then group-cap, then concatenate.
- Escaping/tokenizing: reuse `EverythingQueryBuilder.Tokenize` + per-word
  escaping (single word source — never a second tokenizer).

## 4. Modularity design (removal without touching the existing path)

New files ONLY (prefix `Subfolder` — no `*V2/*New` renames of existing files):

| File | Owns |
|---|---|
| `Services/SubfolderSearchOptions.cs` | `IncludeSubfolders` (default false) + `SubfolderShare` (default 0.5) + split math + nested `subfolders` JSON load/save |
| `Services/SubfolderQueryBuilder.cs` | recursive scoped query string only |
| `Services/SubfolderRanker.cs` | relative-dir match + tier rank + group cap |
| `Services/SubfolderSearchDecorator.cs` | `ISearchService` decorator: OFF → pure pass-through to inner service (one call, byte-identical); ON → Q1+Q2 + merge + split caps; recursive failure → direct-only + log (fail-soft) |
| `UI/SubfolderTemplates.xaml` | divider style + two-line row path style + `SubPathForeground` token reference |
| `tests/.../Subfolder*.cs` | builder/split/rank/merge/divider-nav tests |

Marked integration regions (each `// SUBFOLDER-EXT: start/end — delete
with the Subfolder feature`):

1. `AppController.CreateDefault`: `inner → new SubfolderSearchDecorator(inner, options)` (one line).
2. `SearchSettings`: nested `"subfolders":{"include":bool,"share":double}` load/save (additive; old files → defaults; removal restores today's 3-key shape).
3. `SearchPopup` lens menu: one additive `MenuItem` + `SubfoldersToggled` event; `SetResults` gains an additive branch rendering `SubfolderRow` (name + RelativeDir) and the divider — existing row path untouched.
4. `App.xaml`: one `SubPathForeground` token.

**Removal procedure:** (1) delete the five `Subfolder*` files + their tests;
(2) delete the four marked regions; (3) rebuild
`dotnet build -p:Platform=x64 -warnaserror` + `dotnet test -p:Platform=x64`.
No other file references `Subfolder*` after step 2 (enforced by grep in tests).

## 5. Threading / perf / reliability (must-haves)

- Hook callback: untouched (no search/COM/UI there).
- SDK gate: both scoped queries go through the existing STATIC
  `SemaphoreSlim`; process-global ordering preserved.
- Stale guards: decorator takes the orchestrator's per-request token;
  `IsCurrentRender` still owns every paint — a late Q2 can never overwrite
  a newer query.
- Failure: Q2 throw → log `Everything.QueryFailed` + render Q1 only
  (never `Search error` when direct hits exist).
- Perf budget (the §0 gate, binding): ON adds at most one extra bounded
  indexed query (`SetMax` 100 each); merge/rank is O(≤200) string scans;
  icon deferral (`IconRevealDelayMs`), optimistic paint, and `VisibleCap`
  50 unchanged. Measured ON-vs-OFF delta on EVERY timed path
  (query dispatch, fetch, render, end-to-end keystroke→paint) must be
  **≤ 50 ms** (p50 AND p95, same machine + fixture) — else no ship.
- Privacy/logging: log counts/timings/group only — never query text or paths.

## 6. Test plan (additive, never weaken existing tests)

- Unit: recursive escaping (spaces/quotes/wildcards/brackets/unicode);
  split math incl. `Share=0` overflow + `Share=0.5` 20→10/10 + odd limits;
  relative matching incl. the owner case
  (`pdfs\recent\new\finder.pdf`, query `recent finder`, AND → hit;
  query `recent` alone → hit via path; query `zzz` → miss);
  merge order (all direct above all sub); divider skipped by nav model.
- Integration (live Everything): fixture `pdfs\{a.pdf, recent\new\finder.pdf}`;
  assert OFF excludes `finder.pdf`, ON includes it after the divider.
- UI: AutomationIds present; divider not focusable/clickable-to-activate;
  subpath uses `SubPathForeground`; scale transform covers new rows.
- Perf (§0 gate): ON two-query p50/p95 vs OFF single-query on the same
  machine + fixture; assert **≤ 50 ms delta on every timed path**, else
  FAIL; soak: 1k rapid keystrokes, no handle/thread growth.
- Removal test: script greps `Subfolder` outside `Subfolder*` files +
  marked regions after simulated removal (CI guard against entanglement).

## 7. Open decisions

1. ~~Wireframe variant: owner picked **A** (divider + two-line path, no
   arrow) — locked, prototype is final.~~ DONE 2026-09-13.
2. Whether `SubfolderShare` gets lens-menu UI (slider) or stays a
   config constant — default: constant only.
3. Depth limit for recursion — default: unlimited (Everything-bounded).

## 8. Acceptance

- OFF: build + full suite green with today's snapshots (no pixel/text change).
- §0 gate: measured ON-vs-OFF ≤ 50 ms on every timed path (p50 + p95) —
  binding on ship, not advisory.
- ON: owner fixture `pdfs\` + `recent finder` returns direct hits, divider
  (`Subfolders · N of M`), `recent\new\finder.pdf` with muted semi-italic
  relative path (no arrow); status reads `Showing A+B=N` with `B`
  semi-italic; 20-limit shows ≤10+≤10; `Share=0` shows subfolder only in
  leftover slots.
- Removal procedure executed once on a branch with green build/tests.
