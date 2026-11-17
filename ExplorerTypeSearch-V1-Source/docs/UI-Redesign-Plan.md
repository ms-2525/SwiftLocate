# UI Redesign — Implementation Plan (approved 17/11/2026)

> **Status:** PLAN ONLY. Nothing here is built yet.
> **For:** the next agent session. Read this after `AGENTS.md`,
> `CURRENT_STATE.md` and `AI_LEDGER.md` §4.
> **Owner approval:** given in chat on 17/11/2026 after seeing
> `assets/screenshots/mock-redesign-results.png`,
> `mock-redesign-loading.png` and `mock-redesign-global-search.png`.
> **Scope gate:** visual system only. No business rule, no new setting, no new
> screen, no data change, no size/date columns.

---

## 1. What the owner approved, in one paragraph

One visual language across all five windows: **Inter for reading, JetBrains
Mono only for shortcut chips, type badges and counts**; **one neutral surface
ladder with a single hairline and a 1px inner top sheen** instead of a diagonal
gradient and a 14-hue badge rainbow; **borderless filled key chips**;
**selection as a soft wash plus a 2px left bar, with graphite — not blue — as
the selection colour**; **one button family and one tooltip surface**; and
**one motion system** (160 / 280 / 520 ms, one decelerating curve) applied to
window openings, result lists, skeletons and menus. Paths become plain grey
instead of italic.

All of it lives in **one central design system**: primitives, semantic tokens,
control styles and surface styles in named files, a written contract any agent
can read, and a test that fails the build when a colour, radius, font size or
duration is hard-coded outside the system. **Working code is not rewritten** —
see the triage rule in §3A.

**Explicitly rejected / out of scope**

| Item | Owner's word |
|---|---|
| Size and date columns in results | "i don't want the size and date as of now" |
| Motion GIF artifact | "Do not generate the gif!!!" — do not create one |
| Shrink-to-fit popup height | Keep the current resizable, remembered height |
| Rotating placeholder text | Discussed as a bonus, not approved; the placeholder stays static |
| Row height / density change | The mock's 46 px rows were illustrative; current heights stay (note in §3) |
| Tray menu | Left to Windows; not themed |
| Light theme, glass, thumbnails, grid view, home tiles, shortcuts sheet | Not approved in this pass |

---

## 2. Lane and freeze

- **LANE:** `feature` (owner-approved visual behaviour, no business rule).
- **Logic Sheet:** not applicable — nothing here computes, validates or stores
  anything. This file plus the written design contract is the freeze. Record
  that reasoning in `CURRENT_STATE.md` so the next audit does not ask for a
  Logic Sheet.
- **Do not touch** `docs/Global-Search-Phased-Loading-Logic.md` or its pending
  owner screen check. Global Search **Step 2 (reuse cache) is still not
  started** and stays that way.

**Read order for any UI change:** `AGENTS.md` → `CURRENT_STATE.md` →
`AI_LEDGER.md` §4 → `docs/DESIGN-SYSTEM.md` → this plan. An agent that has not
read the design contract does not edit a UI file.

**Reference:** Kensaku (`github.com/yjid/kensaku`) is the reference for
**principles only** — the type/meta split, one motion curve, hairline depth, a
quiet skeleton, shortcut chips. No code, assets, CSS or brand material is
copied: it is a Tauri/React app and this is WPF. The three mock PNGs in
`assets/screenshots/` are the authority for what this app should look like.

**Non-negotiable rules**
1. **One system.** A design value (colour, font size or weight, radius, line
   width, duration, shadow) may exist only in `UI/Design/Tokens.xaml` or
   `Motion.cs`. No exceptions, no local "temporary" values.
2. **Keep what works.** The triage table in §3A decides per element. Working
   code that already matches is not rewritten; a tokenised value that is
   off-system is fixed at the token, never at its call sites.
3. **No synonyms.** A missing value gets a new token and a doc line — never an
   inline literal, and never a second name for an existing token.
4. **Prove it.** A visual change ships with a test (token, style or render
   assertion) or with a before/after screenshot plus the owner click-through.
5. **The doc cannot drift.** `DesignSystemDocTests` fails if a token in
   `Tokens.xaml` is missing from `DESIGN-SYSTEM.md`, or if the doc names a token
   that does not exist.
6. **No new dependency or asset** (font, icon set, effect) without its licence
   filed in `THIRD-PARTY-NOTES.md` in the same slice.

---

## 3. Current state (verified, so the next session does not re-discover it)

### Typography
- The **whole app is JetBrains Mono**. `App.xaml` sets the implicit styles for
  `Window`, `TextBlock`, `TextBox` and `Run` to `AppMonoFontFamily`
  (`./Assets/Fonts/#JetBrains Mono, …`). This is the single biggest reason the
  app reads as a developer tool rather than a finished product.
- `Assets/Fonts/*.ttf` is already a `Resource` glob in
  `ExplorerTypeSearch.csproj`, so adding a font file needs no csproj change
  except the licence link.
- `AppTheme.MonoFontFamily()` and `AppTheme.EmphasisFontStyle()` are the
  code-side accessors. `EmphasisFontStyle` = Italic and is used for result
  paths in `GlobalSearchWindow.BuildRow`, `FolderPanelWindow.BuildRow` and the
  popup.

