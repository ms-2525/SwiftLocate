# Design system â€” the written contract

> **Status:** the app's single visual language. Every colour, type size,
> weight, radius, line weight, spacing value and duration in the product is
> declared in one of the owner files named below and nowhere else.
>
> **Read order for any UI change:** `AGENTS.md` -> `CURRENT_STATE.md` ->
> `AI_LEDGER.md` Â§4 -> this file -> `docs/UI-Redesign-Plan.md`.

## 1. Owner files

| File | Holds | Never holds |
|---|---|---|
| `src/ExplorerTypeSearch/UI/Design/Tokens.xaml` | every colour, type size, weight, radius, line weight, spacing value | styles, templates |
| `src/ExplorerTypeSearch/UI/Design/Base.xaml` | implicit styles: `Window`, `TextBlock`, `TextBox`, `Run`, `ScrollBar`, `ScrollViewer` | per-feature layout |
| `src/ExplorerTypeSearch/UI/Design/Controls.xaml` | key caps, badges, button variants, tooltip, slider, checkbox, inputs | row/window composition |
| `src/ExplorerTypeSearch/UI/Design/Surfaces.xaml` | panel frame, row chrome, section header, empty state, skeleton | colour literals |
| `src/ExplorerTypeSearch/App.xaml` | merge root only â€” the four dictionaries, in order | tokens or styles |
| `src/ExplorerTypeSearch/UI/AppTheme.cs` | the code-side accessor with fail-soft fallbacks | values of its own |
| `src/ExplorerTypeSearch/UI/Motion.cs` | durations, the one easing curve, reduced-motion detection | any colour or size |
| `src/ExplorerTypeSearch/UI/PanelDepth.cs` | the panel shadow, rim and sheen | any other visual value |
| `src/ExplorerTypeSearch/UI/RowChrome.cs` | chosen-row wash, 2px bar, hover fade timing | any other visual value |
| `src/ExplorerTypeSearch/UI/SkeletonRow.cs` | loading-row bone geometry | any other visual value |
| `src/ExplorerTypeSearch/UI/TypeBadge.cs` | file kind -> badge pair mapping | any other visual value |

Merge order: `Tokens` -> `Base` -> `Controls` -> `Surfaces`. A style may only
reference a dictionary merged before it.

## 2. Token contract

This table is **generated** from `Tokens.xaml`, never typed by hand. After
adding or changing a token, run `scripts\Update-DesignSystemDoc.ps1`.
`DesignSystemDocTests` fails when the table and the dictionary disagree, in
both directions: every declared token appears here, and every token named
here exists.

<!-- BEGIN GENERATED TOKENS -->
| Token | Value |
|---|---|
| `PopupBackground` | `(complex)` |
| `PopupBorder` | `#24FFFFFF` |
| `QueryBarBackground` | `#292929` |
| `QueryBarBorder` | `#24FFFFFF` |
| `KeyCapBackground` | `#292929` |
| `KeyCapBorder` | `#454545` |
| `KeyCapText` | `#999999` |
| `PillBorder` | `#14FFFFFF` |
| `PrimaryText` | `#F5F5F5` |
| `QueryTextForeground` | `#FFFFFF` |
| `SecondaryText` | `#B9B9B9` |
| `MutedText` | `#858585` |
| `HintText` | `#777777` |
| `SubPathForeground` | `#8DA2B8` |
| `SubPathFontSize` | `12` |
| `SelectedBackground` | `#333333` |
| `HoverBackground` | `#2B2B2B` |
| `MatchHighlight` | `#72B4FF` |
| `ScrollThumb` | `#454545` |
| `ScrollThumbHover` | `#555555` |
| `ScrollThumbPressed` | `#666666` |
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
| `PillTextBackground` | `#2BEC4899` |
| `PillTextForeground` | `#F579B4` |
| `PillCodeBackground` | `#2BA855F7` |
| `PillCodeForeground` | `#C084FC` |
| `PillImageBackground` | `#2906B6D4` |
| `PillImageForeground` | `#67E8F9` |
| `PillAudioBackground` | `#2914B8A6` |
| `PillAudioForeground` | `#5EEAD4` |
| `PillVideoBackground` | `#29F43F5E` |
| `PillVideoForeground` | `#FB7185` |
| `PillArchiveBackground` | `#29F59E0B` |
| `PillArchiveForeground` | `#FBBF24` |
| `PillExecutableBackground` | `#29DC2626` |
| `PillExecutableForeground` | `#F87171` |
| `PillShortcutBackground` | `#290EA5E9` |
| `PillShortcutForeground` | `#7DD3FC` |
| `PillDatabaseBackground` | `#298B5CF6` |
| `PillDatabaseForeground` | `#A78BFA` |
| `PillSystemBackground` | `#2964748B` |
| `PillSystemForeground` | `#CBD5E1` |
| `PillFontBackground` | `#249CA3AF` |
| `PillFontForeground` | `#C4C9D1` |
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
| `PopupCornerRadius` | `7` |
| `QueryBarCornerRadius` | `11` |
| `SmallCornerRadius` | `9` |
| `KeyCapCornerRadius` | `4` |
| `ResultNameFontSize` | `14` |
| `PillFontSize` | `11` |
| `StatusFontSize` | `11` |
| `StatusCountFontSize` | `12` |
| `StatusCountFontWeight` | `Bold` |
| `QueryFontSize` | `16` |
| `LensFontSize` | `20` |
| `AppMonoFontFamily` | `./Assets/Fonts/#JetBrains Mono, Cascadia Mono, Consolas, Segoe UI` |
| `TitleFontWeight` | `SemiBold` |
| `PillFontWeight` | `SemiBold` |
| `EmphasisFontStyle` | `Italic` |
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
| `MenuRowSubtitleMargin` | `0,2,0,0` |
| `MenuRowPillMargin` | `12,0,0,0` |
| `ScrollBarWidth` | `8` |
| `ResultIconSize` | `24` |
| `ResultIconMargin` | `0,0,12,0` |
| `ResultRowMinHeight` | `32` |
| `QueryBarHeight` | `48` |
| `PillMinWidth` | `48` |
| `PillHeight` | `20` |
| `KeyCapMinWidth` | `22` |
| `KeyCapHeight` | `16` |
| `KeyCapIconSize` | `8` |
| `KeyCapIconStroke` | `1.5` |
| `KeyCapLabelSize` | `9` |
| `KeyCapLabelEmSize` | `12` |
| `EmptyStatePadding` | `20,12` |
| `EmptyStateMinWidth` | `200` |
| `KeyCapPadding` | `6,0` |
| `KeyCapMargin` | `0,0,5,0` |
| `HintGroupMargin` | `0,0,13,0` |
| `NoMargin` | `0` |
| `ResultIconColumnWidth` | `36` |
| `ScrollThumbMinHeight` | `24` |
<!-- END GENERATED TOKENS -->

## 3. The rules behind the numbers

*This section is completed by ticket 10, once every lane has landed its
final values.*
