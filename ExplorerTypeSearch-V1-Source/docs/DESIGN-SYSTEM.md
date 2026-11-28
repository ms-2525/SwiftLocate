# Design system — the written contract

> **Status:** the app's single visual language. Every colour, type size,
> weight, radius, line weight, spacing value and duration in the product is
> declared in one of the owner files named below and nowhere else.
>
> **Read order for any UI change:** `AGENTS.md` -> `CURRENT_STATE.md` ->
> `AI_LEDGER.md` §4 -> this file -> `docs/UI-Redesign-Plan.md`.

## 1. Owner files

| File | Holds | Never holds |
|---|---|---|
| `src/ExplorerTypeSearch/UI/Design/Tokens.xaml` | every colour, type size, weight, radius, line weight, spacing value | styles, templates |
| `src/ExplorerTypeSearch/UI/Design/Base.xaml` | implicit styles: `Window`, `TextBlock`, `TextBox`, `Run`, `ScrollBar`, `ScrollViewer`, plus the app-wide wheel handler | per-feature layout |
| `src/ExplorerTypeSearch/UI/Design/Controls.xaml` | key-cap styles and geometries, the shared hint strip, the implicit `ToolTip`, `ContextMenu`, `MenuItem` and `Slider`, the five button variants | row or window composition |
| `src/ExplorerTypeSearch/UI/Design/Surfaces.xaml` | panel frame, panel sheet, section label, card-free empty state | colour literals |
| `src/ExplorerTypeSearch/App.xaml` | merge root only — the four dictionaries, in order | tokens or styles |
| `src/ExplorerTypeSearch/UI/AppTheme.cs` | the code-side accessor with fail-soft fallbacks | values of its own |
| `src/ExplorerTypeSearch/UI/KeyCapLabel.cs` | turns an "Enter"/"Esc" word into the filled cap outline | any other visual value |
| `src/ExplorerTypeSearch/UI/Motion.cs` | durations, the one easing curve, reduced-motion detection | any colour or size |
| `src/ExplorerTypeSearch/UI/PanelDepth.cs` | the panel shadow, the 1px sheen, the inset | any other visual value |
| `src/ExplorerTypeSearch/UI/RowChrome.cs` | chosen-row wash, 2px bar, 120ms hover fade | any other visual value |
| `src/ExplorerTypeSearch/UI/SkeletonRow.cs` | loading-row bone geometry | any other visual value |

Merge order: `Tokens` -> `Base` -> `Controls` -> `Surfaces`. A style may only
reference a dictionary merged before it.

**Type badges are not a C# owner.** The six pairs (`PillExcel*`,
`PillWord*`, `PillPowerPoint*`, `PillPdf*`, `PillFolder*`, and the neutral
`PillOther*`) live in `Tokens.xaml`, and the mapping from a file kind to a
pair lives in the `DataTrigger`s of the popup's item template. A C# mapping
class was considered and rejected: it would duplicate the triggers and be
dead code.

## 2. Token contract

This table is **generated** from `Tokens.xaml`, never typed by hand. After
adding or changing a token, run `scripts\Update-DesignSystemDoc.ps1`.
`DesignSystemDocTests` fails when the table and the dictionary disagree, in
both directions: every declared token appears here, and every token named
here exists.