### Colour and surfaces (what is there today)
- `PopupBackground` is a **diagonal gradient** `#282828 → #1B1B1B`.
- Every window border is the same **14% white hairline** `#24FFFFFF`.
- `SelectedBackground` is a solid **`#333333`** block; `HoverBackground`
  `#2B2B2B`. Neither is animated.
- The app carries **14 file-type pill colours** (PDF, Word, Excel, PowerPoint,
  Folder, Text, Code, Image, Audio, Video, Archive, Executable, Shortcut,
  Database, System, Font, Other) — a rainbow on a three-row list.
- Scrollbars are `#454545` / `#555555` / `#666666` on a transparent track.
- `MatchHighlight` `#72B4FF` is the only accent; it paints the caret and the
  matched letters.
- Curated list colours are an **owner decision (2026-11-17)** and do not
  change: Favourites pink, History grey, Recent amber, My lists purple, Folder
  aliases green; folder panel Open yellow / Favourites pink / History grey.
- Whole-disk rows keep the **real Explorer icon** (owner row-icon policy).
- No `DropShadowEffect`, no `BlurEffect` anywhere (verified by grep).

### Tokens that change (all declared in `App.xaml`)
| Token | Today | Target |
|---|---|---|
| `AppUiFontFamily` | — | `./Assets/Fonts/#Inter, Segoe UI` |
| `PopupBackground` | gradient `#282828→#1B1B1B` | flat `#1E1E20` |
| `QueryBarBackground` | `#292929` | `#27272A` |
| `HoverBackground` | `#2B2B2B` | `#0DFFFFFF` |
| `SelectedBackground` | `#333333` | `#10FFFFFF` |
| `SelectedBarBrush` | — | `#80F5F5F7` |
| `PopupBorder` | `#24FFFFFF` | `#1FFFFFFF` |
| `DividerBrush` | — | `#14FFFFFF` |
| `InnerSheenBrush` | — | `#0DFFFFFF` |
| `MutedText` | `#858585` | `#98989D` |
| `SecondaryText` | `#B9B9B9` | `#C7C7CC` |
| `HintText` | `#777777` | `#77777E` |
| `SubPathForeground` | `#8DA2B8` | `#8A8A91` |
| `ScrollThumb`/`Hover`/`Pressed` | `#454545`/`#555555`/`#666666` | `#33FFFFFF`/`#4DFFFFFF`/`#66FFFFFF` |
| `KeyCapBackground` | `#292929` | `#12FFFFFF` |
| `KeyCapBorder` | `#454545` | `#1AFFFFFF` (bottom edge only) |
| `KeyCapText` | `#999999` | `#A8A8AE` |
| `KeyCapHeight` | `16` | `18` |
| `KeyCapPadding` | `6,0` | `5,0` |
| `QueryFontSize` | `16` | `19` |
| `PopupCornerRadius` | `7` | `12` |

Keep the **key names** — `FolderPanelWindowRenderTests` compares against
`Application.Current.TryFindResource("SelectedBackground")`, so the name may
not move.

### The colour rules behind the numbers
1. **One neutral ladder, no hue in the chrome.** Chrome is graphite only. The
   only saturated colours left are (a) the five curated list colours the owner
   chose, (b) the four Office document badges, (c) danger/warning/success
   status, (d) the match/caret blue.
2. **Blue is functional, never decorative.** It marks what matched and where
   the caret is. Selection and hover are white washes over graphite — the
   macOS/Linear convention, and the reason a selected row stops shouting.
3. **Type badges keep meaning, lose variety.** PDF red, Word blue, Excel green,
   PowerPoint orange, a folder amber: these are recognisable and match
   Explorer. Every long-tail type (code, image, audio, video, archive,
   executable, shortcut, database, system, font, text, other) collapses to one
   neutral badge. 6 colours instead of 17.
4. **Depth is a hairline plus a sheen**, not a bevel, not a gradient, not a
   glow. The panel edge is 12% white; a 1px 5% white line sits inside the top
   edge as if lit from above.

### Key caps
`KeyCapBorderStyle` in `App.xaml` is 22×16, 1px full border, 4px radius.
The arrow, Enter and Esc glyphs are **vector Paths**, not text
(`SearchPopup.xaml` window resources + `KeyCapIconStyle`), so changing the
font does not affect them — only the lettered caps and the hint labels.

### Selection
- `SearchPopup` selection lives in XAML (`ListBoxItem` styling; 25
  `SelectedBackground` references).
- `GlobalSearchWindow.BuildRow` and `FolderPanelWindow.BuildRow` set
  `Background` on a `Border` in code, with `Tag = selected`.
- No 2px bar exists anywhere today.

### Controls and tooltips (verified)
- **There is no `Button` style in `App.xaml`.** Settings actions are hand-built
  `Border`s in `GlobalSearchWindow.xaml.cs`: `BuildGlyphButton` (26×20 filled or
  22×20 outline, radius 6, instant hover swap, disabled 0.25), `BuildTextButton`,
  `BuildFavouritesManageButton`, `BuildAliasRulesButton`. Each picks its own
  size and padding.
- `SearchPopup.xaml` carries **12 local styles** (mode button, menu item,
  slider, etc.), so the same idea is expressed several ways.
- Tooltips are already custom (`App.xaml` implicit `ToolTip` style: QueryBar
  background/border, 11 px, padding 10,8, radius 9, no shadow). They will follow
  the new tokens automatically but need the raised surface, the sans font and a
  consistent radius.
- There is no keyboard focus ring anywhere.

### Design system and what is hard-coded today (measured)
The app is already **mostly tokenised** — `AppTheme` is the code-side accessor
and most colours, sizes and corners come from `App.xaml`. Outside `App.xaml`
there are only:
- **3** raw hexadecimal colours (2 in `SearchPopup.xaml`, 1 in
  `GlobalSearchWindow.xaml`);
- **44** hard-coded corner radii (22 in `GlobalSearchWindow.xaml.cs`,
  7 `SnippetWindow.xaml`, 7 `SearchPopup.xaml`, 5 `FolderPanelWindow.xaml.cs`,
  3 `SnippetWindow.xaml.cs`);
- **93** literal font sizes (49 `GlobalSearchWindow.xaml`, 22
  `GlobalSearchWindow.xaml.cs`, 18 `SnippetWindow.xaml`, 2 each in
  `SnippetWindow.xaml.cs` and `FolderPanelWindow.xaml`/`.cs`).

That is a finishable migration, not a rewrite. Everything already correct stays.

**The one rule:** a *design decision* (colour, type size, radius, duration, line
weight, shadow) may exist only as a token. *Layout geometry* that is genuinely
one-off (a 40 px icon column, a 2 px hit inset, vector path data) stays local
and is listed as allowed in the guard.

**Triage rule — applied per element, not per file**

| State of the element | Action |
|---|---|
| Already tokenised and visually consistent | **Leave untouched.** Do not rewrite working code |
| Tokenised, value off-system | Change the token value only — never the call sites |
| Literal, visually correct | Replace the literal with the existing token, no visual change |
| Literal and off-system | Apply the design system |
| One-off geometry (icon path, hit area, column width) | Stays local, documented as allowed |

**Radius scale — four steps, each with one job.** Today the app uses
4 / 6 / 7 / 9 / 11 / 12 plus inline 2 / 4 / 5.
| Token | Value | Used for |
|---|---|---|
| `ChipCornerRadius` | 4 | key caps, type badges |
| `ControlCornerRadius` | 6 | buttons, icon buttons, small controls |
| `RowCornerRadius` | 9 | result rows, fields (incl. the query bar), tooltips |
| `PanelCornerRadius` | 12 | windows, panels, dialogs |

`PopupCornerRadius` 7 → 12; `QueryBarCornerRadius` 11 → 9; `SmallCornerRadius`
stays 9 (it is the row step); `KeyCapCornerRadius` stays 4. The 2 px values in
`SearchPopup.xaml` are the **selection bar** and a 2 px state mark, not radii.

**Border rule.** Chrome is **1 px, always**. Three line colours only:
`LineEdge` 12% (panel edge), `LineDivider` 8% (section rules), `LineSheen` 5%
(inner top). 2 px is reserved for state (selection bar, focus ring). No 3 px+
border, no bevel, no double border.

**Type scale — six sizes, three weights.** `Meta 10`, `Status 11`,
`Path 12`, `Body 13`, `Name 14`, `Query 19`; weights 400 / 500 / 600 only. All
93 literals map to one of these.

**Design-system files (one owner each)**
| File | Holds | Never holds |
|---|---|---|
| `UI/Design/Tokens.xaml` | colours, type sizes/weights, radii, line weights, spacing | styles, templates |
| `UI/Design/Base.xaml` | implicit styles: `Window`, `TextBlock`, `TextBox`, `Run`, `ToolTip`, scrollbars, context menus | per-feature layout |
| `UI/Design/Controls.xaml` | button variants, key cap, badge, slider, checkbox, inputs | row/window composition |
| `UI/Design/Surfaces.xaml` | panel frame, row chrome, section header, empty state, skeleton | colour literals |
| `App.xaml` | merge root only (dictionaries, in order) | new tokens |
| `UI/AppTheme.cs` | the code-side accessor, with fail-soft fallbacks | values of its own |
| `docs/DESIGN-SYSTEM.md` | the agent-readable contract: every token, the four radii, the three lines, the five buttons, motion, recipes, anti-patterns | implementation detail that can drift |

Merge order in `App.xaml`: `Tokens` → `Base` → `Controls` → `Surfaces`.

**Token key naming:** `Surface*`, `Text*`, `Line*`, `Radius*`, `Font*`, `Space*`,
`Motion*`, followed by the role — `SurfacePanel`, `TextMuted`, `LineDivider`,
`RadiusPanel`, `FontBody`. No visual adjectives (`LightGrey2`) and no per-window
prefixes (`PopupBlue`): a token is named for the job it does, not for its value
or its screen.

**Guard (enforced by `dotnet test`, not by memory).** `UiDesignConventionTests`
scans `src/ExplorerTypeSearch/UI/**/*.xaml|*.cs` and fails on:
- a hex literal outside `Design/Tokens.xaml`;
- `CornerRadius="<digit>"` or `new CornerRadius(<digit>)`;
- `FontSize="<digit>"` or `FontSize = <digit>`;
- `FromMilliseconds(<digit>)` outside `Motion.cs`;
- `DropShadowEffect` outside `PanelDepth.cs`.