<!-- BEGIN GENERATED TOKENS -->
| Token | Value |
|---|---|
| `PopupBackground` | `#FF1E1E20` |
| `PopupBorder` | `#1FFFFFFF` |
| `DividerBrush` | `#14FFFFFF` |
| `InnerSheenBrush` | `#0DFFFFFF` |
| `QueryBarBackground` | `#27272A` |
| `QueryBarBorder` | `#1FFFFFFF` |
| `KeyCapBackground` | `#12FFFFFF` |
| `KeyCapBorder` | `#1AFFFFFF` |
| `KeyCapText` | `#A8A8AE` |
| `PillBorder` | `#14FFFFFF` |
| `ScrimBackground` | `#D20A0B0E` |
| `PrimaryText` | `#F5F5F5` |
| `QueryTextForeground` | `#FFFFFF` |
| `SecondaryText` | `#C7C7CC` |
| `MutedText` | `#98989D` |
| `HintText` | `#77777E` |
| `SubPathForeground` | `#8A8A91` |
| `SubPathFontSize` | `12` |
| `SelectedBackground` | `#10FFFFFF` |
| `SelectedBarBrush` | `#80F5F5F7` |
| `HoverBackground` | `#0DFFFFFF` |
| `PressedBackground` | `#16FFFFFF` |
| `MatchHighlight` | `#72B4FF` |
| `ScrollThumb` | `#33FFFFFF` |
| `ScrollThumbHover` | `#4DFFFFFF` |
| `ScrollThumbPressed` | `#66FFFFFF` |
| `FolderOpenForeground` | `#F6D35A` |
| `FolderFavouriteForeground` | `#F579B4` |
| `FolderHistoryForeground` | `#9AA0A6` |
| `FolderRecentForeground` | `#FBBF24` |
| `FolderListForeground` | `#C084FC` |
| `FolderAliasForeground` | `#5EE58B` |
| `ProductDisplayName` | `SwiftLocate` |
| `BrandPillBackground` | `#2972B4FF` |
| `EngineStatusRunning` | `#5EE58B` |
| `EngineStatusStopped` | `#FF7777` |
| `EngineStatusDotSize` | `8` |
| `DangerButtonBackground` | `#DC2626` |
| `DangerButtonHover` | `#EF4444` |
| `DangerButtonPressed` | `#B91C1C` |
| `DangerButtonForeground` | `#FFFFFF` |
| `CloseGlyph` | `#F87171` |
| `CloseGlyphHover` | `#FCA5A5` |
| `PillExcelBackground` | `#2922C55E` |
| `PillExcelForeground` | `#5EE58B` |
| `PillWordBackground` | `#2B3B82F6` |
| `PillWordForeground` | `#75B4FF` |
| `PillPowerPointBackground` | `#2BF97316` |
| `PillPowerPointForeground` | `#FF9B5C` |
| `PillPdfBackground` | `#2BEF4444` |
| `PillPdfForeground` | `#FF7777` |
| `PillFolderBackground` | `#2BEAB308` |
| `PillFolderForeground` | `#F6D35A` |
| `PillOtherBackground` | `#249CA3AF` |
| `PillOtherForeground` | `#B9BEC7` |
| `PopupWidth` | `640` |
| `PopupHeight` | `450` |
| `PopupMinHeight` | `110` |
| `PopupMaxHeight` | `560` |
| `FeaturesWindowWidth` | `480` |
| `FeaturesWindowHeight` | `420` |
| `FeaturesWindowMinWidth` | `380` |
| `FeaturesWindowMinHeight` | `200` |
| `FeaturesCardInset` | `12` |
| `FolderPanelWidth` | `448` |
| `FolderPanelHeight` | `473` |
| `FolderPanelSearchHeight` | `34` |
| `ChipCornerRadius` | `4` |
| `ControlCornerRadius` | `6` |
| `RowCornerRadius` | `9` |
| `PanelCornerRadius` | `12` |
| `PopupCornerRadius` | `12` |
| `QueryBarCornerRadius` | `9` |
| `SmallCornerRadius` | `9` |
| `KeyCapCornerRadius` | `4` |
| `PanelTopCornerRadius` | `12,12,0,0` |
| `MetaFontSize` | `10` |
| `StatusFontSize` | `11` |
| `PathFontSize` | `12` |
| `BodyFontSize` | `13` |
| `ResultNameFontSize` | `14` |
| `PillFontSize` | `11` |
| `StatusCountFontSize` | `12` |
| `StatusCountFontWeight` | `Bold` |
| `QueryFontSize` | `19` |
| `LensFontSize` | `20` |
| `AppMonoFontFamily` | `./Assets/Fonts/#JetBrains Mono, Cascadia Mono, Consolas, Segoe UI` |
| `TitleFontWeight` | `SemiBold` |
| `PillFontWeight` | `SemiBold` |
| `BodyFontWeight` | `Normal` |
| `EmphasisFontStyle` | `Normal` |
| `BodyFontStyle` | `Normal` |
| `UnderlineDecoration` | `(complex)` |
| `NoDecoration` | `(empty)` |
| `PopupPadding` | `10` |
| `QueryBarPadding` | `8,0` |
| `QueryBarMargin` | `2,6,2,0` |
| `StatusMargin` | `10,0,0,0` |
| `StatusBarMargin` | `14,10,14,0` |
| `RowGridMargin` | `0,1` |
| `RowContentMargin` | `10,3` |
| `LensMargin` | `0,0,6,0` |
| `ScrollThumbMargin` | `1,2` |
| `PillPadding` | `9,0` |
| `PillMargin` | `14,0,0,0` |
| `MenuRowMinWidth` | `230` |
| `MenuPadding` | `4` |
| `MenuItemPadding` | `10,6` |
| `MenuRowSubtitleMargin` | `0,2,0,0` |
| `MenuRowPillMargin` | `12,0,0,0` |
| `PanelShadowInset` | `8` |
| `PanelShadowBlur` | `24` |
| `PanelShadowOpacity` | `0.55` |
| `RowBarWidth` | `2` |
| `RowBarHeight` | `20` |
| `RowBarCornerRadius` | `2` |
| `SkeletonIconSize` | `24` |
| `SkeletonIconCornerRadius` | `5` |
| `SkeletonNameHeight` | `10` |
| `SkeletonPathHeight` | `8` |
| `SkeletonNameWidth` | `260` |
| `SkeletonPathWidth` | `180` |
| `SkeletonBoneGap` | `6` |
| `ButtonHeight` | `30` |
| `IconButtonSize` | `26` |
| `ButtonPadding` | `12,0` |
| `ButtonDisabledOpacity` | `0.38` |
| `TooltipFontSize` | `11` |
| `TooltipPadding` | `8,6` |
| `FocusRingThickness` | `2` |
| `FocusRingOpacity` | `0.7` |
| `FocusRingOffset` | `2` |
| `FocusRingBrush` | `#B372B4FF` |
| `ButtonPrimaryBackground` | `#F5F5F5` |
| `ButtonPrimaryHover` | `#FFFFFF` |
| `ButtonPrimaryPressed` | `#E6E6E6` |
| `ButtonPrimaryForeground` | `#1E1E20` |
| `ButtonSecondaryBackground` | `#12FFFFFF` |
| `ButtonSecondaryHover` | `#1AFFFFFF` |
| `ButtonSecondaryPressed` | `#24FFFFFF` |
| `ButtonSecondaryBorder` | `#1FFFFFFF` |
| `ButtonDangerForeground` | `#FF7777` |
| `ButtonDangerBorder` | `#4DFF7777` |
| `ButtonDangerHover` | `#1AFF7777` |
| `ScrollBarWidth` | `8` |
| `ResultIconSize` | `24` |
| `ResultIconMargin` | `0,0,12,0` |
| `ResultRowMinHeight` | `32` |
| `QueryBarHeight` | `48` |
| `PillMinWidth` | `48` |
| `PillHeight` | `20` |
| `KeyCapMinWidth` | `18` |
| `KeyCapHeight` | `18` |
| `KeyCapIconSize` | `8` |
| `KeyCapIconStroke` | `1.5` |
| `KeyCapLabelSize` | `9` |
| `KeyCapLabelEmSize` | `12` |
| `EmptyStatePadding` | `20,12` |
| `EmptyStateMinWidth` | `200` |
| `KeyCapPadding` | `5,0` |
| `KeyCapMargin` | `0,0,5,0` |
| `HintGroupMargin` | `0,0,13,0` |
| `NoMargin` | `0` |
| `ResultIconColumnWidth` | `36` |
| `ScrollThumbMinHeight` | `24` |
<!-- END GENERATED TOKENS -->