The allow-list is empty by design; genuine geometry exceptions are named in the
test with a reason, and a stale entry fails. The guard starts scoped to
`UI/Design/**` in Slice 0 and widens to all of `UI/**` in Slice 9.

### Motion
- Only `SearchPopup` animates. Constants in `SearchPopup.xaml.cs`:
  `OpenFadeMs 110`, `OpenRiseMs 150`, `OpenRisePx 10`, `ListEntranceMs 110`,
  `WorkPulseMs 650`. Animations are From-based and gated on `IsComposed()`.
- Global Search, folder panel, Snippets and Features appear with no motion.
- **Hide is instant on purpose** (Esc budget). Do not add a close animation.

### Layout that must not move
- Global Search is `1352 × 858`, placed dead-centre one-third down. Tests pin
  `1352/858` and the `604/194` offset on the 2560×1440 harness.
- Folder panel is `448 × 473`; Features `480 × 420`; popup default `450` tall,
  user-resizable `240–800` and remembered.
- **Row heights stay as they are** (`ResultRowMinHeight` 32 in the popup,
  `MinHeight 44` in Global Search). The mock's roomier 46 px rows were
  illustrative; changing density changes how many results fit inside the
  height the owner dragged, so it needs a separate decision. Do not change it
  silently.
- **Therefore the shadow must live INSIDE the existing window bounds** (inset
  the panel by a token, keep window sizes byte-identical). Do not grow the
  window for a shadow margin.

### Gate
- No `scripts/ca/` gate is installed in this repo and `AGENTS.md` names its own
  gate: use `dotnet build -p:Platform=x64 -warnaserror` and
  `dotnet test -p:Platform=x64`. Do not install a second gate.
- Last known green: **3009 non-live passed**, build 0 warnings.

---

## 4. Owner files (one home per rule)

Add exactly these owners, and list each one in `AI_LEDGER.md` §4:

| Owner | Purpose |
|---|---|
| `Assets/Fonts/Inter-Regular.ttf`, `Inter-Medium.ttf`, `Inter-SemiBold.ttf`, `OFL-Inter.txt` | The reading font (SIL OFL 1.1) |
| `App.xaml` | Merge root only: the four design dictionaries, in the documented order |
| `src/ExplorerTypeSearch/UI/Design/Tokens.xaml` | The only place a colour, type size, weight, radius, line weight or shadow value is declared |
| `src/ExplorerTypeSearch/UI/Design/Base.xaml` | Implicit styles for `Window`, `TextBlock`, `TextBox`, `Run`, `ToolTip`, scrollbars, context menus |
| `src/ExplorerTypeSearch/UI/Design/Controls.xaml` | Button variants, key cap, badge, slider, checkbox, inputs |
| `src/ExplorerTypeSearch/UI/Design/Surfaces.xaml` | Panel frame, row chrome, section header, empty state, skeleton |
| `src/ExplorerTypeSearch/UI/Motion.cs` | The only place an easing curve or duration lives (`Quick 160`, `Base 280`, `Slow 520`, one curve, reduced-motion check) |
| `src/ExplorerTypeSearch/UI/PanelDepth.cs` | The only place the panel shadow/rim/sheen is built; one inset token |
| `src/ExplorerTypeSearch/UI/RowChrome.cs` | The only place a result row's selected wash, 2px bar and 120 ms hover fade are applied (used by the three code-built lists) |
| `src/ExplorerTypeSearch/UI/SkeletonRow.cs` | The only place a loading row's bone geometry is built (both the popup and Global Search) |
| `src/ExplorerTypeSearch/UI/TypeBadge.cs` | The one mapping from a file kind to its badge colour (replaces the 17-token spread) |
| `docs/DESIGN-SYSTEM.md` | The agent-readable contract: every token, the four radii, the three lines, the five buttons, motion, recipes, anti-patterns |

Do not add `*V2`, a second keycap style, per-window font families, or a local
shadow. Every window calls the owners above.

---

## 5. Slices (each ≤5 production files, each ends green)

> **Execution is tracked as tickets, not as these slices.** The ten tickets in
> `.scratch/ui-redesign/issues/` are cut by **surface** so four lanes can run in
> parallel. The slices below describe *what the design contains*, not the order
> it lands in. Mapping: ticket 01 = Slice 0; ticket 02 = Slices 1–2;
> ticket 03 = Slice 3 plus the RowChrome / SkeletonRow / PanelDepth owners from
> Slices 6–8; ticket 04 = Slice 4 plus the key-chip and badge styles;
> tickets 05–08 = the per-window application of Slices 5–8; ticket 09 = the
> Slice 9 sweep; ticket 10 = Slice 9's contract, docs and ship.

### 5A. How the lanes run

- **One worktree per lane.** Tickets 05, 06, 07 and 08 own disjoint files and may
  run at the same time. Tickets 03 and 04 may also run together (design styles
  versus behaviour owners).
- **Shared owners are frozen after 03 and 04.** A lane that needs a change to
  `Motion`, `PanelDepth`, `RowChrome`, `SkeletonRow`, the control styles or the
  tokens does **not** edit them. It raises a small serial ticket so every lane
  gets the change once.
- **No lane edits another lane's window.** If two lanes need the same new style,
  it belongs in ticket 04, before the lanes start.
- **Merge order is free** between lanes because the file sets are disjoint.
  Ticket 09 runs after all four lanes; ticket 10 is last.
- **The guard stays scoped to the design folder** until ticket 09, otherwise an
  unfinished lane turns the suite red.
- **Every lane ends green and demoable**: its own window is finished even while
  the others are still in progress.


Run in this order. Do not start a slice before the previous one is green.

### Slice 0 — Design system foundation (no visual change)
**Files:** `UI/Design/Tokens.xaml` (new), `UI/Design/Base.xaml` (new),
`UI/Design/Controls.xaml` (new), `UI/Design/Surfaces.xaml` (new), `App.xaml`.

Create the structure before any pixel changes, so every later slice adds to a
system instead of inventing one.

1. Move the existing token block from `App.xaml` into `Tokens.xaml`
   **unchanged — keep every resource key name** (tests and `AppTheme` resolve
   them), then add only what §3 lists: four radii, three lines, six type sizes,
   the surface ladder.
2. Move the implicit styles and the existing `ToolTip` style into `Base.xaml`.
   `App.xaml` becomes a merge root only, in the order
   `Tokens → Base → Controls → Surfaces`.
3. `Controls.xaml` and `Surfaces.xaml` start with the styles that exist today
   (key caps, menu items, slider, scrollbar) so no file is an empty placeholder.
4. Add `UiDesignConventionTests`, **scoped to `UI/Design/**` only** for now.
5. This slice must be **purely mechanical: zero visual difference**. If a pixel
   moves, something was duplicated — find it instead of accepting it.

**Proof:** every key still resolves through `AppTheme`; guard green on
`UI/Design/**`; full non-live suite green (≥3009); a before/after screenshot of
one window is identical. Commit this slice on its own so a later visual bug can
be bisected against it.

### Slice 1 — Type foundation
**Files:** `App.xaml`, `UI/AppTheme.cs`, `ExplorerTypeSearch.csproj` (licence
link), font assets.

1. Add Inter 400/500/600 + its OFL. (Official OFL release; keep the file names
   `Inter-Regular.ttf`, `Inter-Medium.ttf`, `Inter-SemiBold.ttf` so `#Inter`
   resolves every weight.)
2. `App.xaml`: add `AppUiFontFamily` and point `Window`, `TextBlock`, `TextBox`
   and `Run` implicit styles at it. Keep `AppMonoFontFamily` declared.
3. `AppTheme`: add `SansFontFamily()` beside `MonoFontFamily()`.
4. Explicit mono where the mock shows it: type badges, key-cap letters, the
   result/folder counts in the footers, and the "N of M" pills. Everything else
   inherits sans.
5. `EmphasisFontStyle` for result paths → `Normal`. Keep the token so a future
   emphasis has a home.
6. `QueryFontSize` 16 → 19.

**Watch:** text metrics change everywhere. Run the three render-test classes
(`SearchPopupRenderTests`, `GlobalSearchWindowRenderTests`,
`FolderPanelWindowRenderTests`) before anything else and fix only real
regressions (clipping, ellipsis, over-tall rows). Do not adjust window sizes.

**Proof:** new `UiDesignTokenTests` pinning: two distinct families resolve, the
implicit `Window` style uses the sans family, a result path's `FontStyle` is
`Normal`, `QueryFontSize == 19`. Write it red first.

### Slice 2 — Colour, surfaces and states
**Files:** `App.xaml`, `UI/SearchPopup.xaml`, `UI/GlobalSearchWindow.xaml.cs`,
`UI/FolderPanelWindow.xaml.cs`, `UI/TypeBadge.cs` (new).

1. Apply every value in §3's token table. `PopupBackground` stops being a
   gradient: flat `#1E1E20`, with `InnerSheenBrush` as a 1px top edge and
   `PopupBorder` as the 12% hairline.
2. Build `TypeBadge`: return one of six pairs (PDF, Word, Excel, PowerPoint,
   Folder, Neutral). Delete the 11 long-tail colour tokens in the same slice
   and update every caller — no dead tokens left behind.
3. Scrollbars to the three white-alpha tokens; track stays transparent.
4. Empty states lose their bordered card: one muted line of text, centred, no
   box. This applies to `SearchPopup`'s empty card, `GlobalSearchWindow`'s
   empty card and `FolderPanelWindow`'s empty card.
5. Convert raw hexadecimal colours inside the files listed for this slice to the
   new brushes wherever the value is chrome (panel, row, text, line, scroll).
   Snippets and Features are converted when Slice 8b touches those files.
6. Do **not** recolour: Favourites/History/Recent/List/Folder-alias sections or
   glyphs, the folder panel's Open/Favourites/History, dead-row red, engine
   status green/red, the SwiftLocate brand pill, or the real Explorer icons.
7. This slice also covers the settings groups and management pages that live
   inside Global Search. Their per-group colours are owner decisions and stay;
   only the chrome around them changes.

**Owner decision to confirm at the end of this slice (default already chosen):**
collapsing the long-tail type badges to one neutral chip. If the owner wants a
colour for code/image/video back, it is one mapping line in `TypeBadge`, not a
new token.