## 3. The rules behind the numbers

### 3.1 Colour

1. **One neutral graphite ladder, no hue in the chrome.** The panel is a
   single flat surface (`PopupBackground`), with `QueryBarBackground` as the
   raised field and white washes for state. No gradient, no bevel, no glow.
2. **Blue is functional, never decorative.** `MatchHighlight` marks what
   matched and where the caret is. Selection and hover are white washes over
   graphite (`SelectedBackground`, `HoverBackground`, `PressedBackground`).
3. **Only these saturated colours exist:** the curated list colours, the six
   badge pairs, danger/success status, and the match blue. Everything else is
   neutral.
4. **Curated colours are frozen owner decisions.** Favourites pink
   (#F579B4), History grey (#9AA0A6), Recent amber (#FBBF24), My lists purple
   (#C084FC), folder aliases green (#5EE58B), folder-panel Open yellow
   (#F6D35A), dead-row red (#FF7777), engine green (#5EE58B), the SwiftLocate
   pill, and the real Explorer icons. Never recolour them to fit a new theme.
5. **Six badge pairs, not seventeen.** Excel, Word, PowerPoint, PDF, Folder,
   and one neutral `PillOther` pair. Every other kind (text, code, image,
   audio, video, archive, executable, shortcut, database, system, font, web)
   falls through to the neutral chip on purpose.

### 3.2 Lines

Chrome is **1px, always**. Three line colours only:

| Token | Value | Job |
|---|---|---|
| `PopupBorder` | `#1FFFFFFF` (12%) | panel edge, tooltip and field borders |
| `DividerBrush` | `#14FFFFFF` (8%) | section rules and separators |
| `InnerSheenBrush` | `#0DFFFFFF` (5%) | the 1px line along the inside top edge |

2px is reserved for **state**: the chosen-row bar (`SelectedBarBrush`) and the
keyboard focus ring. No 3px+ border, no double border, no drop shadow on a
control (shadows belong to `PanelDepth`).

### 3.3 Radii — four steps, each with one job

| Token | Value | Used for |
|---|---|---|
| `ChipCornerRadius` | 4 | key caps, type badges |
| `ControlCornerRadius` | 6 | buttons, icon buttons, small controls |
| `RowCornerRadius` | 9 | result rows, fields (including the query bar), tooltips |
| `PanelCornerRadius` | 12 | windows, panels, popups |

The older keys `PopupCornerRadius` (12), `QueryBarCornerRadius` (9),
`SmallCornerRadius` (9) and `KeyCapCornerRadius` (4) resolve to the same four
steps; they exist so existing XAML keeps working and are not a fifth size.

A radius that is genuinely derived from a size is **computed**, not tokenised:
the 22×22 run-count circle uses `new CornerRadius(size / 2)`. The 2px bar and
the 2px slider track use `RowBarCornerRadius` because they are state geometry,
not a corner step.

### 3.4 Type — six reading sizes, three weights

| Token | Size | Job |
|---|---|---|
| `MetaFontSize` | 10 | labels, captions, footer hints, group headings |
| `StatusFontSize` | 11 | status lines, button labels, descriptions |
| `PathFontSize` | 12 | paths, field text, secondary labels |
| `BodyFontSize` | 13 | body copy, empty states, form fields |
| `ResultNameFontSize` | 14 | result names, snippet triggers, recorder key letters |
| `QueryFontSize` | 19 | the query line |

Special-purpose sizes, all tokens: `PillFontSize` 11 (badge text),
`StatusCountFontSize` 12 (counts and "N of M"), `TooltipFontSize` 11
(tooltip copy, same step as status text), `KeyCapLabelSize` 9 + `KeyCapLabelEmSize` 12 (key-cap glyph
geometry, not reading type), `SubPathFontSize` 12 (sub-path line, removed with
the Subfolder feature), `LensFontSize` 20 (the lens glyph only).

Weights are 400 (`BodyFontWeight`: body, buttons, labels), 600
(`TitleFontWeight`, `PillFontWeight`: result names, titles, pills) and 700
(`StatusCountFontWeight`: status counts). No Medium ships with the app, so no
other weight.

**One typeface.** JetBrains Mono (`AppMonoFontFamily`, SIL OFL) is the app-wide
font: names, paths, buttons, chips, badges and counts. Every implicit style
inherits it; code-behind reads it through `AppTheme.MonoFontFamily()`. The
owner compared it against a reading face and chose to keep it (2026-11-18),
so do not add a second family.

**Paths are upright.** `EmphasisFontStyle` is `Normal`; the token exists so a
future emphasis change is one edit, but folder and result paths stay upright.

### 3.4b Key caps and hint strips

Every hint cap is a `Border` plus a `Path`, never a `TextBlock`:

- arrows: `KeyCapIconBorderStyle` + `KeyCapIconStyle` with
  `ChevronUpGeometry` / `ChevronDownGeometry`;
- Enter and Esc: `KeyCapBorderStyle` + `KeyCapLabelStyle`, then
  `KeyCapLabel.Fill(path, "Enter")` in the constructor, which builds the
  filled letter outline and sets the cap width from the word's aspect;
- the word beside a cap uses `HintLabelStyle` (11px, `HintGroupMargin`), and
  a strip is one flat `StackPanel` so the margins do the grouping.

The popup and Global Search use the same resources and the same builder.
A 9px text glyph blurs and sits off-centre; this is why the caps are vector.

### 3.4a A header flush to the panel top

A panel's `CornerRadius` does not clip its children in WPF. A header band that
sits flush against the panel edge must therefore carry
`CornerRadius="{StaticResource PanelTopCornerRadius}"` (12 at the top, square
below), or its fill squares off the panel's top corners. Global Search's
search bar and Snippets' header band do this; sheets that inset their content
by `PopupPadding` (the popup, folder panel, Features) do not need it.

The same is true of a **page laid over a flush panel** (Global Search's
settings and list pages, the shortcut-recorder scrim): its square fill covered
the panel's rounded corners. Such a page has no `Background` of its own; its
first child is `<Border Grid.RowSpan="3" Style="{StaticResource AppPanelSheet}"/>`
(the scrim overrides `Background`), and its header band takes
`PanelTopCornerRadius`. A page inside a padded panel (the folder panel's
Favourites) instead gives its header the field look of that panel's search
bar: `RowCornerRadius`, a full 1px border, `QueryBarMargin`.

### 3.4c Menus and the typeface

- Every `ContextMenu` is the raised surface at `PanelCornerRadius` with
  `MenuPadding` 4, so its 9px rows stay concentric. The implicit style covers
  code-built menus (Global Search's row menu) and every text box's
  Cut/Copy/Paste menu; the lens menu keeps its card rows locally.
- A keyed `TextBlock` style **replaces** the implicit one, so it must say
  `BasedOn="{StaticResource {x:Type TextBlock}}"`, or that text falls back to
  the system sans. The implicit `Window` style does not reach the app's
  windows because each one is a subclass.

### 3.5 Selection, hover and focus

A chosen row is a **soft wash plus a 2px bar**: `SelectedBackground` fill, a
`SelectedBarBrush` bar 2px wide, 20 tall, radius 2, at the left inside edge.

- In the popup the look is an XAML `ControlTemplate` trigger on `IsSelected`.
- In code-built lists (Global Search, folder panel) it is
  `RowChrome.Wire(row)` once and `RowChrome.Apply(row, selected)` on every
  selection change. The bar is appended last inside the row's existing content
  grid, so no caller's child indices move.
- Hover fades the row's own brush over 120ms, gated on `Motion.Animate()`.
  A selected row never takes the hover tint.
- Focus ring: 2px, 70% opacity, offset 2, only on keyboard focus. The
  no-activate popup and the folder panel never take focus, so their ring
  never appears.
- Folder panel only: the row is tinted while the panel holds the keyboard
  (`RowChrome.Apply(row, selected && _filterActive)`). That rule is business
  behaviour, not styling; keep it.

### 3.6 Motion — three durations, one curve

| Constant | Value | Job |
|---|---|---|
| `Motion.QuickMs` | 160 | window intro, menus, hover |
| `Motion.BaseMs` | 280 | list settling, panel transitions |
| `Motion.SlowMs` | 520 | long ambient moves |
| `Motion.StaggerMax` | 12 | rows past this index land immediately |
| `Motion.IntroRisePx` | 10 | how far a window rises as it opens |
| `Motion.PulseHalfMs` | 800 | one half of a skeleton breath |
| `Motion.PulseStaggerMs` | 80 | delay between adjacent breathing rows |

The curve is a quartic ease-out (`Motion.Ease()`), the WPF closest to
`cubic-bezier(.22, 1, .36, 1)`. These rules are not negotiable:

1. **Final state first.** Every helper writes the finished value to the
   element and animates FROM the start value. A host with no render clock
   (headless tests, the warm off-screen window) observes the finished layout
   synchronously.
2. **Reduced motion wins.** `Motion.Animate()` follows Windows
   *Accessibility -> Visual effects -> Animation effects*. When it is off,
   every helper lands its final state immediately.
3. **Motion never delays data or hit-testing.** Rows are in the tree and
   clickable at their final geometry from the first frame; only opacity and
   transforms play.
4. **Intro plays once per window per session.** A re-show does not replay it.
5. **Stagger only the first results of a session**, never every keystroke.
6. **Hide is instant on purpose** (the Esc budget). Do not add a close
   animation.
7. **No duration outside `Motion.cs`.** Timer intervals are not motion; they
   stay beside their timer as a named `...Ms` constant.

### 3.7 Depth

One static, childless shadow sibling behind the panel content: black,
`PanelShadowBlur` 24, `ShadowDepth` 0, `PanelShadowOpacity` 0.55, plus the
1px inner top sheen. `PanelShadowInset` (8) moves the root panel in so the
blur falls **inside the existing window bounds**. Windows are never resized
for a shadow, and the shadow layer has no child, so WPF never re-renders it
on a keystroke.

## 4. Recipes

### Change a design value

1. Edit `UI/Design/Tokens.xaml` only.
2. Run `scripts\Update-DesignSystemDoc.ps1` (regenerates §2).
3. Run `dotnet test -p:Platform=x64 --filter "FullyQualifiedName~UiDesignConventionTests|FullyQualifiedName~DesignSystemDocTests"`.
4. If a test pins the old literal (`UiDesignTokenTests`, `ControlStyleTests`),
   update the pin in the same change. A value change is a decision; a silent
   drift is not.

### Add a control

1. Does one of the five variants already fit? Use `AppPrimaryButton` (the
   page's single confirming action), `AppSecondaryButton` (everything else),
   `AppGhostButton` (no chrome until hover), `AppIconButton` (26×26 glyph), or
   `AppDangerButton` (red text + border, hover-only wash).
2. If it is genuinely new, add a style to `Controls.xaml`. Values come from
   tokens; no literals and no shadow.
3. Keep the shared geometry: labelled 30 tall, padding 12,0, radius 6, 13px
   medium label, 38% disabled with no hover.
4. Add a case to `ControlStyleTests` pinning the geometry.

### Add a surface (window or panel)

1. Root border: `Style="{StaticResource AppPanelFrame}"`.
2. Host it in a `Grid` and call `PanelDepth.Attach(host, root)` in the
   constructor.
3. Do not change the window size or placement. The shadow lives inside.
4. Rows: `RowChrome.Wire` + `Apply` in code, or the popup's XAML trigger.
   Never a third implementation.
5. Loading rows: `SkeletonRow.Build(theRealRowHeight)`.
6. Empty state: `AppEmptyState` + `AppEmptyStateText`. No bordered card.
7. Add a test beside the surface's existing render test.

### Triage rule — applied per element, not per file

| State of the element | Action |
|---|---|
| Already tokenised and visually consistent | leave untouched; do not rewrite working code |
| Tokenised, value off-system | change the token value only, never the call sites |
| Literal, visually correct | replace the literal with the existing token |
| Literal and off-system | apply the design system |
| One-off geometry (icon path, hit area, column width) | stays local; layout geometry is not a design value |

## 5. Anti-patterns

Each of these fails a test or a review:

- a hex colour, `CornerRadius="<n>"`, `new CornerRadius(<n>)`,
  `FontSize="<n>"` or `FromMilliseconds(<n>)` outside the owner files
  (`UiDesignConventionTests`);
- a `DropShadowEffect` outside `PanelDepth.cs` (same guard);
- a token that is not in §2, or a §2 row with no token (`DesignSystemDocTests`);
- a fifth radius step, or the old 7 and 11 coming back;
- a near-miss type size (12.5, 15) instead of the nearest of the six steps;
- recolouring a curated list, a badge pair or a real Explorer icon;
- a shadow with a child, or a shadow that grows the window;
- animating on every keystroke, delaying data for motion, or adding a close
  animation;
- a blue selection background, or a bar that wraps the row content instead of
  sitting beside it;
- a bordered "empty state" card;
- a second row-chrome implementation, a `*V2` style, or a new file that means
  the same as an existing owner.

## 6. Proof map

| Test | Protects |
|---|---|
| `UiDesignConventionTests` | no literals under `UI/**`; `App.xaml` is a merge list in the documented order |
| `DesignSystemDocTests` | §2 and `Tokens.xaml` agree in both directions |
| `UiDesignTokenTests` | the approved chrome values, six sizes, four radii, one family, six badge pairs, upright paths, the panel-top radius |
| `ControlStyleTests` | five button variants, one geometry, tooltip, key chip, card-free empty state, focus ring |
| `MotionTests` | three durations, curve, stagger cap, once-only intro, reduced-motion short-circuit |
| `PanelDepthTests` | childless static shadow, sheen, inset, window size untouched |
| `RowChromeTests` | wash, 2px bar on the selected row only, synchronous hover when animation is off |
| `SkeletonRowTests` | three bones at the real row's geometry, no border |
| `PopupLaneTests` | the popup consumes the shared owners and never resizes |
| `SearchPopupRenderTests.HintKeyCaps…` | the popup's caps are vector, centred, with real Enter/Esc outlines |
| `GlobalSearchWindowRenderTests.HintCaps…` | Global Search's caps are the same vectors and the shared hint style |
| render suites (`SearchPopupRenderTests`, `GlobalSearchWindowRenderTests`, `FolderPanelWindowRenderTests`, `SnippetWindowRenderTests`) | the real trees still build, place and behave as before |