**Proof:** `UiDesignTokenTests` pins the exact ramp (surface, line, text,
selected, hover, scroll, radius), pins `PopupBackground` as a `SolidColorBrush`
(no gradient), and pins the six badge pairs plus the neutral fallback. A
convention test asserts no window file declares a chrome hex directly.

### Slice 3 — Motion core (the one place time lives)
**Files:** `UI/Motion.cs` (new), `UI/SearchPopup.xaml.cs`, `UI/SearchPopup.xaml`.

1. `Motion.cs` owns `Quick=160`, `Base=280`, `Slow=520`, one easing factory
   (a `QuarticEase EaseOut` is the closest WPF equivalent to
   `cubic-bezier(.22,1,.36,1)`), `Animate()` returning false when
   `SystemParameters.ClientAreaAnimation` is off, plus the helpers every later
   slice calls: `Intro(window)`, `Stagger(rows, max = 12)`, `Pop(element)`,
   `Pulse(readOnlyList)`.
2. SearchPopup retunes to the shared constants: open 160 ms / 10 px rise, list
   280 ms / 6 px, skeleton pulse 1600 ms (800 ms each way, 80 ms stagger per
   bone row). Keep "hide is instant".
3. Keep the existing From-based, final-value-already-set pattern.

**Public shape fixed here** so no later slice invents its own timing:
`Motion.Animate()`, `Motion.Intro(Window)`, `Motion.Stagger(IReadOnlyList<UIElement>)`,
`Motion.Pop(FrameworkElement)`, `Motion.Pulse(IReadOnlyList<UIElement>)`.

**Proof:** `MotionTests` (literal durations, reduced-motion short-circuit,
stagger caps at 12, final state applied when not composed). Existing
`SearchPopupRenderTests` animation tests must stay green.

### Slice 4 — Controls and tooltips (settings buttons)
**Files:** `UI/Design/Controls.xaml`, `UI/Design/Surfaces.xaml`,
`UI/GlobalSearchWindow.xaml.cs`, `UI/SearchPopup.xaml`, `UI/FeaturesWindow.xaml`.

Today there is **no shared Button style**: every settings action is a hand-built
`Border` with its own size, and SearchPopup keeps 12 local styles. That is how a
settings page ends up looking assembled rather than designed.

1. `UI/Design/Controls.xaml` (created empty of buttons in Slice 0) owns
   `AppPrimaryButton`, `AppSecondaryButton`, `AppGhostButton`, `AppIconButton`,
   `AppDangerButton` and the implicit `ToolTip` style (moved here, never
   duplicated).
2. One geometry: labelled buttons **30 px** tall, icon buttons **26×26**, radius
   **6**, padding **12,0** (labelled) / 0 (icon), label **13 px medium**, glyph
   10 px. Disabled 38% opacity, no hover.
3. Primary is the single confirming action on a page (Add, Save). Everything
   else is Secondary or Ghost. Danger is red text plus a red border, with a red
   wash only on hover.
4. Hover and pressed use `Motion` (120 ms). Keyboard focus gets a 2 px accent
   ring at 70%, offset 2, **only** in windows that accept focus (Global Search,
   Features, dialogs) — never the no-activate popup or the folder panel.
5. Refactor `BuildGlyphButton`, `BuildTextButton`, `BuildFavouritesManageButton`
   and `BuildAliasRulesButton` to return `Button`s with these styles, preserving
   every AutomationId, tooltip, enabled state and the click-swallowing that stops
   a row opening underneath.
6. Tooltip: raised surface `#27272A`, 12% hairline, `#F5F5F7` text at 10.5 px,
   radius 8, padding 8,6, sans font, ClearType hints kept, no shadow (it is its
   own window and must keep native positioning).
7. SearchPopup's 12 local styles: move the button-shaped ones into
   `Controls.xaml`; keep only window- and row-specific geometry.

**Proof:** `ControlStyleTests` (five variants' height, radius, padding; disabled
opacity; tooltip surface and font) plus the existing FlaUI/render tests proving
every settings action still fires and every AutomationId still resolves.

### Slice 5 — Motion across the other windows
**Files:** `UI/GlobalSearchWindow.xaml.cs`, `UI/FolderPanelWindow.xaml.cs`,
`UI/SnippetWindow.xaml.cs`, `UI/FeaturesWindow.xaml.cs`.

1. `Intro` on first show only (160 ms fade + 10 px rise) for Global Search, the
   folder panel, Snippets and the Features card.
2. `Stagger` on the first 12 rows of a fresh render (Global Search and the
   folder panel only; Snippets/Features are cards, not lists).
3. `Pop` on the lens `ContextMenu` and row context menus (scale 0.96 → 1 +
   fade, 160 ms, `RenderTransformOrigin` top-left).
4. Never delay data or hit-testing for an animation.

**Proof:** the three render classes stay green; add one test per window that the
intro helper leaves the window at full opacity when not composed.

### Slice 6 — Skeleton fidelity (the loading screen)
**Files:** `UI/SkeletonRow.cs` (new), `UI/SearchPopup.xaml`,
`UI/SearchPopup.xaml.cs`, `UI/GlobalSearchWindow.xaml.cs`, `App.xaml`.

The owner liked this screen specifically, and today the two surfaces disagree:
the popup draws three hand-written **bordered cards with one text line**, while
Global Search builds a different row in code. Neither matches the real result
row, so the eye sees the shape jump when results land.

1. One builder for both surfaces: a 24 px icon square (5 px radius), a 10 px
   name bone, an 8 px path bone at roughly 60% of the name width, the same row
   height and 9 px radius as the real row, **no border, no card background**.
2. `SearchPopup.xaml`: delete the three hand-written skeleton cards in
   `SkeletonHost`; fill it from the builder.
3. `GlobalSearchWindow.BuildSkeletonRow`: call the same builder. A skeleton must
   never become a row (the existing phase test stays green).
4. Bones use the sunken-surface tokens, not ad-hoc greys.
5. Breathing comes from `Motion.Pulse` (Slice 3) — no second animation.

**Proof:** `SkeletonRowTests` (bone count and geometry, no border, both hosts
call one builder) and the existing render tests (skeleton is never a row, empty
card hidden while loading).

### Slice 7 — Key caps, selection, hover
**Files:** `App.xaml`, `UI/RowChrome.cs` (new), `UI/GlobalSearchWindow.xaml.cs`,
`UI/FolderPanelWindow.xaml.cs`, `UI/SearchPopup.xaml`.

1. Key-cap style: `Height 18`, `Padding 5,0`, `MinWidth 18`, radius 4,
   `BorderThickness="0,0,0,1"`, background `#12FFFFFF`, bottom edge
   `#1AFFFFFF`, text `#A8A8AE`. Keep the vector arrow/Enter/Esc paths.
2. Selection: keep the `SelectedBackground` key, change its colour; add
   `SelectedBarBrush`.
3. `RowChrome.Apply(border, selected)`: adds/updates a 2px vertical bar at the
   row's left inside edge (20 px tall, radius 2, vertically centred) and sets
   the wash. Use it in `GlobalSearchWindow.BuildRow` and
   `FolderPanelWindow.BuildRow`; add the equivalent `ListBoxItem` trigger in
   `SearchPopup.xaml`'s row template.
4. Hover: 120 ms `ColorAnimation` on the row background, to
   `HoverBackground` and back. Gate on `Motion.Animate()`; headless tests must
   observe the final colour synchronously, exactly like the existing icon
   reveal does.
5. Pressed state: one step darker than hover (`#16FFFFFF`); disabled rows drop
   to 38% opacity and lose hover.
6. Do not touch hit-testing, `Tag`, the mouse gate, or the no-activate popup.

**Proof:** token additions (key-cap height/border sides, selection alpha); new
`RowChromeTests` (bar only on selected, wash value, animation skipped when not
composed). Red first.

### Slice 8 — Depth inside the existing bounds
**Files (8a):** `UI/PanelDepth.cs` (new), `UI/SearchPopup.xaml`,
`UI/GlobalSearchWindow.xaml`.
**Files (8b):** `UI/FolderPanelWindow.xaml`, `UI/SnippetWindow.xaml`,
`UI/FeaturesWindow.xaml`. Convert their raw chrome hexes in the same touch.

1. `PanelDepth.Attach(grid, rootBorder)`: inserts a **static** sibling behind the
   content — a `Border` with the same corner radius, black, `DropShadowEffect`
   (`BlurRadius 24`, `ShadowDepth 0`, `Opacity .55`), inset by
   `PanelShadowInset` (start at **8**; folder panel is the tightest at 448 wide).
2. Inset the root panel by the same token so the blur falls inside the window.
   Window sizes, `MinHeight`/`MaxHeight` and placement math stay untouched.
3. Add the 1px inner top sheen to every root border. No alpha on the panel
   background — layered windows need an opaque backdrop for ClearType.
4. The shadow layer must have **no children and never change**, or WPF
   re-renders the blur on every keystroke. If a real-run measurement shows a
   typing cost, ship the same geometry with the effect removed (rim + sheen
   only) and record why.

**Proof:** `PanelDepthTests` (shadow is behind, has no children, inset token
present, root size unchanged). One render test per window asserting the shadow
layer exists exactly once.

### Slice 9 — Migration sweep, guard and ship
**Files:** `docs/DESIGN-SYSTEM.md`, `AI_LEDGER.md`, `CURRENT_STATE.md`,
`docs/USER_GUIDE.md` (one paragraph, Bucket 3 tone), `ExplorerTypeSearch.csproj`
(version bump to `14.0.0` if the owner wants a named release).

1. **Migration sweep.** Replace the last literals measured in §3 — 3 hex,
   44 corner radii, 93 font sizes — with the tokens named there. Remove the
   inline 2/4/5/6/7/11 radii. Only design decisions move; layout geometry stays.
2. **Widen the guard** from `UI/Design/**` to all of `src/ExplorerTypeSearch/UI/**`
   and confirm the allow-list is empty except documented geometry.
3. Write `docs/DESIGN-SYSTEM.md`: every token, the four radii, the three lines,
   the six type sizes, the five buttons, motion, the triage rule, recipes
   ("add a new control", "add a new surface"), and the anti-pattern list.
   Add `DesignSystemDocTests`: every key declared in `Tokens.xaml` appears in
   the doc, and every token named in the doc exists in `Tokens.xaml`.
4. `AI_LEDGER.md` §4 rows for the new owners + a Global Search bullet.
5. `CURRENT_STATE.md`: what changed, proof numbers, owner click-through, limits.
6. Ship only through `scripts\Rebuild-SwiftLocate.ps1` (stops every copy, runs
   the non-live gate, publishes Release + Dev, retargets the shortcut, deletes
   stray copies, writes both zips, starts nothing). Then start the Release exe
   yourself and report the full path.

---

## 6. Verification

Per slice:
```
dotnet build -p:Platform=x64 -warnaserror
dotnet test  -p:Platform=x64 --filter Category!=Live
```
Full run before ship (non-live), plus a real launch for the motion feel, which
no test can prove. Record the real numbers in `CURRENT_STATE.md`.

**Definition of done**
- [ ] Build 0 warnings, non-live suite green (≥3009 + new tests).
- [ ] Every window uses the same fonts, surfaces, chips, buttons, tooltips,
  selection, motion and depth.
- [ ] No window size, placement, hit-test, focus or keyboard behaviour changed.
- [ ] Zero design literals outside `UI/Design/**`: no hex, no numeric
  `CornerRadius`, no numeric `FontSize`, no duration; the guard is green over
  all of `UI/**`.
- [ ] `docs/DESIGN-SYSTEM.md` lists every token, and `DesignSystemDocTests` is
  green in both directions.
- [ ] Global Search Step 2 still not started.
- [ ] No size/date column, no GIF, no light theme.
- [ ] Release + Dev republished, nothing left running that the owner did not ask for.

---

## 7. Risks and traps

| Risk | Mitigation |
|---|---|
| Font swap changes text widths and clipping | Change only the family tokens first, run the three render classes, fix real clipping, never resize a window |
| Flattening the gradient makes large windows look dead | The 1px top sheen plus the 12% rim carry the edge; verify on the 1352-wide Global Search first |
| `DropShadowEffect` taxing every keystroke | Shadow is a childless static sibling; measure typing after Slice 8a; fallback is rim + sheen only |
| Shadow clipped by the window edge | Inset the panel by 8 px inside existing bounds; never grow the window |
| Collapsing badge colours removes a cue the owner uses | One mapping line in `TypeBadge` restores any type; confirm at the Slice 2 check |
| Popup never takes focus / mouse gate | Do not alter activation, `ShowActivated`, `Topmost`, hit-testing or the outside-click rule |
| Esc must stay instant | No close animation; keep the existing hide budget |
| Tests compare brush *identity* | Keep token key names; change values only |
| Global Search 1352×858 and centre 604/194 are pinned | Do not touch size or placement code |
| Folder panel 448 wide already tight | 8 px inset max; re-check name/path ellipsis and the × hit area |
| ClearType on layered windows | Opaque panel background; never introduce alpha |
| Motion breaks headless tests | `Motion.Animate()` false when not composed → final state applied synchronously |
| A second design language creeping in | Any new colour/size/duration goes in `UI/Design/**`, `TypeBadge.cs` or `Motion.cs`, never inline |
| New buttons hand-built again | `ControlStyleTests` pins the five variants; any action button that is a `Border` with a click handler is a review finding |
| Splitting `App.xaml` breaks `StaticResource` | Merge order is `Tokens → Base → Controls → Surfaces`; a style may only reference a dictionary merged before it. If resolution proves fragile, fall back to one `DesignSystem.xaml` with the same section comments |
| Over-tokenising one-off geometry | The guard checks design decisions only (colour, radius, type size, duration). A 40 px icon column or a hit inset stays local and is documented as allowed |
| Churn on code that already works | The triage table in §3A decides per element. Slice 0 must be pixel-identical, and no slice may touch a file it does not list |

---

## 8. Owner click-through (after ship)

1. Start `src\ExplorerTypeSearch\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\SwiftLocate_Release.exe`.
2. In an Explorer file list, type a word: names and paths are in a normal
   reading font; the panel is one flat graphite surface with a fine edge, not a
   graded box; the shortcut chips have no outline; the selected row is a soft
   wash with a 2px bar; the panel rises 10 px as it opens and the rows settle in
   order; PDF/Word/Excel keep their colours while a `.log` or `.zip` reads as a
   quiet grey badge.
3. Tap `Ctrl` twice: Global Search uses the same fonts, surfaces, chips and
   selection; its list colours (pink/amber/grey/purple/green) are untouched; the
   lens menu pops rather than appears.
4. Open the gear (settings): every button is the same height and corner radius;
   only the one confirming action is bright; hovering a control shows a graphite
   tooltip with the same hairline as the panel, not a system-looking box.
5. Open an Open/Save dialog: the folder panel matches, and its Open yellow /
   Favourites pink / History grey are unchanged.
6. Open `Snippets…` and the Features card: same chips, buttons, type and surface.
7. Windows Settings → Accessibility → Visual effects → **Animation effects
   off**, then repeat 2–3: everything appears in place with no motion.

**Known limits to state honestly**
- The shadow is an inset effect inside the existing window bounds; there is no
  outward glow.
- Motion is not visible to automated tests; the click-through is the proof of
  feel.
- Global Search Step 1 (phased loading) still awaits the owner's own screen
  check; this pass does not change its behaviour.
