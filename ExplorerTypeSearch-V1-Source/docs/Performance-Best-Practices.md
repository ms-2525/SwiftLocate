# Performance Best Practices — SwiftLocate

Research report on evidence-backed performance techniques for SwiftLocate's exact shape:
a .NET 10 WPF tray app that does **not** own a file index (Everything SDK for whole-disk,
`DirectoryInfo` for the open folder), with two surfaces — an Explorer-attached `NOACTIVATE`
popup whose results are an `ItemsControl`/`ListBox` over `SearchResultViewModel`, and a
Raycast-style Global Search window that rebuilds its visual tree from C# on every keystroke.

**Scope rule used for every entry below:** a technique is included only if (a) a primary
source states or implies a measurable effect, and (b) the effect lands on one of the four
fixed product constraints — keystroke-to-paint under ~100 ms, near-zero idle CPU, no
per-keystroke process creation, and freshness (a file created a moment ago appears on the
next keystroke). Anything that only helps a different shape of app is in
[Rejected / do not do](#rejected--do-not-do).

**Citation discipline.** Every claim carries a primary URL. Where a primary source does not
state a magnitude, the magnitude column says *no published magnitude* rather than inventing
one. Claims I could not verify against a primary source are marked **UNVERIFIED**.

**Baseline context worth holding onto while reading.** The 0.1 s figure is a *published
perceptual* limit, not a made-up target: "**0.1 second** is about the limit for having the
user feel that the system is **reacting instantaneously**" (Nielsen, NN/g,
<https://www.nngroup.com/articles/response-times-3-important-limits/>). The 150 ms debounce (since removed - see §8.1)
alone consumes the entire budget before any work starts.

---

## Ranked recommendations

Ordered by expected win *for this app*. "Expected win" is the effect the primary source
supports, not a benchmark I ran; the detail sections say what is documented and what is
inference.

| # | Technique | Expected win | Risk | Applies here |
|---|---|---|---|---|
| 1 | Stop rebuilding Global Search's visual tree per keystroke; move rows into an `ItemsControl` + `DataTemplate` on a virtualizing panel, or reuse row visuals and only mutate text | Large in theory, **measured small here**: Documented 5000 `TextBlock`s: `StackPanel` **3210 ms** vs `VirtualizingStackPanel` **46 ms** — but a probe against the real window (2026-11-16) measured **19 ms p50 at 43 rows, 27 ms at 80**, so the real win is ~20 ms. Do not take this risk without a felt problem | Medium — selection, hit-test, `BringIntoView`, `AutomationProperties` and the per-row lambda handlers all move | **Yes** — `GlobalSearchWindow.xaml.cs:578-598` (`SectionsHost.Children.Clear()` then `new Border/Grid/TextBlock` per row) inside a non-virtualizing `StackPanel` (`GlobalSearchWindow.xaml:94-101`) |
| 2 | **DONE 2026-11-16, refined 2026-11-17.** The blanket 150 ms debounce is gone. The owner's phased-loading step now debounces **only the whole-disk query** (150 ms quiet wait, `GlobalSearchPhasePolicy.QuietWaitMs`): the caret, local lists and skeleton paint on the key, so alternative (1) in §8.1 is what shipped. Measured 2026-11-17: key handler 0.28 ms avg / 3.76 ms max; typing paint 7.9-9.6 ms vs 52.5-65 ms for the old 85-row paint. Original: Remove the blanket 150 ms debounce in favour of per-keystroke cancellation + immediate paint; keep a debounce only where it buys something | Large. Up to **150 ms** of the ~100 ms budget returned | Medium-high — result flicker/ordering if the ranker is not stable; the pending-card / footer state machine is coupled to it | **Yes** — `GlobalSearchController` (`BeginDiskQueryAfterQuietWait`), `GlobalSearchPhasePolicy.QuietWaitMs` |
| 3 | Make `KeyboardEvent` a `readonly record struct` so the low-level hook callback allocates nothing | Large per unit of risk — it is the only allocation left inside a callback whose lateness silently and permanently removes the hook | Very low — mechanical; the payload is `int`/`bool`/`long` only | **Yes** — `public sealed record KeyboardEvent(...)` at `KeyboardHookService.cs:133`, allocated per key-down at `:84` |
| 4 | Resolve theme tokens once (cache per key) and freeze brushes instead of `Application.Current.TryFindResource` per property per row | Moderate, multiplicative. Frozen `SolidColorBrush` is **212 B** vs **972 B** unfrozen across 10 `Rectangle`s, and unfrozen brushes keep `Changed` handlers alive per element | Low for caching; low-medium for freezing (a frozen brush can never be mutated) | **Yes** — `AppTheme.cs:18-27`; **17** `AppTheme.*` calls per row in `BuildRow` (`GlobalSearchWindow.xaml.cs:760-870`), 124 in that file |
| 5 | Stop calling shell + disk APIs per rendered row on the UI thread; extract icons on a dedicated background thread with `CoInitialize`, cache by extension/path, freeze the bitmap | Moderate-large. `SHGetFileInfo` is documented as "call this function from a background thread. Failure to do so could cause the UI to stop responding"; also removes a `File.Exists` syscall per row | Low — the current code already degrades to null on failure, so the fallback path exists | **Yes** — `SystemFileIcons.cs:103-143` (`Path.GetExtension`, `File.Exists`, `SHGetFileInfo` on the caller's thread) |
| 6 | Replace the process-global `SemaphoreSlim` gate + blocking `Everything_QueryW(TRUE)` with Everything's own **reply-window / reply-ID** mechanism so a new keystroke supersedes an in-flight query instead of queueing behind it | Moderate (tail latency). Eliminates head-of-line blocking between the two surfaces; the SDK documents multiple concurrent searches via `Everything_SetReplyID` | Medium — non-blocking mode requires a window handle and a `WM_COPYDATA` check in a message loop; documented as "must call `Everything_SetReplyWindow` before `Everything_Query` with `bWait` FALSE" | **Yes** — `EverythingSearchService.cs:21` (`_gate`), `:83`, `:134` |
| 7 | Fetch only what will be painted, or clamp the candidate budget; the SDK explicitly recommends sizing `SetMax` to the visible row count | The name band deliberately asks for the engine's whole name answer (`MaxPreparedFetch`, 50,000) because the ranker re-orders after the fetch — measured 2026-11-15: 1,515 rows for `publish` and 50,000 for `doc` cost 130-220 ms in total, so the SDK advice is outweighed here. The **path** band and the ranked single call (`~` / `@alias`) now ask for the whole answer (same ceiling) too: the old 4×visible cut was name-sorted and stopped before the nearest-to-name row (owner report 2026-11-17; measured 4,583 path rows for `vsr papa office`, still a ~0.2-0.35 s band) | Medium — the remaining tension is that a wide window reads rows the user never sees; revisit only with a measurement, never by cutting the view | **Partly** — `EverythingGlobalSearchSource` (every ranked band asks `EverythingSearchService.MaxPreparedFetch`; `CandidateBudget` = 4× visible stays only on a keyword-only box, whose answer is already alphabetical) |
| 8 | Fix the Filesystem enumeration to use `EnumerationOptions` (`IgnoreInaccessible`, explicit `AttributesToSkip`, explicit `RecurseSubdirectories`) | Small-moderate. Avoids per-entry exceptions on access-denied; `Attributes`/timestamps are pre-populated by the enumerator so `info.Attributes` costs nothing today and must stay free | Medium — the documented default `AttributesToSkip` is `Hidden \| System`, which would silently drop System-only files against the project's stated rule | **Yes** — `DirectFolderListing.cs:46` (bare `EnumerateFileSystemInfos()`), `:96` (`info.Attributes`) |
| 9 | Add `VirtualizationMode="Recycling"` to the popup `ListBox` (it already has pixel `ScrollUnit`) | Small-moderate on scroll; the docs frame recycling as the fix for container create/destroy churn | Low | **Yes** — `SearchPopup.xaml:75-83` sets `VirtualizingPanel.ScrollUnit="Pixel"` but no `VirtualizationMode` |
| 10 | Publish with `PublishReadyToRun`; keep tiered compilation and dynamic PGO on their defaults; do **not** enable server GC | Small (startup + first-use latency). R2R reduces JIT work at load; dynamic PGO is on by default since .NET 8 and averages ~15% | Low. R2R grows assemblies 2-3× and can increase working set | **Yes** — `ExplorerTypeSearch.csproj` sets neither `PublishReadyToRun` nor `ServerGarbageCollection` |
| 11 | Move the 1 s hook-repair tick off a `DispatcherTimer` onto a `System.Threading.Timer` (or Win32 `SetTimer` on the listener thread) | Small, but it is the difference between "idle CPU ≈ 0" and "wakes the UI queue every second forever" — a `DispatcherTimer` is "reevaluated at the top of every `Dispatcher` loop" | Low-medium — repairs would then run off the UI thread; the repair itself (`Restart()`) is already thread-agnostic | **Yes** — the repair pattern is implemented in `GlobalHook.cs:76-87`; the trigger should not live on the UI dispatcher |
| 12 | Add `RenderOptions.SetBitmapScalingMode(..., LowQuality)` where a 32 px icon is drawn into a ~16-20 px row | Small | Low (visual only; slight quality loss at fractional DPI) | **Yes** — `SystemFileIcons.cs:193-197` extracts a large icon then relies on default (high-quality) scaling |
| 13 | Keep `IconReveal`'s `DispatcherPriority.Background` and 4-rows-per-tick batching; treat those constants as load-bearing | Protects p95 rather than p50 — `Background` (4) sits below `Input` (5) so icon work cannot preempt typing | None if kept; the *temptation to raise* batch size is the risk | **Yes** — `IconReveal.cs:34-45`, `:64` |
| 14 | Split the low-level hook: observation via Raw Input, `WH_KEYBOARD_LL` installed only while a session actually needs to swallow keys | Uncertain, possibly negative. Microsoft recommends raw input for non-swallowing monitoring, but SwiftLocate *does* swallow keys during a session | High — two input paths to keep in sync; `RIDEV_INPUTSINK` semantics; behaviour drift on injected input | Partially — see [§7](#7-low-level-keyboard-hook) |
| 15 | Keep candidate collections below the 85 000-byte LOH threshold and reuse buffers rather than re-`new`ing `List<T>` per keystroke | Small (avoids gen2-triggering allocations) | Low | **Yes** — `EverythingGlobalSearchSource.cs:82` allocates a fresh `List<SearchResult>` per query; `SearchPopup.xaml.cs:1575-1577` a fresh `List<SearchResultViewModel>` per render |
| 16 | Avoid `Window.AllowsTransparency="True"` on the Global Search window if a rectangular window is acceptable | Uncertain, likely small — layered windows *are* hardware accelerated on WDDM, but transparency forces ClearType off unless hinted, and hinting "does not force ClearType rendering" | Medium — loses the rounded-corner/shadow silhouette that defines the surface | Partially — `GlobalSearchWindow.xaml:7,11,14` |
| 17 | Measure keystroke-to-paint at p50/p95 with `Stopwatch.GetTimestamp` stamped **in the hook callback** and again at `CompositionTarget.Rendering` / first paint | Enables everything above to be prioritised on data instead of argument | Low | **Yes** — the hook already stamps `hookTimestamp` (`KeyboardHookService.cs:83-84`); what is missing is the paint-side stamp and the percentile roll-up |

---

## 1. WPF rendering: cost of rebuilding a visual tree per keystroke

### 1.1 The documented cost of the layout pass

Microsoft's own numbers are the strongest available argument against the current Global
Search render path. "The layout pass is a mathematically-intensive process—the larger the
number of children in the collection, the greater the number of calculations required", and
a layout pass is re-invoked when "a child object is added to the collection".
— <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-layout-and-design>

For adding-and-rendering 5000 `TextBlock`s, the same page (object-behavior topic) publishes:

| Host panel | Render time |
|---|---|
| `StackPanel` | **3210 ms** |
| `VirtualizingStackPanel` | **46 ms** |

— <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-object-behavior>

*Inference, not measurement:* SwiftLocate renders tens of rows, not 5000, so the absolute
win is proportionally smaller. The scaling argument still holds, and it compounds with
§1.2-§1.4 because each Global Search row is not one element but a `Border` → `Grid` with
two `ColumnDefinition`s → `StackPanel` → two `TextBlock`s → N `Run`s → plus a separate icon
`Border` (`GlobalSearchWindow.xaml.cs:780-857`). Roughly a dozen `FrameworkElement`s plus
several `Freezable`s per row, all discarded on the next keystroke.

### 1.2 Build the tree top-down

Adding or removing a node raises property invalidations on "the node's parent and all its
children", so a bottom-up build pays for validating nodes it is about to invalidate. The
published comparison, for a 150-level-deep tree: bottom-up **366 ms** build / **454 ms**
with render, vs top-down **11 ms** / **96 ms**.
— <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-layout-and-design>

SwiftLocate's Global Search build *is* effectively top-down (`SectionsHost` is attached
before rows are added), so there is nothing to fix here — but any refactor that builds a
subtree detached and then attaches it would regress this. Worth stating so it is not
accidentally undone.

### 1.3 Manual `Children.Add` permanently forfeits UI virtualization

This is the decisive documented fact for the Global Search surface:

> "Item containers are added directly to the `ItemsControl`. For example, if an application
> explicitly adds `ListBoxItem` objects to a `ListBox`, the `ListBox` does not virtualize…"

— <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-controls>

and

> "In scenarios where item containers are created and added to the items control, a
> `VirtualizingStackPanel` offers no performance advantage over a `StackPanel`."

— <https://learn.microsoft.com/en-us/dotnet/api/system.windows.controls.virtualizingstackpanel>

So the choice is structural, not tunable: `SectionsHost.Children.Clear()` + `Children.Add`
(`GlobalSearchWindow.xaml.cs:578-598`) is incompatible with virtualization *by
construction*. Two viable exits:

- **(a) `ItemsControl` + `DataTemplate` on a virtualizing panel.** The docs note UI
  virtualization is the default for `ListBox`/`ListView` bound to data, and can be turned on
  for other `ItemsControl`s by setting `ItemsPanel` to `VirtualizingStackPanel` plus
  `IsVirtualizing=true` — <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-controls>
- **(b) Keep code-behind but reuse visuals:** allocate the row pool once, then per render
  only set `TextBlock.Text`/`Inlines`. This keeps the imperative layout/hit-testing the
  surface already depends on and removes the allocation+measure churn. This is *not*
  virtualization and Microsoft would still classify it as a non-virtualizing list.

### 1.4 `ItemsControl` vs manual `Children.Add` — the rest of the documented list

Behaviours that silently disable virtualization, from
<https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-controls>:

- item containers added directly to the `ItemsControl` (see §1.3);
- **container types differing between items** — this matters directly: Global Search
  interleaves section headers (`BuildHeader`, a `Border` wrapping a `Grid`) with rows
  (`BuildRow`, a `Border`), i.e. two different container shapes in one list. Under
  `Recycling`, the docs warn that per-container state can leak to the reused item
  ("when the container is reused for a new item, the current value of `IsExpanded` is used
  for the new item"), which for Global Search means the selected/hover `Background` and the
  `Tag = selected` marker must be driven from data, not baked into the container;
- `ScrollViewer.CanContentScroll = false`;
- `IsVirtualizing = false`.

### 1.5 `VirtualizationMode=Recycling`, `IsVirtualizingWhenGrouping`, `ScrollUnit`

- **Recycling.** "By default, a `VirtualizingPanel` creates an item container for each
  visible item and discards it when it is no longer needed… When `VirtualizationMode` is set
  to `Recycling`, the `VirtualizingPanel` reuses item containers instead of creating a new
  one each time."
  — <https://learn.microsoft.com/en-us/dotnet/api/system.windows.controls.virtualizingpanel.virtualizationmode>
  Microsoft's own how-to for `ListBox` scrolling performance is literally "set
  `VirtualizationMode` to `Recycling`".
  — <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/controls/how-to-improve-the-scrolling-performance-of-a-listbox>
- **`IsVirtualizingWhenGrouping`.** Governs whether a grouped collection still virtualizes:
  "Gets or sets a value that indicates whether this `VirtualizingPanel` virtualizes the
  items in its collection when it displays groups."
  — <https://learn.microsoft.com/en-us/dotnet/api/system.windows.controls.virtualizingpanel.isvirtualizingwhengrouping>
  *Applies conditionally:* only if Global Search's sections are modelled as
  `CollectionViewSource` grouping. They currently are not (sections are plain C# objects),
  so this property is **not** applicable today. It becomes applicable the moment sections
  move into an `ICollectionView.GroupDescriptions` model — and then it must be set, or
  grouping silently disables virtualization.
- **`ScrollUnit`.** "Gets a value that indicates whether scrolling is measured as items in
  the collection or as pixels."
  — <https://learn.microsoft.com/en-us/dotnet/api/system.windows.controls.virtualizingpanel.scrollunit>
  The popup already uses `Pixel` (`SearchPopup.xaml:83`), which is right for variable-height
  rows. Note the coupling: pixel scrolling requires the panel to measure children to know
  the extent, so `ScrollUnit=Pixel` and `Recycling` are complementary, not alternatives.

### 1.6 When data virtualization beats UI virtualization

Microsoft states the distinction and the availability plainly:

> "UI virtualization stores only visible items in memory but in a data-binding scenario
> stores the entire data structure in memory. In contrast, data virtualization stores only
> the data items that are visible on the screen in memory."

> "Currently, no WPF controls offer built-in support for data virtualization."

— both from <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-controls>

So there is a documented, unbuilt slot here. For SwiftLocate the decision rule is concrete:

- **Use UI virtualization** when the expensive part is *realising* rows (template
  expansion, `TextBlock`/`Run` creation). That is the popup's situation and it is already
  solved.
- **Consider data virtualization** when the expensive part is *producing* the data —
  i.e. ranking/filtering thousands of candidates. SwiftLocate does produce a large candidate
  set (both bands ask for the engine's whole answer up to
  `EverythingSearchService.MaxPreparedFetch` — `EverythingGlobalSearchSource`/`Shape`), ranks it all
  (`SearchResultRanker.Shape*`), then paints ~40 rows. A windowed/streamed row source would
  let the window keep ~40 `SearchResultViewModel`s alive instead of thousands. Because WPF
  has no built-in support, this is hand-rolled (spacer elements above/below a live window)
  and it is the highest-cost, highest-ceiling option on this list. Recommend it only after
  §1.1-style measurement shows row *realisation* is no longer the bottleneck.

### 1.7 `RenderOptions` / `ClearTypeHint` costs

`ClearTypeHint` re-enables subpixel text in a subtree but is not free and is not guaranteed:

- Intermediate render targets — `Effect`, `OpacityMask`, `VisualBrush`, `DrawingBrush`,
  `Clip`, `Opacity` — make the background non-opaque and WPF **disables** ClearType there.
- "`ClearTypeHint` re-enables ClearType for a subtree; however, it does not force ClearType
  rendering."
- "On many controls, the `ClearTypeHint` attached property has no effect unless you set an
  opaque background behind the text."
- It "does not affect the `TextBox` control; however, it does work with the `TextBlock`
  control."

— <https://learn.microsoft.com/en-us/dotnet/api/system.windows.media.renderoptions.cleartypehint>

Applied to SwiftLocate: the Global Search window is `AllowsTransparency="True"` with
`WindowStyle="None"` and per-row `RenderOptions.SetClearTypeHint(border, Enabled)`
(`GlobalSearchWindow.xaml.cs:857`). A window whose background is transparent is exactly the
"buffer into which text is drawn could have a transparent background" case, and the rows sit
inside a `ScrollViewer` (which clips). The documented consequence is that the hint may be a
no-op — so it should be treated as *unverified benefit, zero cost*, not as a load-bearing
optimisation. Do not add more of them expecting a win.

`ClearTypeHint` is not a *cost* so much as a *non-guarantee*. The real `RenderOptions` lever
with a documented speed win is `BitmapScalingMode`:

> "when animating the scale of any bitmap, the default high-quality image resampling
> algorithm can sometimes consume sufficient system resources to cause frame rate
> degradation… By setting `RenderOptions.BitmapScalingMode` to `LowQuality` … `LowQuality`
> mode tells the WPF rendering engine to switch from a quality-optimized algorithm to a
> speed-optimized algorithm."
> — <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-2d-graphics-and-imaging>

Also from that page, and directly relevant to `SystemFileIcons.Extract`: "Always decode the
image to desired size and not to the default size… You will reduce not only your
application's working set, but execution speed as well." The current code converts a
32 px `HICON` into a `BitmapSource` with `BitmapSizeOptions.FromEmptyOptions()` and lets
layout scale it down.

### 1.8 `Freezable` brushes: why non-frozen resources cost more

Three documented costs of leaving a `Freezable` unfrozen:

1. **Size.** "Frozen `SolidColorBrush` **212 Bytes**" vs "Non-frozen `SolidColorBrush`
   **972 Bytes**" — for one brush applied to ten `Rectangle`s.
2. **Change-notification fan-out.** "By default, WPF provides an event handler for the
   `SolidColorBrush` object's `Changed` event in order to invalidate the `Rectangle` object's
   `Fill` property… each time the `SolidColorBrush` has to fire its `Changed` event it is
   required to invoke the callback function for each `Rectangle` — the accumulation of these
   callback function invocations impose a significant performance penalty."
3. **Lifetime.** The delegate keeps the element alive: "This means the following code does
   not actually make `myRect` eligible for garbage collection: `myRectangle = null;`"

— all from <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-object-behavior>

And the mechanism, from the Freezable overview: an unfrozen freezable "contain[s] unmanaged
resources, the system must monitor these objects for modifications, and then update their
corresponding unmanaged resources when there is a change… Even if you don't actually modify
a graphics system object, the system must still spend some of its resources monitoring the
object, in case you do change it." Freezing "can improve its performance, because it no
longer needs to spend resources on change notifications."
— <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/freezable-objects-overview>

*Applied to SwiftLocate:* the brushes themselves are already shared (`App.xaml:18-45`), so
they are not duplicated per row — good. They are, however, **not frozen**: `App.xaml` has no
`PresentationOptions:Freeze` attributes. Freezing them:
- removes the `Changed`-handler registration that every row's `Background`/`Foreground`
  assignment performs, per element, per render;
- makes them shareable across threads — which is the enabling condition for §3's
  background icon extraction;
- is XAML-only: `xmlns:PresentationOptions="http://schemas.microsoft.com/winfx/2006/xaml/presentation/options"`
  plus `mc:Ignorable="PresentationOptions"` then `PresentationOptions:Freeze="True"` on each
  brush (documented syntax in the Freezable overview, above).
- **Caveat from the same page:** a freezable cannot be frozen if "it has properties set by a
  dynamic resource" — and none of these brushes are (§2.2), so the obstacle does not exist here.

### 1.9 Binding cost vs direct assignment

WPF resolves binding sources three ways, with published costs for binding `TextBlock.Text`
on 1000 elements:

| Binding target | Binding time | Render time (incl. binding) |
|---|---|---|
| CLR property (reflection + `TypeDescriptor`) | 115 ms | 314 ms |
| CLR property on an `INotifyPropertyChanged` source | 115 ms | 305 ms |
| `DependencyProperty` on a `DependencyObject` | 90 ms | 263 ms |

— <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-data-binding>

Read carefully, this cuts *against* a naive reading. Binding to a plain CLR property costs
only ~25 ms per 1000 elements over the best case. **Binding is not the bottleneck** — the
~200 ms floor is render, not resolution. Two consequences for SwiftLocate:

- Do not spend effort converting `SearchResultViewModel` properties into dependency
  properties chasing the 115→90 ms delta; at ~40 rows that is sub-millisecond.
- **Do** care about the second documented result, which is 8× larger:

  | Data binding the `ItemsSource` | Update time for 1 item |
  |---|---|
  | to a CLR `List<T>` | **1656 ms** |
  | to an `ObservableCollection<T>` | **20 ms** |

  > "Each time you reassign the `ItemsSource` of `ListBox` to a new object, the `ListBox`
  > first throws away its previous items and regenerates its entire list."

  — <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-data-binding>

  *This is the single most important binding fact for the popup.* `SearchPopup.SetResults`
  builds a fresh `List<SearchResultViewModel>` (`.Select(...).ToList()`,
  `SearchPopup.xaml.cs:1575-1577`) and assigns it to `ResultsList.ItemsSource`. Per the
  documented behaviour that discards and regenerates the whole container set — i.e. the popup
  is paying full regeneration on every keystroke even though it *has* a virtualizing panel.
  Switching to a persistent `ObservableCollection<T>` mutated in place is the documented
  1656 → 20 ms class of fix.

  Counter-weight, and the reason this is rated below the Global Search rebuild: an
  `ObservableCollection` raising N individual `CollectionChanged` events per keystroke is
  itself a cost, and virtualized + recycling containers amortise regeneration better than
  non-virtualized ones. So treat "1656 ms for 1 item" as *direction and mechanism*, not as a
  literal SwiftLocate number, and measure before and after.

Also from that page, directly applicable at zero cost: "If you have a choice between binding
an `IList<T>` or an `IEnumerable` to an `ItemsControl`, choose the `IList<T>`. Binding
`IEnumerable` to an `ItemsControl` forces WPF to create a wrapper `IList<T>` object."

### 1.10 Text: `Run`-per-part vs plain `TextBlock`

`HighlightPartsBehavior.OnPartsChanged` clears `Inlines` and adds a `Run` per match part, per
row, per keystroke (`HighlightPartsBehavior.cs:51-67`). The documented cost:

| `TextBlock` type | Creation time | Render time |
|---|---|---|
| `Run` setting text properties | 146 ms | 540 ms |
| `TextBlock` setting text properties | 43 ms | 453 ms |

> "In general, using a `Run` within a `TextBlock` is more performance intensive than not
> using an explicit `Run` object at all."
— <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-text>

That comparison is for *setting text properties*, not for spans of differing colour, so it is
not a direct indictment of highlighting. Note also that `TextDecoration` is flagged as
"performance intensive to instantiate", and the docs recommend only creating underlines on
demand (`MouseEnter`). The relevant actionable rule: use the **fewest `Run`s that express the
highlight**; merging adjacent non-match parts into one `Run` is free and cuts inline count.
`MatchHighlighter.MultiSplit` already returns parts, so the merge is a one-line coalesce pass.

`TextOptions.TextFormattingMode="Display"` is already set on the Global Search window
(`GlobalSearchWindow.xaml:14`). Documented meaning: `Display` = "lays out text by using
GDI-compatible font metrics"; `Ideal` = "ideal font metrics".
— <https://learn.microsoft.com/en-us/dotnet/api/system.windows.media.textformattingmode>
`Display` is the right choice for small UI text at 96 DPI; no change recommended.

### 1.11 Hardware / render tier

"It is render bound — the more pixels you have to render, the greater the performance cost."
Tier 1/2 hardware accelerates most 2D; **layered windows** (`WindowStyle=None` +
`AllowsTransparency=true` + `Background=Transparent`) are "hardware accelerated" on WDDM but
"rendered by software with no hardware acceleration" elsewhere.
— <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/graphics-rendering-tiers>
The `AllowsTransparency` property page confirms the coupling: it "exists to facilitate the
creation of non-rectangular windows, and, consequently, when `AllowsTransparency` is set to
`true`, a window's `WindowStyle` property must be set to `None`."
— <https://learn.microsoft.com/en-us/dotnet/api/system.windows.window.allowstransparency>

Since SwiftLocate already has a `RenderCapability.Tier` query point available (the docs name
`RenderCapability.Tier` as the runtime probe), the honest recommendation is: keep the layered
window, but if a low-end/software-rendered machine is ever a support target, the transparent
surface is the first thing to lose.

---

## 2. Theme / resource lookup

### 2.1 What `TryFindResource` actually does

`Application.TryFindResource`:

> "`TryFindResource` will first look in application-scope resources… If the specified
> resource is not found in the set of application-scope resources, `TryFindResource` then
> next searches the system resources. System resources are shell resources defined by the
> user, and include colors, fonts, and shell configurations. These are exposed from the
> `SystemColors`, `SystemFonts`, and `SystemParameters` types."

— <https://learn.microsoft.com/en-us/dotnet/api/system.windows.application.tryfindresource>

Two things follow that matter here:

1. **A hit is a dictionary probe; a miss is a walk into system resources.** `AppTheme.Brush(key)`
   returns `Brushes.Gray` when the key is absent — but only *after* `TryFindResource` has
   already gone looking through system resources. So a stale/renamed token in a hot path is
   not a cheap fallback, it is the expensive path. `AppTheme` has ~40+ tokens and no
   startup-time validation that every key exists.
2. The page also states "This method is thread safe and can be called from any thread" — so
   caching does not have to live behind a UI-thread affinity assumption.

`FrameworkElement.TryFindResource` walks much further:

> "If the resource is not found on the calling element, the parent resource tree is searched
> upward through the logical tree, in the same way that the tree would be searched if a
> resource were requested by key at run time."
— <https://learn.microsoft.com/en-us/dotnet/api/system.windows.frameworkelement.tryfindresource>

`AppTheme`'s own doc comment records that the code was deliberately moved to app scope "with
one code path" — that was the right move, because it converted a logical-tree walk into a
single dictionary probe. The remaining cost is that the probe happens **per property, per
row, per render**: **17** `AppTheme.*` calls inside `BuildRow` alone
(`GlobalSearchWindow.xaml.cs:760-870`), out of 124 in that file — i.e. ~17 `TryFindResource`
round trips per rendered row, several of them for the *same* key (e.g. `PrimaryText` is
resolved twice per row, `:800` and `:803`).

### 2.2 The documented recommendation: cache, share, freeze

From <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-application-resources>:

- Define resources at `Application` or `Window` level rather than per-control: "Defining
  resources in a custom control's `ResourceDictionary` imposes a performance impact for every
  instance of that control… the application's working set will increase significantly." (The
  page's worked example: 52 card-control instances × 52 brushes = 2704 brushes vs 52.)
- "If you have multiple elements using the same `Brush` object, define the brush as a
  resource and reference it, rather than defining the brush inline in XAML. This method will
  create one instance and reuse it."
- **"Use static resources when possible."** "A dynamic resource… will create a temporary
  expression during the initial compilation and thus defer lookup for resources until the
  requested resource value is actually required… which imposes a performance impact. Use
  static resources whenever possible in your application, using dynamic resources only when
  necessary."

The `StaticResource` vs `DynamicResource` rationale, in more detail, from
<https://learn.microsoft.com/en-us/dotnet/desktop/wpf/systems/xaml-resources-overview>:

- static lookup runs "during load"; dynamic creates an expression "that remains unevaluated
  until the app runs";
- static references are not re-evaluated at runtime, so "there can be some performance
  benefit to avoiding large numbers of dynamic resource references when they aren't
  necessary";
- for a dependency property whose value can be evaluated at load time, "the dependency
  property doesn't have to check for a reevaluated expression and can return the last
  effective value. This technique can be a performance benefit";
- dynamic resources are the right tool when the value "depends on conditions that aren't
  known until runtime" — e.g. `SystemColors`/`SystemFonts`/`SystemParameters`, themes that
  change at runtime, reparented elements, and `ResourceDictionary` mutation at runtime.

*Verdict for SwiftLocate:* **the app already passes this test.** A search of the source finds
**zero** `{DynamicResource}` references and 727 `{StaticResource}` references across 7 XAML
files (`App.xaml`, `SearchPopup.xaml`, `GlobalSearchWindow.xaml`, `FolderPanelWindow.xaml`,
`FeaturesWindow.xaml`, `SnippetWindow.xaml`). Nothing to convert — which is worth recording,
because it means the whole `StaticResource`-vs-`DynamicResource` optimisation class is **already
banked** and should not be re-litigated. It also removes one of the two documented obstacles to
freezing the theme brushes (§1.8 / §2.3): the Freezable docs say a freezable cannot be frozen
if "it has properties set by a dynamic resource", and none here are.

The one thing this buys that is *not* yet taken: because nothing is dynamic, the theme is
provably immutable at runtime, so both the token **cache** (§2.3) and the brush **freeze**
(§1.8) are safe without an invalidation hook. That is the actual work item.

### 2.3 The cache that removes the whole problem

The documented pattern for code-side token access is: resolve once, hold the result. For
`AppTheme` this means a static `Lazy<Dictionary<string, object>>` (or per-accessor
`static readonly` fields) populated on first use from `Application.Current.Resources`, with
the existing fallbacks applied at population time. After that, `AppTheme.Brush("PrimaryText")`
is a dictionary read with no `TryFindResource` call at all.

Prerequisite: the cache must be populated *after* `Application.Resources` is loaded. Because
the app uses only `StaticResource` (§2.2) the resource dictionary is never swapped at runtime,
so no invalidation hook is needed — but the population point still matters, and a cache built
in a static constructor would run before `App.xaml` is loaded and silently freeze in the
fallback values.

### 2.4 `FontFamily` and the font cache service

`AppTheme.MonoFontFamily()` constructs `new FontFamily("Cascadia Mono, Consolas, Segoe UI")`
as its fallback — a `FontFamily` is not a `Freezable` and constructing one per call is not
documented as expensive, but the fallback chain resolution is the reason the WPF Font Cache
service exists at all: "The first WPF application to run after a reboot is the
PresentationFontCache service. The service caches the system fonts, improves font access, and
improves overall performance."
— <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/application-startup-time>
No code change recommended; noted so the font-family cache is not mistaken for a leak.

---

## 3. Shell icon extraction

### 3.1 `SHGetFileInfo` — the documented threading rule

The single most important sentence in the whole icon topic:

> "You should call this function from a background thread. Failure to do so could cause the UI
> to stop responding."

— <https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shgetfileinfow>

SwiftLocate calls it from the UI thread in deferred UI-thread batches. The batching
(`IconReveal.DelayMs=125`, `BatchSize=4`, `GapMs=15`) is a *damage-limitation* strategy for
the wrong thread, not a fix. `SHGetFileInfo` is a shell round trip that can warm-load icon
handlers, hit a slow/network path, or take a lock — and the documented guidance is to move it
off the UI thread entirely.

Also documented on the same page and currently unhandled:

- **COM must be initialised first:** "You must initialize Component Object Model (COM) with
  `CoInitialize` or `OleInitialize` prior to calling `SHGetFileInfo`." A WPF UI thread is
  already OLE-initialised (STA); **a new background thread is not**, so a naive
  `Task.Run(Extract)` will call `SHGetFileInfo` without COM initialisation. The new icon
  thread must call `CoInitializeEx(COINIT_APARTMENTTHREADED)` (or MTA) itself.
- **`HICON` ownership:** "If `SHGetFileInfo` returns an icon handle… you are responsible for
  freeing it with `DestroyIcon`." Already correctly handled (`SystemFileIcons.cs:200-205`).
- **Per-process system image lists:** "Because system image lists are created on a per-process
  basis, you should treat them as read-only objects. Writing to a system image list may
  overwrite or delete one of the system images."
  — <https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shgetfileinfow>

### 3.2 `SHGetFileInfo` vs `IImageList` / `SHGetImageList`

`SHGetImageList` returns `SHIL_SMALL` (16×16, "the size can be customized by the user"),
`SHIL_LARGE` (32×32), `SHIL_EXTRALARGE`, `SHIL_SYSSMALL` (`SM_CXSMICON`/`SM_CYSMICON`),
`SHIL_JUMBO` (256×256). Critically: "As of Windows Vista, `SHIL_SMALL`, `SHIL_LARGE`, and
`SHIL_EXTRALARGE` scale with dots per inch (dpi) if the process is marked as dpi-aware."
— <https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shgetimagelist>

`IImageList` exposes `GetIcon`, `GetIconSize`, `GetImageInfo`, `GetImageCount`, `Draw`.
— <https://learn.microsoft.com/en-us/windows/win32/api/commoncontrols/nn-commoncontrols-iimagelist>
Note its version constraint: "To use `IImageList`, specify Comctl32.dll version 6 in the
manifest. If you do not do this, Comctl32.dll version 5 will be used by default, with which
`IImageList` could display unpredictable behavior."

*Applicability assessment.* `SHGetImageList` + `IImageList.GetIcon` is a plausible win for a
list that shows **many rows of the same few file types**, because the image list is populated
once by the shell and `GetIcon` is a local extraction rather than a path-based round trip.
But it is **not a documented win** for the specific case SwiftLocate optimised for — per-file
icons for `.exe`/`.lnk`/`.ico`, which live inside the file and therefore need the real path,
not the system list. Recommendation: keep `SHGetFileInfo` for the per-file-icon extensions
(the current `PerFileIconExtensions` set) and consider `SHGetImageList(SHIL_SMALL)` only for
the extension-keyed generic cases. This is a **second-order** optimisation and should not be
attempted before §3.1 (move off the UI thread) and §2.2 (freeze) land, because those give the
same benefit with a fraction of the risk. Magnitude: **no published magnitude** for
`GetIcon` vs `SHGetFileInfo`.

### 3.3 `SHGFI_*` flags — what each one costs and buys

From <https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shgetfileinfow>:

| Flag | Documented behaviour | Cost implication for SwiftLocate |
|---|---|---|
| `SHGFI_ICON` (0x100) | Returns `hIcon` + `iIcon` | Required; `hIcon` must be `DestroyIcon`'d |
| `SHGFI_USEFILEATTRIBUTES` (0x10) | "the function should not attempt to access the file… act as if the file… exists with the file attributes passed in `dwFileAttributes`. This allows you to obtain information about a file type by passing just the extension for `pszPath` and passing `FILE_ATTRIBUTE_NORMAL`." | **This is the cheap path.** No disk access. SwiftLocate already uses it for type icons (`SystemFileIcons.cs:143`). Expand this path, shrink the per-file path. |
| `SHGFI_SMALLICON` / `SHGFI_LARGEICON` / `SHGFI_SHELLICONSIZE` | Select which icon size comes back; `SHELLICONSIZE` = "a Shell-sized icon", otherwise "the function sizes the icon according to the system metric values" | Row-height-appropriate size avoids a downscale (§1.7). `SHGFI_SHELLICONSIZE` is DPI-aware-ish and is the most "correct for a list" choice. |
| `SHGFI_OPENICON` | Container's open icon | Not needed |
| `SHGFI_LINKOVERLAY` (0x8000) | Adds the shortcut arrow | Needed for `.lnk` fidelity — but each overlay composite is extra work. If shortcuts are rare, this is a per-row cost paid for the few. |
| `SHGFI_ADDOVERLAYS` (0x20) | "Apply the appropriate overlays" (e.g. OneDrive/sync status) | **Expensive and undocumented in magnitude.** Overlays require shell extension participation and are the classic cause of slow icon paths. Do not add. |
| `SHGFI_OVERLAYINDEX` (0x40) | Overlay index in the upper 8 bits of `iIcon` | Only meaningful with overlays |
| `SHGFI_SYSICONINDEX` (0x4000) | Returns a handle to the system image list plus the index | The prerequisite for the `IImageList` path. Doc warning: "Only those images whose indices are successfully copied to `iIcon` are valid. Attempting to access other images in the system image list will result in undefined behavior." |
| `SHGFI_ATTRIBUTES` / `SHGFI_ATTR_SPECIFIED` | Item attributes from `IShellFolder::GetAttributesOf` | Redundant: the enumerator already pre-populates `FileAttributes` (§4.1). Do not pay for it twice. Note `ATTR_SPECIFIED` "cannot be specified with the `SHGFI_ICON` flag". |
| `SHGFI_DISPLAYNAME` / `SHGFI_TYPENAME` / `SHGFI_ICONLOCATION` / `SHGFI_EXETYPE` | Extra string/type work | Not needed; `EXETYPE` "cannot be specified with any other flags" |

### 3.4 Can extraction go off the UI thread, and can the bitmap be frozen?

Yes, and the current code already does the second half. `Imaging.CreateBitmapSourceFromHIcon`
returns a `BitmapSource`; `Freeze()` then makes it immutable and thread-shareable — which is
the documented property of frozen `Freezable`s: "A frozen `Freezable` can also be shared
across threads, while an unfrozen `Freezable` cannot."
— <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/freezable-objects-overview>
`CreateBitmapSourceFromHIcon` is documented as returning "a managed `BitmapSource`, based on
the provided pointer to an unmanaged icon image."
— <https://learn.microsoft.com/en-us/dotnet/api/system.windows.interop.imaging.createbitmapsourcefromhicon>

So the full off-thread design is documented and safe:
1. background thread (STA or MTA) calls `CoInitializeEx` once;
2. `SHGetFileInfo` → `CreateBitmapSourceFromHIcon` → `Freeze()` → `DestroyIcon`;
3. publish the frozen `BitmapSource` to the UI thread (a plain field write + `Dispatcher.BeginInvoke`
   to re-render, or just let the existing `IconReveal` fill read from the cache).

`SystemFileIcons` already freezes (`:197`) and already documents the reason ("freezing makes
it shareable across threads", `:194`). **The intent is documented in the code; only the
call site is on the wrong thread.**

### 3.5 Documented caching behaviour of `SHGetFileInfo`

The `SHGetFileInfo` reference page does **not** document an internal result cache, cache TTL,
or cache invalidation rule. There is a **related** documented API — `FileIconInit`, listed
under "See also" on both the `SHGetFileInfo` and `SHGetImageList` pages — which relates to
re-initialising the shell's icon cache, implying one exists; but no page I could reach
documents its behaviour, keying, or cost. **UNVERIFIED:** the claim that repeated
`SHGetFileInfo` calls for the same extension/path are free after the first, and the claim that
the shell caches by path.

Consequence for design: SwiftLocate must not rely on shell-side caching. The existing
two-level cache (extension + bounded path, `SystemFileIcons.cs:60-65`) is the correct
architecture precisely because the shell's caching is undocumented. One documented defect to
fix: `PathCache.Clear()` when the cap is hit (`:123-124`) throws away the whole cache instead
of evicting; a bounded LRU or a simple ring buffer avoids the cache-storm that follows a clear
during fast scrolling.

### 3.6 `Path.GetExtension` + `File.Exists` per row

`File.Exists` is documented as a syscall that swallows every error:

> "The `Exists` method returns `false` if any error occurs while trying to determine if the
> specified file exists. This can occur in situations that raise exceptions such as passing a
> file name with invalid characters or too many characters, a failing or missing disk, or if
> the caller does not have permission to read the file."

> "Be aware that another process can potentially do something with the file in between the
> time you call the `Exists` method and perform another operation on the file."
— <https://learn.microsoft.com/en-us/dotnet/api/system.io.file.exists>

Two separate problems with `File.Exists(path)` guarding the per-file icon path
(`SystemFileIcons.cs:111`):

1. **It is a redundant syscall.** Its entire purpose is to decide whether to attempt the
   extraction — but the extraction already fails-soft to the type icon when the file is gone
   (`:118-134`, "Fell through: file vanished mid-lookup — type icon below"). Removing
   `File.Exists` removes one filesystem round trip per rendered row and changes nothing
   observable, because the fallback already handles the vanished case. On a disconnected UNC
   path this is the difference between a fast failure and a potential SMB timeout — and the
   `DirectoryInfo` docs confirm the class of failure: enumeration throws
   `DirectoryNotFoundException` when "The path encapsulated in the `DirectoryInfo` object is
   invalid (for example, it is on an unmapped drive)"
   (<https://learn.microsoft.com/en-us/dotnet/api/system.io.directoryinfo.enumeratefilesysteminfos>).
2. **It is TOCTOU-shaped.** Documented above. Not a correctness bug here (the code handles the
   race), but it is a reason not to add more of them.

`Path.GetExtension` is a pure string operation on the already-materialised `fileName`
(`:103`); it allocates one substring per call. Cheaper alternatives (span-based scan of the
last `.`) exist but the documented win is negligible next to the `File.Exists` removal. Do the
syscall removal first; treat the `.GetExtension` allocation as an LOH/GC footnote (§5.6), not
a latency item.

### 3.7 `IsWow64` — does not apply to icon extraction

`IsWow64Message` "Determines whether the last message read from the current thread's queue
originated from a WOW64 process" and exists for 64-bit apps receiving "private messages sent
from 32-bit client applications, if the messages are associated with data structures that
contain pointer-dependent data."
— <https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-iswow64message>

**This is not an icon-extraction concern.** SwiftLocate is x64-only
(`<Platforms>x64</Platforms>`, `<RuntimeIdentifier>win-x64</RuntimeIdentifier>`,
`ExplorerTypeSearch.csproj:17-19`) and loads `Everything64.dll`. There is no 32-bit icon code
path to thunk, and `SHGetFileInfo` returns `HICON`/`BitmapSource`, not pointer-dependent
structures crossing bitness. The related WOW64 concern that *does* exist in the wider shell
world is that "A 32-bit DLL cannot be injected into a 64-bit process, and a 64-bit DLL cannot
be injected into a 32-bit process"
(<https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowshookexw>),
which is why the app being x64 and using the x64 Everything DLL is the correct pairing. No
`IsWow64*` call is warranted.

---

## 4. Filesystem enumeration

### 4.1 What the enumerator gives you for free

`DirectoryInfo.EnumerateFileSystemInfos` "pre-populates the values of the following
`FileSystemInfo` properties: `Attributes`, `CreationTime`, `CreationTimeUtc`,
`LastAccessTime`, `LastAccessTimeUtc`, `LastWriteTime`, `LastWriteTimeUtc`."
— <https://learn.microsoft.com/en-us/dotnet/api/system.io.directoryinfo.enumeratefilesysteminfos>

Confirmed at the property level: "The value of the `Attributes` property is pre-cached if the
current instance of the `FileSystemInfo` object was returned from any of the following
`DirectoryInfo` methods: … `EnumerateFileSystemInfos`."
— <https://learn.microsoft.com/en-us/dotnet/api/system.io.filesysteminfo.attributes>

**This vindicates `DirectFolderListing.TryRow`**: `info.Attributes` at `:96` is a field read,
not a syscall, and it is read exactly once per entry. The only way to regress it is to call
`info.Refresh()` or to construct a *new* `FileInfo`/`DirectoryInfo` from the path — neither of
which the code does. Keep it that way, and add a test asserting that enumerating N entries
performs no additional `GetFileAttributes` calls (countable by a dry-run against a folder
with a known file count, or by a shim).

Also from the same page: "The returned collection is not cached; each call to the
`GetEnumerator` method on the collection will start a new enumeration." So each call to
`DirectFolderListing.Read` is a fresh directory read — which is exactly the freshness
guarantee the product requires, and also the reason it must not be done twice per keystroke.
`EverythingSearchService:81` calls it once per query; that is correct.

`EnumerateFileSystemInfos` vs `GetFileSystemInfos`: "When you use `EnumerateFileSystemInfos`,
you can start enumerating the collection of `FileSystemInfo` objects before the whole
collection is returned… Therefore, when you are working with many files and directories,
`EnumerateFileSystemInfos` can be more efficient."
— <https://learn.microsoft.com/en-us/dotnet/api/system.io.directoryinfo.enumeratefilesysteminfos>
Already the right choice.

The enumerator allocates one `FileSystemInfo`-derived object per entry (a `FileInfo` or
`DirectoryInfo`). For a 5 000-entry folder that is 5 000 objects per keystroke — the natural
candidate for a struct/enumerator-based rewrite, but there is **no documented WPF-side
alternative** to `EnumerateFileSystemInfos` short of raw `FindFirstFileEx`. Do not rewrite to
P/Invoke: the documented `Attributes` pre-population is a real, free win that a hand-rolled
`FindFirstFileEx` must re-implement and gets wrong on reparse points. Prefer caching the
*listing* per folder (invalidated by the next keystroke or by `FileSystemWatcher`, §4.4) over
caching the syscalls.

### 4.2 `EnumerationOptions`: `IgnoreInaccessible`

> "`IgnoreInaccessible`: Gets or sets a value that indicates whether to skip files or
> directories when access is denied (for example, `UnauthorizedAccessException` or
> `SecurityException`). … **The default is `true`.**"

— <https://learn.microsoft.com/en-us/dotnet/api/system.io.enumerationoptions.ignoreinaccessible>

**Important correction to a common assumption:** because the default is `true`, the *parameterless*
`EnumerateFileSystemInfos()` overload — the one `DirectFolderListing.cs:46` uses — already
behaves as `IgnoreInaccessible = true`. The `try/catch` around the loop
(`DirectFolderListing.cs:53-56`) is therefore not protecting against access-denied during
iteration; it is protecting against the *call* failing (e.g. `DirectoryNotFoundException` on
an unmapped drive). That is a defensible belt-and-braces choice, but the code comment "A
partial list is still the files we could read" overstates what the catch does. No behaviour
change needed; the understanding change matters because it means *adding* `IgnoreInaccessible`
explicitly buys nothing except intent.

Explicit `EnumerationOptions` is still worth adopting for two *different* reasons — see §4.3.

### 4.3 `AttributesToSkip` — the behaviour change to watch

> "`AttributesToSkip`: Gets or sets the attributes to skip. **The default is
> `FileAttributes.Hidden | FileAttributes.System`.**"

— <https://learn.microsoft.com/en-us/dotnet/api/system.io.enumerationoptions.attributestoskip>

This is a live conflict with SwiftLocate's own documented rule in `DirectFolderListing`'s
header: "A hidden item is left out… **An item that is only System stays listed.**" If the code
is ever "cleaned up" to pass an explicit `EnumerationOptions` while leaving
`AttributesToSkip` at its default, System-only items (e.g. some `desktop.ini`-adjacent and
system-managed files users legitimately search for) will silently disappear from the direct
listing. The explicit options object must therefore be:

```csharp
new EnumerationOptions
{
    RecurseSubdirectories = false,           // subfolders are Everything's job
    IgnoreInaccessible   = true,             // explicit intent, same as the default
    AttributesToSkip     = FileAttributes.Hidden,   // NOT | System — see the class doc comment
    ReturnSpecialDirectories = false,        // "." and ".." are never results
    MatchType = MatchType.Simple,
}
```

`RecurseSubdirectories` semantics are documented: "Gets or sets a value that indicates whether
to recurse into subdirectories while enumerating."
— <https://learn.microsoft.com/en-us/dotnet/api/system.io.enumerationoptions>
`MaxRecursionDepth` bounds it when recursion is on. SwiftLocate deliberately does not recurse
("Subfolders are not walked. A word with `*` or `?` adds nothing — Everything owns those").
Setting `RecurseSubdirectories = false` *explicitly* is documentation, not an optimisation —
but it makes the boundary auditable.

`BufferSize` is also on `EnumerationOptions`: "Gets or sets the suggested buffer size, in
bytes." — <https://learn.microsoft.com/en-us/dotnet/api/system.io.enumerationoptions>. No
documented default or magnitude is published, so **do not tune it blind**; if directory reads
show up in a trace, that is the knob, and it needs measurement first.

### 4.4 Should `Directory.Exists` / `File.Exists` be cached?

Yes for repeated checks within one render, no as a substitute for the operating system's own
cache.

- `File.Exists` and `Directory.Exists` both return `false` on *any* error and never throw
  (<https://learn.microsoft.com/en-us/dotnet/api/system.io.file.exists>), which means a
  cached `false` can be wrong (transient lock, disconnected share) and a cached `true` can be
  stale (file just deleted). Both are acceptable for a search UI and neither is acceptable as
  a *correctness* gate.
- The freshness requirement ("a file created a moment ago must appear on the next keystroke")
  is satisfied by re-enumerating, not by caching existence: Everything "will maintain name,
  path and any optional information in real-time" for its own index
  (<https://www.voidtools.com/support/everything/indexes/>), and
  `EnumerateFileSystemInfos` gives a live read for the open folder. So the correct pattern is
  **cache the listing, not the predicate**: one enumeration per folder per keystroke, all
  `Exists`-shaped questions answered from that listing.
- `IsHiddenResult` (`DirectFolderListing.cs:157-171`) already prefers the SDK-supplied
  attributes and only falls back to `File.GetAttributes(path)` when the SDK supplied none.
  That is the right shape; the fallback is one syscall per row whose attributes were not
  requested, so requesting `EVERYTHING_REQUEST_ATTRIBUTES` removes a whole class of syscalls.
  **Trade-off to verify first: the SDK documents that "When the default flags
  (`EVERYTHING_REQUEST_FILE_NAME | EVERYTHING_REQUEST_PATH`) are used the SDK will use the old
  version 1 query. When any other flags are used the new version 2 query will be tried first,
  and then fall back to version 1 query."**
  (<https://www.voidtools.com/support/everything/sdk/everything_setrequestflags/>) — so asking
  for attributes changes which IPC protocol variant is used. That is a behavioural change that
  must be measured, not assumed.

### 4.5 Cost of a syscall and of a disconnected UNC path

No Microsoft page publishes per-syscall latency or SMB timeout values; stating one would be
invention. **UNVERIFIED:** all specific numbers for syscall cost and UNC timeouts.

What *is* documented is the shape of the failure: enumeration throws
`DirectoryNotFoundException` when the path "is invalid (for example, it is on an unmapped
drive)" — <https://learn.microsoft.com/en-us/dotnet/api/system.io.directoryinfo.enumeratefilesysteminfos>
— and `File.Exists` returns `false` when the disk is "failing or missing"
(<https://learn.microsoft.com/en-us/dotnet/api/system.io.file.exists>). Neither page bounds
*how long* that takes.

The actionable consequence does not depend on the magnitude: **the enumeration must not run on
the UI thread.** It currently runs inside `EverythingSearchService.QueryCoreAsync`'s
`Task.Run` body (`EverythingSearchService.cs:77-83`, before the gate is taken — and the
comment at `:77-79` correctly identifies that a slow disk must not block the gate). That is
already correct. The remaining exposure is that a disconnected UNC folder is not distinguished
from a slow local folder: a first-class improvement is a cheap up-front path-kind probe
(`PathIsNetworkPath`) plus a short-circuit for UNC paths the user has not recently accessed.

### 4.6 `FileSystemWatcher` as an alternative to re-enumeration

`FileSystemWatcher` "Listens to the file system change notifications and raises events when a
directory, or file in a directory, changes."
— <https://learn.microsoft.com/en-us/dotnet/api/system.io.filesystemwatcher>

It is attractive for freshness, and dangerous in exactly the way this app cannot afford:

> "If there are many changes in a short time, the buffer can overflow. This causes the
> component to lose track of changes in the directory, and it will only provide blanket
> notification. Increasing the size of the buffer with the `InternalBufferSize` property is
> expensive, as it comes from non-paged memory that cannot be swapped out to disk…"
> "Common file system operations might raise more than one event."

— same page

So a watcher **cannot** be the correctness mechanism for freshness — only an accelerator. The
safe composition is: keep the per-keystroke enumeration as the source of truth (it is already
cheap: one directory read), and use a watcher purely to decide whether an *already-rendered*
list needs repainting between keystrokes. Given "near-zero idle CPU" is a hard requirement and
a watcher is a persistent kernel handle plus a thread, the honest recommendation is: **do not
add a watcher** unless a measured gap in freshness appears. The current design already meets
the stated requirement through re-enumeration.

---

## 5. GC and memory

### 5.1 Workstation vs server GC for a tray app

> "Workstation garbage collection (GC), which is designed for client apps. It's the default GC
> flavor for standalone apps."
> "Server garbage collection can be resource-intensive. For example, imagine that there are 12
> processes that use server GC running on a computer that has four logical CPUs…"
> "Server garbage collection often has larger size segments… Don't make assumptions about the
> size of segments allocated by the garbage collector when tuning your app."

— <https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/workstation-server-gc>

Server GC also runs collection threads at `THREAD_PRIORITY_HIGHEST` on Windows. For a tray app
whose goal is near-zero idle CPU and a small footprint, **server GC is wrong and must stay
off** — which is already the case (`ExplorerTypeSearch.csproj` sets no
`ServerGarbageCollection`; default is workstation,
<https://learn.microsoft.com/en-us/dotnet/core/runtime-config/garbage-collector>). Add an
explicit `<ServerGarbageCollection>false</ServerGarbageCollection>` so a future "let's make it
faster" change has to argue with the file.

Background (concurrent) GC is the default and should stay on: it "enables managed threads to
continue operations during a garbage collection"
(<https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/workstation-server-gc>),
and `GCLatencyMode.Interactive` — "For most applications that have a UI. This is the default
mode for workstation and server garbage collection"
(<https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/latency>) — is exactly
what we want. **Do not change the latency mode** (see §5.5).

Also relevant: **DATAS is on by default in .NET 9+.** "Configures the garbage collector to use
DATAS. DATAS adapts to application memory requirements, meaning the app heap size should be
roughly proportional to the long-lived data size. Enabled by default starting in .NET 9."
— <https://learn.microsoft.com/en-us/dotnet/core/runtime-config/garbage-collector>
We are on .NET 10, so this is free and already correct for a small-footprint tray app. Do not
disable it.

### 5.2 Tiered compilation, quick JIT, dynamic PGO

| Setting | Default | Documented effect |
|---|---|---|
| `TieredCompilation` | **on** since .NET Core 3.0 | "The first tier generates code more quickly (quick JIT) or loads pre-compiled code (ReadyToRun). The second tier generates optimized code in the background" |
| `TieredCompilation.QuickJit` | **on** since .NET Core 3.0 | "Enabling quick JIT decreases startup time but can produce code with degraded performance characteristics. For example, the code may use more stack space, allocate more memory, and run slower." |
| `TieredCompilation.QuickJitForLoops` | **off** (omitted) | "If you omit this setting, quick JIT is not used for methods that contain loops." |
| Dynamic PGO | **on** since .NET 8 | "On average, dynamic PGO increases performance by about 15%" |

— <https://learn.microsoft.com/en-us/dotnet/core/runtime-config/compilation> and
<https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-8/runtime>

*Applied to SwiftLocate:* the defaults are already the right shape. Two specific warnings:

- **Do not disable quick JIT** to chase steady-state speed. It would trade a slower first
  keystroke for a marginally faster hundredth — the wrong trade for a launcher, where the
  first keystroke after launch is the one users notice.
- **`QuickJitForLoops` is the one default that might be worth flipping to `true`**, because
  the hot loops here (`MatchHighlighter`, `SearchResultRanker`, the row-build loop) are
  short-lived and re-entered per keystroke; if they contain loops they stay tier-0. This is a
  **candidate to measure**, not a recommendation: the doc explicitly warns that "long-running
  loops can get stuck in less-optimized code for long periods"
  (<https://learn.microsoft.com/en-us/dotnet/core/runtime-config/compilation>), and a ranking
  pass over thousands of candidates *is* a long-running loop.

### 5.3 `PublishReadyToRun`

> "R2R binaries improve startup performance by reducing the amount of work the just-in-time
> (JIT) compiler needs to do as your application loads."
> "In general, the size of an assembly will grow to between two to three times larger… However,
> in return the number of methods compiled at runtime is typically reduced substantially."
> "The startup improvement discussed here applies not only to application startup, but also to
> the first use of any code in the application."

— <https://learn.microsoft.com/en-us/dotnet/core/deploying/ready-to-run>

The last sentence is the one that matters for a launcher: first-keystroke latency, not just
cold start. The same page's honest caveat: "Applications that have small amounts of code will
likely not experience a significant improvement from enabling ReadyToRun, as the .NET runtime
libraries have already been precompiled with ReadyToRun." SwiftLocate is a mid-sized WPF app
with a large amount of its own ranking/filtering code, so the benefit is plausible but
**unquantified for this app**.

Also documented and important: **R2R and tiered compilation cooperate.** "Ahead-of-time
generated code is not as highly optimized as code produced by the JIT. To address this issue,
tiered compilation will replace commonly used ReadyToRun methods with JIT-generated methods."
So enabling R2R does not cost steady-state performance.

The publish is already self-contained, RID-specific, and **not** single-file
(`ExplorerTypeSearch.csproj:19,31,32`), which is precisely the shape R2R is documented to
need: "R2R is only available when you publish an app that targets specific runtime environments
(RID)" — <https://learn.microsoft.com/en-us/dotnet/core/deploying/ready-to-run>. So
`<PublishReadyToRun>true</PublishReadyToRun>` is a one-line, low-risk experiment.

`PublishReadyToRunComposite` is *not* recommended here: "Compilation takes significantly
longer. The application is significantly larger. Only self-contained deployments are
supported." — same page. The build-time cost is real and the win over normal R2R is
undocumented for a single-assembly app.

### 5.4 ReadyToRun vs AOT for WPF — AOT is a dead end, and it is documented

This is not a judgement call. From the trimming incompatibilities page:

> "**WPF** — The Windows Presentation Foundation (WPF) framework makes substantial use of
> reflection and some features are heavily reliant on runtime code inspection. It's not
> possible for trimming analysis to preserve all necessary code for WPF applications.
> **Unfortunately, almost no WPF apps are runnable after trimming, so trimming support for WPF
> is currently disabled in the .NET SDK.**"

— <https://learn.microsoft.com/en-us/dotnet/core/deploying/trimming/incompatibilities>

And Native AOT "Requires trimming, which has limitations" and "Implies compilation into a
single file, which has known incompatibilities"
— <https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/>. Both prerequisites
fail for this app: trimming is SDK-disabled for WPF, and single-file is already known-broken
here (the csproj records a proven startup crash: "Single-file Release crashes at startup inside
WPF HwndSubclass (`DllNotFoundException` in `SetWindowLongPtrWndProc`, proven 2026-09-10)").

**Conclusion: ReadyToRun yes; Native AOT no; trimming no; single-file no.** The upvote
request exists upstream (<https://github.com/dotnet/wpf/issues/11205>) but is open, not shipped.

### 5.5 `GCHeapHardLimit` / `GCSettings.LatencyMode`

- **`GCHeapHardLimit`**: "The heap hard limit is defined as the maximum commit size, in bytes,
  for the GC heap and GC bookkeeping. This setting only applies to 64-bit computers."
  — <https://learn.microsoft.com/en-us/dotnet/core/runtime-config/garbage-collector>
  *Recommendation:* **do not set it.** It exists to bound memory in constrained/container
  environments, with the documented default being 20 MB or 75% of the container limit there.
  On a desktop with no container limit there is no documented benefit, and the risk is real:
  hitting the limit produces `OutOfMemoryException` or forced aggressive collections at
  unpredictable moments — the opposite of "near-zero idle CPU with no latency spikes".
  If a footprint ceiling is ever required, `System.GC.ConserveMemory` (1-9) is the documented
  knob: "Configures the garbage collector to conserve memory at the expense of more frequent
  garbage collections and possibly longer pause times." Stated trade-off, not a free win.
- **`GCSettings.LatencyMode`**: `LowLatency` "suppresses generation 2 collections and performs
  only generation 0 and 1 collections. It can be used only for short periods of time. Over
  longer periods, if the system is under memory pressure, the garbage collector will trigger a
  collection" and it "is available only for workstation garbage collection." `SustainedLowLatency`
  "can be used for longer periods of time" but "results in a larger managed heap size than
  other modes. Because it does not compact the managed heap, higher fragmentation is possible."
  — <https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/latency>

  *Recommendation:* **do not set a latency mode for a tray app.** The documented guidance is
  to wrap "short-term, time-sensitive operations" — i.e. a keystroke-driven render window would
  have to be entered and exited on every keystroke, which is a per-keystroke global-mode flip
  and a process-wide hazard ("Because the `LatencyMode` property setting is process-wide,
  `OutOfMemoryException` exceptions can be generated on any thread that is allocating").
  Trying to suppress gen2 during typing would trade a rare, bounded pause for a systemic risk.

### 5.6 `SetProcessWorkingSetSize` / `EmptyWorkingSet` — why modern guidance says don't

The API is documented and does exactly what it sounds like: "Removes as many pages as possible
from the working set of the specified process."
— <https://learn.microsoft.com/en-us/windows/win32/api/psapi/nf-psapi-emptyworkingset>
The equivalent via `SetProcessWorkingSetSize` is documented too: "If both
`dwMinimumWorkingSetSize` and `dwMaximumWorkingSetSize` have the value `(SIZE_T)–1`, the
function removes as many pages as possible from the working set of the specified process."
— <https://learn.microsoft.com/en-us/windows/win32/api/memoryapi/nf-memoryapi-setprocessworkingsetsize>

The documented reason not to call it on a timer is the definition of a working set on the same
page:

> "The working set of a process is the set of memory pages in the virtual address space of the
> process that are currently resident in physical memory. **These pages are available for an
> application to use without triggering a page fault.**"

Emptying it therefore *guarantees* page faults on the very next keystroke — i.e. it converts a
cosmetic Task Manager number into hard page faults on the latency-critical path. The
`SetProcessWorkingSetSize` page also carries a system-level caution: "When you increase the
working set size of an application, you are taking away physical memory from the rest of the
system… you must use the `SetProcessWorkingSetSize` function carefully. You must always
consider the performance of the whole system."

**UNVERIFIED:** I could not locate a current Microsoft page that says in so many words "do not
call `EmptyWorkingSet` periodically". The claim that this is "modern guidance" should be
treated as folklore with a strong documented mechanism behind it, not as a citable
pronouncement. What *is* citable is that the mechanism is a guaranteed page-fault generator,
which is sufficient reason to forbid it here. **Mark this as rejected** (§Rejected) and note
it as a *measurable* if anyone insists: process private page-fault delta across one keystroke,
with and without the trim.

### 5.7 LOH behaviour from large `List<T>`

> "If an object is greater than or equal to 85,000 bytes in size, it's considered a large
> object."
> "Since the LOH is only collected during generation 2 GCs, the LOH segment can only be freed
> during such a GC."
> "The CLR makes the guarantee that the memory for every new object it gives out is cleared.
> This means the allocation cost of a large object is dominated by memory clearing… Clearing
> the memory of a 16-MB object on a 2-GHz machine takes approximately 16 ms."
> "Because of this, we recommend that you allocate a pool of large objects that you reuse
> instead of allocating temporary ones."

— <https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/large-object-heap>

Threshold maths for SwiftLocate: a `List<SearchResult>` on x64 has an 8-byte reference per
element plus array header, so a `List<T>` crosses 85 000 bytes at roughly **10 000 elements**;
a `List<SearchResultViewModel>` likewise. Current ceilings are far below that
(`PreparedFetchLimit`-clamped candidate budgets, `MaxResults` defaults in the low hundreds), so
**today's lists are SOH, not LOH** — the current design is fine.

The documented risk that *does* apply is the "allocate a pool of large objects that you reuse
instead of allocating temporary ones" rule generalised down: `EverythingGlobalSearchSource.cs:82`
allocates a fresh `List<SearchResult>(rows.Count)` per query and `SearchPopup.xaml.cs:1575`
a fresh `List<SearchResultViewModel>` per render. At tens of thousands of keystrokes per
session that is a steady gen0 churn that is trivially avoidable by reusing a cached list with
`Clear()`. Not a latency item at current sizes; a footprint/GC-frequency item, and the cheap
half of the §1 recommendation.

`GCSettings.LargeObjectHeapCompactionMode` exists "to specify that the LOH should be compacted
during the next full blocking GC" — same page. **Do not use it** here: it is a blocking gen2
compaction, the exact pause class the product cannot afford, and the app has no measured LOH
pressure to relieve.

---

## 6. Win32 message / timer costs

### 6.1 `DispatcherTimer` vs Win32 `SetTimer` vs `ThreadPool` timers

The decisive documented property of `DispatcherTimer`:

> "The `DispatcherTimer` is reevaluated at the top of every `Dispatcher` loop."
> "Timers are not guaranteed to execute exactly when the time interval occurs, but they are
> guaranteed to not execute before the time interval occurs. This is because `DispatcherTimer`
> operations are placed on the `Dispatcher` queue like other operations. When the
> `DispatcherTimer` operation executes is dependent on the other jobs in the queue and their
> priorities."

— <https://learn.microsoft.com/en-us/dotnet/api/system.windows.threading.dispatchertimer>

Two separate consequences:

1. **Idle cost.** "Reevaluated at the top of every `Dispatcher` loop" means a running
   `DispatcherTimer` participates in every queue iteration. For a 1 Hz repair tick that is
   mostly inert on a truly idle dispatcher (no messages, no loops) — but the moment *any*
   message traffic exists (Explorer hover, foreground watcher events, mouse moves routed to
   the shell), the timer's due-time check rides along. The magnitude is **UNVERIFIED** and
   probably small; the *architectural* point stands — a housekeeping tick that touches no UI
   state has no business on the UI dispatcher.
2. **Priority is the real lever, and it is already used correctly.** `DispatcherPriority`
   ordering is `SystemIdle 1 < ApplicationIdle 2 < ContextIdle 3 < Background 4 < Input 5 <
   Loaded 6 < Render 7 < DataBind 8 < Normal 9 < Send 10`
   (<https://learn.microsoft.com/en-us/dotnet/api/system.windows.threading.dispatcherpriority>).
   `IconReveal` constructs `new DispatcherTimer(DispatcherPriority.Background, dispatcher)`
   (`IconReveal.cs:64`). Because `Background` (4) is **below** `Input` (5), an icon tick can
   never preempt a keystroke. **That single line is a load-bearing performance decision** and
   should be commented as such so a future cleanup does not "modernise" it to `Normal`.
   Worth knowing: `Render` is 7, i.e. *above* `Input` — so a `Render`-priority timer would
   preempt typing. Do not go there.

The other two timer families:

- `System.Threading.Timer` — "The method does not execute on the thread that created the
  timer; it executes on a `ThreadPool` thread supplied by the system", and "The callback method
  executed by the timer should be reentrant, because it is called on `ThreadPool` threads. The
  callback can be executed simultaneously on two thread pool threads if the timer interval is
  less than the time required to execute the callback."
  — <https://learn.microsoft.com/en-us/dotnet/api/system.threading.timer>
  Documented resolution caveat: "The `Timer` class has the same resolution as the system clock…
  approximately 15 milliseconds" — irrelevant for a 1 s tick, disqualifying for a 15 ms one.
  Note `IconReveal`'s `GapMs = 15` sits exactly at that resolution; it works because WPF's
  `DispatcherTimer` is not the same clock, but a 15 ms `DispatcherTimer` interval is a
  suspicious-looking constant that deserves a comment (it is "as fast as makes no difference",
  not "15 ms exactly").
- Win32 `SetTimer` — "Creates a timer with the specified time-out value"; if `uElapse` is
  "less than `USER_TIMER_MINIMUM` (0x0000000A), the timeout is set to `USER_TIMER_MINIMUM`."
  — <https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-settimer>
  And timers are approximate by design: "Because a timer's accuracy depends on the system clock
  rate and how often the application retrieves messages from the message queue, the time-out
  value is only approximate."
  — <https://learn.microsoft.com/en-us/windows/win32/winmsg/about-timers>
  Setting a `TimerProc` means "the function is called during the Message Loop and `WM_TIMER` is
  not dispatched to the `WNDPROC`" — a callback on the installing thread's message loop, which
  is precisely what `ListenerThread` already owns.

**Recommendation for the 1 s hook-repair tick:** put it on the `ListenerThread` (which already
runs a `GetMessage` loop, `ListenerThread.cs:110-121`) using Win32 `SetTimer` with `hWnd=NULL`
or `System.Threading.Timer`. The repair (`GlobalHook.Restart`, `GlobalHook.cs:76-87`) touches
a hook handle and a delegate, not UI state, so it does not need the dispatcher. This makes the
idle profile literally "blocked in `GetMessage`" on every thread except the pre-existing
listener — the closest thing to zero idle CPU the platform allows.

### 6.2 What an idle `DispatcherTimer` actually costs

Documented facts (above): it is reevaluated per dispatcher loop; it does not fire early; its
`Tick` runs at the chosen priority. Undocumented: the per-iteration check cost. **UNVERIFIED at
the nanosecond level.**

The *wrong* mental model to avoid: "a stopped timer is free, a running 1 Hz timer is ~free".
Both are near-free; the difference that matters is not CPU, it is **queue presence** — a
running timer is a persistent reason for the dispatcher to have work, which interacts badly
with anything that measures "is the UI idle?" (e.g. `ApplicationIdle` warmup paths such as
`SystemFileIcons.Warmup`, which is invoked "from the controller's ApplicationIdle warmup",
`SystemFileIcons.cs:166-168`). A forever-running `Background`-priority timer can starve
`ApplicationIdle` work indefinitely. If a warmup ever stops running in the field, this is the
first suspect.

Corollary and a concrete improvement already visible in the code: `IconReveal.OnTick` does
`_timer.Stop()` then, if work remains, `_timer.Interval = ...; _timer.Start()`
(`IconReveal.cs:139-151`). For a 40-row list at 4 rows/15 ms that is ~10 stop/start pairs per
render — 10 re-registrations with the dispatcher per keystroke. A single timer at a fixed
`GapMs` that self-stops when `Pending == 0` removes the churn; the delay/gap ambiguity is
handled by setting `Interval` once at `Arm` time. Small, contained, low risk.

### 6.3 `SystemEvents` and `PowerModeChanged`

`SystemEvents.PowerModeChanged` "Occurs when the user suspends or resumes the system."
— <https://learn.microsoft.com/en-us/dotnet/api/microsoft.win32.systemevents.powermodechanged>

Three documented constraints, all of which `PowerSessionWatcher` already respects:

- **It needs a message pump.** "This event is only raised if the message pump is running. In a
  Windows service, unless a hidden form is used or the message pump has been started manually,
  this event will not be raised." — same page. A WPF tray app has one; a hypothetical headless
  variant would not.
- **Handlers must be fast, for the good of other processes.** "Do not perform time-consuming
  processing on the thread that raises a system event handler because it might prevent other
  applications from functioning." — <https://learn.microsoft.com/en-us/dotnet/api/microsoft.win32.systemevents>
  `PowerSessionWatcher` correctly marshals to the dispatcher rather than doing work inline
  (its doc comment at `:29,43` records exactly this).
- **Static event ⇒ must detach.** "Because this is a static event, you must detach your event
  handlers when your application is disposed, or memory leaks will result."
  — `SystemEvents.PowerModeChanged` page. Detached at `PowerSessionWatcher.cs:97-101`. Good.
- `SystemEvents` raises on its own thread: "When a system event is raised, any delegates
  attached to the event are called using the thread that monitors for system events. Therefore,
  you should make any calls from your event handlers thread-safe."
  — <https://learn.microsoft.com/en-us/dotnet/api/microsoft.win32.systemevents>

No change recommended. The cost profile of `SystemEvents` itself is not published; it is a
single window on a dedicated thread and is already the documented-cheapest way to learn about
suspend/resume. **Do not replace it with a polling timer** — that would convert an event into
idle CPU, violating a hard requirement.

One `SystemEvents` member worth knowing about and *not* using: `SystemEvents.CreateTimer` /
`TimerElapsed` exist ("Creates a new window timer associated with the system events window" —
<https://learn.microsoft.com/en-us/dotnet/api/microsoft.win32.systemevents>). They would put a
housekeeping tick on the shared system-events thread, which the docs warn is shared with other
applications' event delivery. Wrong tool.

---

## 7. Low-level keyboard hook

### 7.1 The documented latency requirement

This is the sharpest documented constraint in the whole app:

> "The hook procedure should process a message in less time than the data entry specified in
> the `LowLevelHooksTimeout` value in the following registry key:
> `HKEY_CURRENT_USER\Control Panel\Desktop`. The value is in milliseconds. If the hook procedure
> times out, the system passes the message to the next hook. However, on Windows 7 and later,
> **the hook is silently removed without being called. There is no way for the application to
> know whether the hook is removed.**
> **Windows 10 version 1709 and later** The maximum timeout value the system allows is 1000
> milliseconds (1 second). The system will default to using a 1000 millisecond timeout if the
> `LowLevelHooksTimeout` value is set to a value larger than 1000."

— <https://learn.microsoft.com/en-us/windows/win32/winmsg/lowlevelkeyboardproc>

Three facts that shape the whole design:

1. The budget is up to **1 s** but a *silent* removal is the failure mode — so the practical
   budget is "as fast as possible", and the consequence of exceeding it is not a slow keystroke
   but a **permanently dead listener until restart**.
2. The read-side corollary is a **protocol mistake**, documented: "When this callback function
   is called in response to a change in the state of a key, the callback function is called
   before the asynchronous state of the key is updated. Consequently, the asynchronous state of
   the key cannot be determined by calling `GetAsyncKeyState` from within the callback
   function." — same page. `KeyboardHookService` correctly uses `GetKeyState`-style `IsDown`
   probes plus the event's own `LLKHF_ALTDOWN` bit (`:68-74`), not `GetAsyncKeyState`.
3. The callback runs **in the context of the installing thread**: "This hook is called in the
   context of the thread that installed it. The call is made by sending a message to the thread
   that installed the hook. Therefore, the thread that installed the hook must have a message
   loop." — same page. `ListenerThread` exists exactly for this (`ListenerThread.cs:7-13`), and
   its rationale comment ("A low-level hook's callback runs on the thread that installed it,
   and Windows removes the hook when that callback is late. Keeping this thread off the screen
   thread means a busy window cannot drop the listener") is a correct reading of the docs.

The 1 s repair pattern in `GlobalHook.Restart` (`GlobalHook.cs:76-87`) is a correct response to
"the hook is silently removed… There is no way for the application to know". `UnhookWindowsHookEx`
returning false is the only detectable signal, and the code treats it as "already dropped"
rather than as an error (`:80-85`) — which is right.

One additional documented hazard the code should acknowledge: **hooks slow the system down as a
whole.** "Hooks tend to slow down the system because they increase the amount of processing the
system must perform for each message. You should install a hook only when necessary, and remove
it as soon as possible." and "You should use global hooks only for debugging purposes;
otherwise, you should avoid them. Global hooks hurt system performance and cause conflicts with
other applications that implement the same type of global hook."
— <https://learn.microsoft.com/en-us/windows/win32/winmsg/about-hooks>

That second sentence is the strongest documented argument for the existing `Pause`/`Restart`
lifecycle (`GlobalHook.cs:55-87`): the hook is removed "while no file window is in front". That
is not just a battery optimisation, it is what Microsoft tells you to do.

### 7.2 Why the callback must be fast — the .NET-specific extra

Beyond the timeout, `SetWindowsHookEx` has a managed-code trap that is documented and easy to
hit: "In .NET apps, you must ensure the callback is not moved around by the garbage collector
(otherwise your app will crash with an `ExecutionEngineException`). One way to do this is by
making the callback a static method of your class."
— <https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowshookexw>

`GlobalHook` roots the delegate in a field (`_proc = callback`, `GlobalHook.cs:36`) — the other
documented-safe pattern. It is worth an explicit comment, because "make it static" and "root
the delegate" are the only two safe options and a refactor that stores the delegate in a local
would produce an intermittent `ExecutionEngineException`/crash that is very hard to diagnose.

Also documented and relevant to the *dispatch* contract: `CallNextHookEx` "is optional, but it
is highly recommended; otherwise, other applications that have installed hooks will not receive
hook notifications and may behave incorrectly as a result." — same page. The code chains on
every path except a deliberate swallow (`:86, :98`), matching the documented exception ("unless
you absolutely need to prevent the notification from being seen by other applications").

### 7.3 The 1-second repair pattern — assessed

The pattern is sound and is arguably the only documented-safe approach, because the failure is
silent. Two refinements, both derived from the docs above:

- **Do not run the repair on the UI dispatcher.** The repair is a `SetWindowsHookEx` call; if
  it blocks (it can, in principle), the UI freezes for its duration. Put it on `ListenerThread`
  (§6.1).
- **Back off on repeated failure.** `Restart` throws `Win32Exception` when the system refuses
  the new hook, and the comment says "the caller logs and keeps running — the next tick
  retries". At 1 Hz, a persistent refusal produces one log line per second forever — a slow
  disk fill that also violates "near-zero idle CPU" in the pathological case. Exponential
  backoff (1 s → 2 s → 4 s … capped) is a small, clearly-correct change.

Cost note, documented: installing/removing a global hook is not free — "installing one affects
all applications in the same desktop as the calling thread"
(<https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowshookexw>).
So the repair should not run *more* often than necessary; 1 s is a reasonable compromise, and
`Pause` while no file window is in front is the correct primary strategy with repair as the
backstop.

### 7.4 Raw Input vs `WH_KEYBOARD_LL` for a non-swallowing listener

Microsoft's own recommendation, stated twice in the same paragraph:

> "Note — Debug hooks cannot track this type of low level keyboard hooks. If the application
> must use low level hooks, it should run the hooks on a dedicated thread that passes the work
> off to a worker thread and then immediately returns. **In most cases where the application
> needs to use low level hooks, it should monitor raw input instead. This is because raw input
> can asynchronously monitor mouse and keyboard messages that are targeted for other threads
> more effectively than low level hooks can.**"

— <https://learn.microsoft.com/en-us/windows/win32/winmsg/lowlevelkeyboardproc>

Raw Input mechanics:

- "By default, no application receives raw input. To receive raw input from a device, an
  application must register the device." Registration is `RegisterRawInputDevices` with the
  keyboard TLC (`UsagePage = 0x01`, `UsageID = 0x06`); data arrives as `WM_INPUT`.
  — <https://learn.microsoft.com/en-us/windows/win32/inputdev/about-raw-input>
- **Foreground and background:** "An application can receive data when it is in the foreground
  and when it is in the background (if registered with `RIDEV_INPUTSINK`)." — same page.
- **Critical documented constraint for a launcher:** "Only one window per raw input device
  class may be registered to receive raw input within a process (the window passed in the last
  call to `RegisterRawInputDevices`). **Because of this, `RegisterRawInputDevices` should not be
  used from a library**, as it may interfere with any raw input processing logic already present
  in applications that load it."
  — <https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerrawinputdevices>
  SwiftLocate is an app, not a library, so the conflict does not apply — but it does mean the
  registration is a process-wide singleton that must be owned by exactly one place.
- `WM_INPUT` does not tell you *what* the key was without a translation step:
  `GetRawInputData` yields scan codes and virtual-key info, and the standard read pattern is
  documented in detail (including the `GetRawInputData` → then `GetRawInputBuffer` ordering
  trap). — same pair of pages.

**The honest verdict for SwiftLocate: partially applicable, and the risk is high.**

- The recommendation applies to *listeners*. SwiftLocate's hook is not purely a listener: while
  a search session owns the keyboard it **swallows** keys
  (`KeyboardHookService.cs:85-86`, `KeyOwnershipPolicy`). Raw input cannot swallow anything —
  it is asynchronous observation. So the hook cannot simply be replaced.
- The defensible hybrid is: Raw Input for the always-on observation path (so the global hook is
  not installed at all while idle, satisfying Microsoft's "remove it as soon as possible"), and
  `WH_KEYBOARD_LL` installed only while a session is live and swallowing is required. That
  strictly reduces the time a global hook exists, which is the documented goal.
- **The risk is high enough that this should be last on the list.** Two input paths mean two
  definitions of "key down" (scan-code based vs `vkCode` based), two behaviours for injected
  input (`LLKHF_INJECTED` is documented; raw input's equivalent is not symmetric), and IME /
  `ToUnicode` differences. If it is attempted, it must be gated behind the existing diagnostic
  logging and the p50/p95 measurement (§8.5), so a regression is visible rather than felt.

### 7.5 What the hook callback must never do (and the code already forbids)

From the timeout rule: any blocking call in the callback risks silent permanent removal. The
code's own contract enumerates the bans (`KeyboardHookService.cs:37-39`: "no `ToUnicode`, COM,
Everything, WPF, disk I/O, logging, waits, sleeps, or classification") and implements only O(1)
`user32` reads plus a `Stopwatch.GetTimestamp()`. Two additions worth making to that contract:

- **No allocation — and this one is currently violated.** `KeyboardEvent` is declared as
  `public sealed record KeyboardEvent(...)` (`KeyboardHookService.cs:133`). A `record` is a
  **reference type**, so `KeyboardEvent.FromVirtualKey(...)` at `:84` allocates one heap object
  **per key-down event**, from inside a callback that must return in microseconds and whose
  lateness causes silent, permanent hook removal (§7.1). Worse, the allocation rate is
  user-driven and unbounded: a fast typist at 10 keys/s is 36 000 allocations/hour purely from
  the hook, each one a potential GC trigger *while the system-wide input chain is waiting on
  this callback*.
  **Fix:** make it a `readonly struct` (or a `readonly record struct`). It carries only
  `int`/`bool`/`long` fields, so this is a mechanical change with no semantic effect. Note the
  dispatch target must then take it by value or `in` — and any code that stores it past the
  callback must still copy it, which the current design already does not do. This is the
  single highest value-per-line change in the whole hook section.
- **No `try/catch` over anything that can throw a first-chance exception** — currently the
  `try` wraps the whole body (`:65-95`). First-chance exception cost in a hook callback is on
  the critical path. It is defensive and correct to keep, but it must not become a place where
  exceptions are *expected*.

---

## 8. Search UX / latency

### 8.1 Debounce vs cancellation-token-per-keystroke

The strongest primary-source argument that debouncing is *conditionally* correct comes from a
tool that debounces for exactly one reason — and that reason does not apply here:

> "`sleep 0.1` in the reload command is for 'debouncing'. **This small delay will reduce the
> number of intermediate Ripgrep processes while we're typing in a query.**"

— fzf, ADVANCED.md, "Using fzf as interactive Ripgrep launcher",
<https://github.com/junegunn/fzf/blob/master/ADVANCED.md>

Debounce in fzf's pattern exists to avoid **process creation** — a cost of tens of milliseconds
per spawn. SwiftLocate has a hard requirement of *no per-keystroke process creation*, and it
meets that requirement by calling an in-process SDK. So the cost that debounce was invented to
avoid is **absent**, and the 150 ms is pure added latency:

```
keystroke → 150 ms wait → Everything_QueryW → rank → paint
```

The primary-source consequence: the app's own keystroke-to-paint budget is ~100 ms
(NN/g 0.1 s), and the debounce alone is 150 ms. **The current design cannot meet its stated
perception target on the median keystroke, regardless of how fast Everything is.**

Three documented-safe alternatives, in increasing order of change:

1. **Debounce only the expensive surface.** Paint the cheap, always-available rows
   (local/curated sections) immediately per keystroke; debounce only the whole-disk query.
   This is the "optimistic/incremental painting" pattern and needs no new machinery — the
   sections already exist as separate objects.
2. **Cancellation-token-per-keystroke with a trailing-edge-only paint.** Largely already
   implemented: `CancelDisk()` cancels the previous CTS and bumps `_diskRequest`
   (`GlobalSearchController.cs:817-827`), and `RunDiskQueryAsync` re-checks
   `request != _diskRequest` before painting (`:790`). The only thing to remove is the
   `await Delay(...)` at `:785`. The staleness guard is already correct, so removing the delay
   is a one-line change of *behaviour* with no change of *correctness*.
3. **Leading-edge query, trailing-edge paint.** Issue the query immediately on the first
   keystroke of a burst and coalesce the paint. Not documented anywhere as a WPF pattern;
   **UNVERIFIED** as an improvement over (2).

Recommended: (1) then (2). Keep a small debounce (≤ 40 ms) only if measurement shows the SDK
gate or the ranker being thrashed by intra-word keystrokes.

**Applied 2026-11-16, and what the measurement changed.** The debounce is gone
(`GlobalSearchController` no longer delays at all). The two things this section guessed wrong:

- *"It makes the ranker run 8-10× more often"* — the ranker is not the cost. 50,000 rows rank in
  **14 ms**, and a whole screen render (43 rows, real window) is **19 ms p50 / 37 ms p95**
  (2026-11-16). A keystroke therefore costs ~20 ms of UI work plus the async name band, against
  150 ms of pure waiting.
- *"Every keystroke issues a query"* is only half true: a keystroke only ever issues the **name**
  band (60-130 ms). The expensive PATH band (300-600 ms, not abortable) now waits for a 250 ms
  quiet window **inside** the source and is dropped before it is sent when the next key arrives —
  so a burst cannot queue scans on the static gate. That settle (not a typing debounce) is what
  the old constant was really protecting.

**Revised 2026-11-17 (owner-approved phased loading, `docs/Global-Search-Phased-Loading-Logic.md`).**
Experience showed that with no quiet wait at all, a burst could still queue name bands behind the
static gate and keys waited up to 580 ms. Alternative (1) is now the shipped design, for the
whole-disk query only: the caret and the local lists paint on every key, a **150 ms quiet wait**
(`GlobalSearchPhasePolicy.QuietWaitMs`) holds the disk query, and Stage 1 (name band) paints before
Stage 2 (path band, behind its own 250 ms settle) appends under the `Also matching folder paths`
divider. Measured through the real window and the real index on 2026-11-17: key handler **0.28 ms
avg / 3.76 ms max**; typing paint **7.9-9.6 ms** (10 local rows + 3 skeleton rows) against
**52.5-65 ms** for the old 85-row paint; the name band starts 42-75 ms after the wait.

### 8.2 How Everything structures an in-flight query — and the cancellation we are missing

The SDK documents two query modes, and SwiftLocate uses only the blocking one:

- `Everything_Query(TRUE)` — "send the IPC Query and wait for the results."
- `Everything_Query(FALSE)` — "post the IPC Query and return immediately." Requires
  `Everything_SetReplyWindow` first (`EVERYTHING_ERROR_INVALIDCALL` otherwise), then
  `Everything_IsQueryReply` in the window's message handler.
— <https://www.voidtools.com/support/everything/sdk/everything_query/>

The **documented** cancellation idiom is the reply ID:

> "Call `Everything_SetReplyID` with a unique identifier to specify multiple searches."
— <https://www.voidtools.com/support/everything/sdk/everything_setreplywindow/>

> "`Everything_IsQueryReply` … checks if the `ReplyID` matches the `dwData` member of the
> `COPYDATASTRUCT`. If they match the function makes a copy of the query results."
> "If the function returns `TRUE` you should return `TRUE`."
— <https://www.voidtools.com/support/everything/sdk/everything_isqueryreply/>

That is a **monotonically-increasing request id with reply filtering** — i.e. the exact
"supersede the in-flight query" semantics SwiftLocate hand-rolls with `_diskRequest`, except
the SDK supports it natively and non-blockingly. The current design instead serialises
everything through `SemaphoreSlim _gate` (`EverythingSearchService.cs:21`), whose own comment
records the limitation honestly: "an in-flight native query is not abortable (SDK limitation)
but completes in milliseconds."

Also documented and relevant to the SDK's concurrency model: "The SDK is a basic IPC wrapper",
"Thread safe", "Support for blocking and non-blocking mode"
— <https://www.voidtools.com/support/everything/sdk/> — and "The search state is not modified
from a call to `Everything_Query`" (<https://www.voidtools.com/support/everything/sdk/everything_query/>),
which implies the search parameters are snapshotted at `Query` time.

**UNVERIFIED:** whether two overlapping non-blocking queries with distinct `ReplyID`s can be
in flight with *different* search strings, given that `Everything_SetSearch`/`SetMax` are
process-global setters. The docs support multiple *reply IDs* but do not state that the search
state is captured per query. **This must be prototyped against a running Everything before the
gate is removed.** If per-query state is not isolated, the correct minimal change is to keep the
gate but move the wait off the UI thread (already done) and shrink the critical section (already
done except for result materialisation, `:85-117`).

**Prototype attempt, 2026-11-16 — stopped at "no reply ever arrives".** A throwaway harness
(`Everything64.dll`, C# P/Invoke) created a window (tried both `HWND_MESSAGE` and a hidden
top-level `WS_POPUP`), called `Everything_SetReplyWindow` + `Everything_SetReplyID`, posted two
overlapping `Everything_QueryW(false)` calls with different search strings, and pumped messages
for 4 s each round. Result: `Everything_QueryW(false)` returned **TRUE**, `Everything_GetLastError()`
stayed **0**, and the window received **no `WM_COPYDATA` at all** (only creation messages
`0x81/0x83/0x1/0x5/0x3`). Everything 1.4.1 therefore did not reply to a message-only or a hidden
top-level window from a console process in this setup. The remaining hypothesis is that the reply
window must belong to a real interactive window/message loop the SDK can see; that is **not
proven**, so the feature stays unimplemented and the blocking gate stays. This matters less than
it did: after the settle window, the only way a non-abortable scan can block a keystroke is a
burst that pauses for >250 ms and then resumes — narrow, and the case the diagnostics measure
(`globalsearch.query.cancelled`).

### 8.3 Optimistic / incremental result painting

The pattern is: paint something plausible immediately, refine it when the authoritative answer
arrives. SwiftLocate already has all three ingredients and does not combine them:

- **Local truth:** the open folder's direct listing (`DirectFolderListing.Read`) is a live,
  cheap read that is authoritative for the rows users most often want. It is currently
  *sequenced before* the Everything query inside one task
  (`EverythingSearchService.cs:77-83`), so its results are not painted until the disk query
  returns. Painting it first is the single cheapest incremental win available.
- **Curated truth:** Favourites/History/Recent need no query at all
  (`GlobalSearchController`, `EverythingGlobalSearchSource` only handles the disk scope). These
  should paint on keystroke zero and never flicker.
- **A coalescing primitive:** `_diskRequest` already provides "ignore stale paint".

Documented support for *why* incremental beats complete: the whole `IconReveal` design is
precedent — "Rows and text are painted; the reserved icon slots fill from the shared trailing
schedule" (`GlobalSearchWindow.xaml.cs:601-604`). Text-then-icons is incremental painting
already; the recommendation is to apply the same principle to *rows* (local-then-disk) rather
than only to *icon slots within rows*.

Behaviour-change risk: an incrementally painted list **reorders** when the disk rows arrive. If
the selected row is index-based (it is: `selectedIndex`, `_selectedIndex`,
`GlobalSearchWindow.xaml.cs:582,599`), a reorder silently moves the selection out from under
the user's Enter key. The mitigation is to key selection to row identity, not index — a real
behaviour change to plan for.

### 8.4 Everything's own freshness guarantees

The requirement "a file created a moment ago must appear on the next keystroke" is satisfied by
two documented mechanisms, and the split between them matters:

> "Everything will maintain name, path and any optional information in real-time."
> "File information that is indexed can be searched instantly. Extra information that is not
> indexed is gathered when required. For example, when displaying, searching or sorting.
> Gathering unindexed information can be quite slow for many results."

— <https://www.voidtools.com/support/everything/indexes/>

Two consequences:

1. **Default indices are name and path only**; size and date-modified are indexed by default,
   everything else is not. So a query that *sorts or filters* on unindexed information is
   explicitly documented as "quite slow for many results". SwiftLocate's ranker sorts in
   managed code after the fetch, so it is not affected — but any future "sort by size/date"
   feature would be, and the fix is an Everything index setting, not app code.
2. **"Real-time" is Everything's monitor, not SwiftLocate's.** So for the *open folder* the app
   must not trust the index — which is exactly why `DirectFolderListing` exists and why its
   doc comment says "Everything's index can lag behind a folder the person is looking at".
   That design is correct and should not be traded away for the simplicity of "just query
   Everything".
3. Everything 1.5 adds an **Index Journal** ("a list of all the changes made to your Everything
   index… reflects changes made to your index in real-time") — "Requires Everything 1.5".
   — <https://www.voidtools.com/support/everything/index_journal/>
   This is the documented mechanism if the app ever wants change notifications instead of
   re-querying. **Not applicable today** (requires 1.5, not guaranteed present), and it does
   not appear in the SDK surface documented at
   <https://www.voidtools.com/support/everything/sdk/>. Do not design against it.

Also documented and useful: `Everything_SetMax`'s own sizing advice, quoted in the ranked table
— "If you are displaying the results in a window, set the maximum number of results to the
number of visible items in the window."
— <https://www.voidtools.com/support/everything/sdk/everything_setmax/>

### 8.5 Measuring p50/p95 keystroke-to-paint

There is no documented WPF recipe for this; the honesty requirement is to say so. **UNVERIFIED
as a pattern**; what follows is a proposal built from documented primitives, not a citation.

The timing points that are documented:

- **Stamp at the hook.** Already done: `long hookTimestamp = Stopwatch.GetTimestamp();`
  (`KeyboardHookService.cs:83-84`) with the correct rationale in the comment — without it you
  only measure "session.start → popup.show", which "understates perceived show/hide time".
  `KBDLLHOOKSTRUCT.time` is also available ("The time stamp for this message, equivalent to
  what `GetMessageTime` would return", <https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-kbdllhookstruct>)
  but it is `DWORD` milliseconds and loses sub-millisecond resolution relative to
  `Stopwatch.GetTimestamp`; use it only for sanity, never as the source of truth.
- **Stamp at paint.** The only honest end point is "the pixels changed". WPF exposes
  `CompositionTarget.Rendering`, and Microsoft's own guidance on it is a warning rather than a
  recipe: "The `CompositionTarget.Rendering` event causes WPF to continuously animate. If you
  use this event, detach it at every opportunity."
  — <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-other-recommendations>
  So: attach for exactly one frame after a render, record, detach. A permanently attached
  handler would itself be a rendering performance regression.
- **Roll-up.** Percentiles must be computed over a ring buffer of samples, not averaged. Nothing
  in the WPF/GC docs prescribes this; it is standard practice and should be labelled as such.

The minimum viable instrument set, all cheap enough to leave on in the Release build behind a
flag:
`keystroke(hook) → queryIssued → resultsApplied → layoutDone → firstFrameRendered`, reported as
p50/p95/max per surface. Without this, every recommendation in this report is an argument rather
than an engineering decision — and several of them (debounce removal §8.1, `QuickJitForLoops`
§5.2, Raw Input §7.4) can go either way on a given machine.

### 8.6 Everything query shapes measured on this machine (2026-11-16)

Local measurements, **not** primary-source claims: Everything 1.4.1.1030 (x64), `Everything64.dll`
from `src\ExplorerTypeSearch\Native`, 6,458,343 indexed items, warm index, best of 3-7 runs,
`Everything_QueryW(true)` timed on its own. The open-folder fixtures were a 24-entry folder and a
103,500-entry folder. These replace guesswork about which query shape is expensive.

| Query shape (word `report` unless noted) | Rows asked | Measured |
|---|---|---|
| `"report"` — name only, whole disk | 400 | **42-72 ms** |
| `"report"` — name only, whole disk | 50,000 | **62-124 ms** (read 18-26 ms, rank 14 ms) |
| `"report"` — path match (`Everything_SetMatchPath(true)`) | 400 | **314-579 ms** |
| `path:"**report**"` — same scan through the `path:` function | 400 | **558 ms** |
| `parent:"<24-entry folder>\"` | 200 | **334-358 ms** |
| `parent:"<folder>\" "<word>"` | 100-200 | **250-502 ms** |
| `path:"<folder>\*" "<word>"` — prefix range, *includes grandchildren in 1.4* | 200 | **46-90 ms** |
| `<word>` with `EVERYTHING_REQUEST_ATTRIBUTES`, 50,000 rows | 50,000 | **6,678 ms** (≈134 µs/row) |
| `!attrib:h` added to a whole-disk word (attribute index off) | 50,000 | **5,104 ms** |
| A query that matches nothing (IPC floor, no scan) | 100 | **31-46 ms** |
| `Everything_Reset()` | — | ~0 ms |

What the numbers mean for the code:

1. **`parent:` is the single most expensive query the app can send.** It is a full property scan
   in 1.4 (it does not use the path index), and it was being sent on every keystroke by
   `EverythingSearchService.SearchCore` for rows `DirectFolderListing.Read` already had.
   **Applied 2026-11-16:** `DirectFolderListing.AnswersWholeQuery` lets the folder read be the
   whole answer for a wildcard-free word, so the query is not sent and the static gate is not
   taken. A wildcard word, and a folder walk that was not complete (missing/unreadable folder, or
   an enumeration that threw), still go to the engine.
2. **`path:` is 4-7× faster than `parent:` but is not a drop-in replacement.** In 1.4 the
   wildcard crosses `\` (`path:"root\*"` returned grandchildren of `root`), so a direct-children
   scope built from `path:` would need a client-side parent filter — and would truncate badly in
   a folder with a large subtree. `parent:` stays the correct primitive where the engine must be
   asked.
3. **Attributes are the second most expensive request** and only affordable for a small window.
   The existing split (attributes for the popup's ≤100 rows, none for the wide candidate bands,
   hidden rows dropped from the ranked shortlist) is the right one — do not "simplify" it into
   `!attrib:h`, which measured **5.1 s**. (Both figures improve if the user enables Everything's
   size/date/attribute index; they do not by default.)
4. **Sorting is not the cost.** `EVERYTHING_SORT_NAME_ASCENDING` costs ~20-25 ms at 50,000 rows
   and ~2-5 ms at 400; `Everything_SetSort(0)` is treated as name-ascending, and there is no
   "unsorted" mode to switch to. Since `SearchResultRanker` re-orders afterwards the sort is
   wasted work, but it is not worth changing.
5. **The path band of Global Search is Everything's scan, not our code.** 400 rows took 314 ms in
   the engine, 0 ms to read; the name band of the same word is 42-62 ms. So §8.2's reply-ID work
   (making an in-flight scan supersedable) and §8.1's debounce removal are the only levers left
   for that band; cutting the row count does not help (100 rows still cost 536 ms).
6. **The folder walk can dwarf the query.** `DirectoryInfo.EnumerateFileSystemInfos` over a
   103,500-entry folder took 692 ms (4,690-entry `System32`: 58 ms). That is §4's territory, but
   it also means subfolder mode walks the same folder twice per keystroke
   (`SearchOrchestrator.PaintOpenFolderAsync` and `EverythingSearchService.SearchCore`) — a known,
   unclosed gap.
7. **Escaping is safe but two shapes cannot be searched in 1.4.** A quoted term with a literal
   `&quot:` / `&amp:` inside it is always read as a character entity, so a filename containing
   that exact text is unreachable; and `"` is illegal in a Windows filename, so the doubled-quote
   path in `EverythingQueryBuilder` is defensive only. Neither is worth code churn.
8. **Keeping the previous SDK state does not make typing cheaper.** A Reset-free sequence of
   progressively longer queries measured the same as Reset-before-each (name band 500 ms vs
   509 ms over 6 keystrokes; path band 2,133 ms vs 1,938 ms) — the SDK does not "search current
   results" for us.
9. **Global Search's own per-keystroke cost is now measured too.** Ranker over 50,000 rows:
   **14 ms**. One whole screen render (real `GlobalSearchWindow`, `SectionsHost` rebuilt): **19 ms**
   p50 / 37 ms p95 at 43 rows, **27 ms** at 80 rows, 0.5 ms at 1 row. A 50,000-row name band
   allocates **14.2 MB** (6,166 rows: 2.7 MB) — the price of ranking the engine's whole name
   answer, and the reason the 1-2 character prefixes use a narrower window. A single
   `File.GetAttributes` sweep of a 100-row shortlist (`DirectFolderListing.KeepVisible`) is 2.5 ms.
   The Recent existence checks (`AddKnownPaths`) cost ~1.1 ms per query for 50 local paths
   (0.02 ms each) — cheap locally, unbounded on a dead network path, which is why the answer is
   now memoised for 2 s.
10. **`@alias~` was the one Global Search shape still paying `parent:`.** Its query came from
    `EverythingQueryBuilder` (direct children), i.e. 250-500 ms. **Applied 2026-11-16:** the alias
    folder is read from disk (`EverythingGlobalSearchSource` folder-read seam +
    `DirectFolderListing.AnswersWholeQuery`) and the engine is asked only when that read did not
    finish or the word carries `*`/`?` — the same rule the popup uses.
11. **Not worth doing: the visual-tree rebuild.** The documented 3210 ms vs 46 ms comparison is
    for 5000 `TextBlock`s; this window renders 43-80 rows in 19-27 ms. Moving to an
    `ItemsControl` + `DataTemplate` would put selection, hit-testing, the per-row remove button,
    icon slots and the automation ids at risk for ~20 ms. Leave it until a felt problem appears.

---

## 9. Other techniques with a documented, measurable win for this shape of app

### 9.1 Build-config hygiene (free, and already almost right)

Verified against `ExplorerTypeSearch.csproj`: `UseWPF`, `Platforms=x64`,
`RuntimeIdentifier=win-x64`, `SelfContained=true`, `PublishSingleFile=false`. Missing and
recommended:

```xml
<ServerGarbageCollection>false</ServerGarbageCollection>   <!-- explicit: keep workstation -->
<PublishReadyToRun>true</PublishReadyToRun>                 <!-- §5.3 -->
<ConcurrentGarbageCollection>true</ConcurrentGarbageCollection> <!-- explicit: keep background GC -->
```
Rationale for each is §5.1 and §5.3. **Do not** add `PublishTrimmed`, `PublishAot`,
`PublishSingleFile`, `TieredCompilation=false`, or `GCHeapHardLimit` — see §5.4, §5.5, and the
csproj's own recorded single-file crash.

### 9.2 Startup: defer and reorder initialisation

Documented levers, all cheap:

- "Consider postponing initialization code until after the main application window is rendered."
- "If your application has multiple modules, merge them into a single module. This approach
  requires less CLR assembly-loading overhead."
- Configure the font cache service to start automatically, to avoid the first-WPF-app-after-reboot
  cost.
— <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/application-startup-time>

SwiftLocate already defers icon warmup to `ApplicationIdle` (`SystemFileIcons.Warmup`,
invoked "from the controller's ApplicationIdle warmup"). That is the right shape; note the
interaction with §6.2 (a permanently running `Background`-priority timer can starve
`ApplicationIdle`).

### 9.3 `ItemsSource` should be `IList<T>`, not `IEnumerable`

"If you have a choice between binding an `IList<T>` or an `IEnumerable` to an `ItemsControl`
object, choose the `IList<T>` object. Binding `IEnumerable` to an `ItemsControl` forces WPF to
create a wrapper `IList<T>` object, which means your performance is impacted by the unnecessary
overhead of a second object."
— <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-data-binding>

Current code binds concrete `List<T>`/arrays, so this is already satisfied. It becomes a
regression risk if a `LINQ` chain (`.Where().Select()`) is ever assigned directly to
`ItemsSource` — worth a one-line rule.

### 9.4 Cheap wins in the "other recommendations" set

- **Opacity on brushes, not elements:** "it is better to set the `Brush.Opacity` value rather
  than setting the element's `Opacity` property. Modifying an element's `Opacity` property can
  cause WPF to create a temporary surface." A temporary surface is also what disables ClearType
  (§1.7). Relevant to any row fade/hover effect.
- **Avoid `ScrollBarVisibility.Auto`:** "Avoid using the `ScrollBarVisibility.Auto` value for
  the `HorizontalScrollBarVisibility` and `VerticalScrollBarVisibility` properties… Instead, set
  `ScrollBarVisibility` to `Disabled`, `Hidden`, or `Visible`." The Global Search `Scroller`
  uses `VerticalScrollBarVisibility="Auto"` (`GlobalSearchWindow.xaml:95`) — a documented
  anti-pattern, though Microsoft's own example of acceptable use is "a `ListBox` of 30 items",
  which is roughly this list's size. Low priority; if it is changed, `Visible` (always reserved
  gutter) avoids the measure-invalidation that appears/disappearing scrollbars cause.
- **Deferred scrolling** for slow-thumb-drag cases: `ScrollViewer.IsDeferredScrollingEnabled`.
  Documented as "the content is updated only when the user releases the thumb" — worth having
  for very long result lists, harmless otherwise.
— all three from
<https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-other-recommendations>
and
<https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-controls>

### 9.5 Event-handler leaks in the row factory

"Not Removing Event Handlers on Objects may Keep Objects Alive — The delegate that an object
passes to its event is effectively a reference to that object."
— <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-object-behavior>

`BuildRow` attaches `MouseLeftButtonDown`, `MouseRightButtonDown`, `MouseEnter` (and more)
lambdas capturing `path`, `isFolder`, `flatIndex` per row
(`GlobalSearchWindow.xaml.cs:860+)`. Each closure allocates, and each handler keeps the row
alive until the row is dropped. Because the whole subtree is discarded on the next keystroke,
this is not a *leak* in the classic sense — but it is per-row allocation and registration work
that a shared handler plus a `Tag`/attached-property lookup would eliminate. Under a
virtualizing/`Recycling` list this becomes a **correctness** issue, not just a cost one: a
recycled container must not keep a stale closure pointing at the previous row. This is the main
reason recommendation #1 carries a "medium" risk.

### 9.6 Tooling: what to measure with

Documented and available on Windows without extra install: WPF's own Perforator and Visual
Profiler ("Use for analyzing rendering behavior" / "Use for profiling the use of WPF services,
such as layout and event handling"), plus `RenderCapability.Tier` to know whether you are on
the hardware or software pipeline at all.
— <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/graphics-rendering-tiers>
For GC/LOH specifically: ".NET CLR Memory" counters (`# Gen 2 Collections`,
`Large Object Heap size`) and, better, ETW via `PerfView /GCCollectOnly`
— <https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/large-object-heap>.

---

## Rejected / do not do

Each of these is either contradicted by a primary source or would regress freshness, latency,
or reliability for this specific app.

| Technique | Why rejected | Source |
|---|---|---|
| **Native AOT / `PublishAot`** | Trimming is required by AOT, and "almost no WPF apps are runnable after trimming, so trimming support for WPF is currently disabled in the .NET SDK". Also implies single-file, which this project has already proven crashes at startup. | <https://learn.microsoft.com/en-us/dotnet/core/deploying/trimming/incompatibilities>, <https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/> |
| **`PublishTrimmed` alone** | Same page: trimming analysis cannot preserve WPF's reflection-dependent code paths. | as above |
| **`PublishSingleFile`** | Implies the known incompatibilities and, per this project's own recorded evidence, crashes in `HwndSubclass` at startup. | <https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/> |
| **Server GC** | "resource-intensive"; collection threads at `THREAD_PRIORITY_HIGHEST`; per-CPU heaps. Wrong for a tray app; the default is already workstation. | <https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/workstation-server-gc> |
| **`SetProcessWorkingSetSize` / `EmptyWorkingSet` on a timer** | The working set is by definition "pages … available for an application to use without triggering a page fault". Emptying it guarantees page faults on the next keystroke — trading a cosmetic number for latency on the critical path. (Note: the *prohibition* itself is folk wisdom — **UNVERIFIED** as a Microsoft statement — but the documented mechanism is sufficient reason.) | <https://learn.microsoft.com/en-us/windows/win32/api/psapi/nf-psapi-emptyworkingset>, <https://learn.microsoft.com/en-us/windows/win32/api/memoryapi/nf-memoryapi-setprocessworkingsetsize> |
| **`GCHeapHardLimit` / `GCHeapHardLimitPercent`** | Exists for memory-constrained/container environments. On a desktop it buys nothing and risks forced aggressive collections or `OutOfMemoryException` at unpredictable moments. Use `System.GC.ConserveMemory` if a footprint ceiling is ever genuinely needed (documented trade-off: more frequent GCs, longer pauses). | <https://learn.microsoft.com/en-us/dotnet/core/runtime-config/garbage-collector> |
| **`GCSettings.LatencyMode = LowLatency` / `SustainedLowLatency` for typing** | `LowLatency` is workstation-only and "can be used only for short periods"; `SustainedLowLatency` "results in a larger managed heap size" and "higher fragmentation is possible". The mode is process-wide, so a per-keystroke flip can throw `OutOfMemoryException` on any thread. | <https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/latency> |
| **`GCSettings.LargeObjectHeapCompactionMode`** | Requests LOH compaction "during the next full blocking GC" — a blocking gen2 pause, the exact thing the app cannot afford, with no measured LOH pressure to relieve. | <https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/large-object-heap> |
| **`TieredCompilation=false` to "get optimised code sooner"** | With quick JIT off but tiered on, "only pre-compiled code participates in tiered compilation" — you pay a slow first keystroke for a marginal steady-state gain. The first keystroke after launch is the one users judge. | <https://learn.microsoft.com/en-us/dotnet/core/runtime-config/compilation> |
| **`SHGFI_ADDOVERLAYS` / `SHGFI_OVERLAYINDEX`** | Requires shell-extension participation for sync/status overlays; classic cause of slow icon paths. No published magnitude, and the app's stated goal is "the icon as in Explorer", which the type icon already delivers. | <https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shgetfileinfow> |
| **Relying on `SHGetFileInfo` internal caching** | No Microsoft page documents a `SHGetFileInfo` cache, its keying, or its TTL. **UNVERIFIED**. The app's own two-level cache is the correct architecture precisely because this is undocumented — and the existing `PathCache.Clear()`-on-full policy should become eviction, not a flush. | <https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shgetfileinfow> |
| **`IsWow64*` in the icon path** | `IsWow64Message` is about pointer-dependent data in messages crossing WOW64. SwiftLocate is x64-only and uses `Everything64.dll`; there is no 32-bit icon path to thunk. | <https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-iswow64message> |
| **Passing `EnumerationOptions` with default `AttributesToSkip`** | The documented default is `Hidden \| System`. That would silently drop System-only files, directly contradicting the project's stated rule that "An item that is only System stays listed". If `EnumerationOptions` is adopted, `AttributesToSkip` must be set to `Hidden` explicitly. | <https://learn.microsoft.com/en-us/dotnet/api/system.io.enumerationoptions.attributestoskip> |
| **`FileSystemWatcher` as the freshness mechanism** | Cannot be trusted for correctness: buffer overflow means "the component to lose track of changes in the directory, and it will only provide blanket notification", and "Common file system operations might raise more than one event". It is also a persistent kernel handle + thread, against "near-zero idle CPU". Use it only as a repaint accelerator, if at all. | <https://learn.microsoft.com/en-us/dotnet/api/system.io.filesystemwatcher> |
| **`SystemEvents.CreateTimer` for housekeeping** | Puts a tick on the shared system-events thread, which the docs warn is shared with other applications' event delivery ("Do not perform time-consuming processing on the thread that raises a system event handler"). | <https://learn.microsoft.com/en-us/dotnet/api/microsoft.win32.systemevents> |
| **`DispatcherTimer` at `Render` or `Normal` priority for icon batching** | `Render` (7) and `Normal` (9) are **above** `Input` (5), so such a timer would preempt typing. The existing `Background` (4) choice is correct and must not be "modernised". | <https://learn.microsoft.com/en-us/dotnet/api/system.windows.threading.dispatcherpriority> |
| **Blanket 150 ms debounce** | Debounce exists (in fzf, the canonical example) to "reduce the number of intermediate Ripgrep processes" — a cost this app does not have, by hard requirement. The delay alone exceeds the entire ~100 ms perceptual budget. | <https://github.com/junegunn/fzf/blob/master/ADVANCED.md>, <https://www.nngroup.com/articles/response-times-3-important-limits/> |
| **`GetAsyncKeyState` inside the low-level hook** | Documented as unusable there: "the callback function is called before the asynchronous state of the key is updated. Consequently, the asynchronous state of the key cannot be determined by calling `GetAsyncKeyState` from within the callback function." | <https://learn.microsoft.com/en-us/windows/win32/winmsg/lowlevelkeyboardproc> |
| **Replacing `WH_KEYBOARD_LL` with Raw Input for the whole app** | Raw Input is asynchronous observation and cannot swallow keys; SwiftLocate swallows keys during a session. Microsoft's "prefer raw input" advice is for *non-swallowing* listeners. A hybrid (raw input for observation, hook only while swallowing) is defensible; a wholesale swap is not. | <https://learn.microsoft.com/en-us/windows/win32/winmsg/lowlevelkeyboardproc>, <https://learn.microsoft.com/en-us/windows/win32/inputdev/about-raw-input> |
| **Permanently attaching `CompositionTarget.Rendering` for latency instrumentation** | "The `CompositionTarget.Rendering` event causes WPF to continuously animate. If you use this event, detach it at every opportunity." | <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-other-recommendations> |
| **Converting `SearchResultViewModel` CLR properties to `DependencyProperty`s "for binding speed"** | The published delta is 115 ms → 90 ms per **1000** elements, i.e. sub-millisecond at ~40 rows. The 8× larger binding effect is `ItemsSource` reassignment (1656 ms → 20 ms), which is where effort belongs. | <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/optimizing-performance-data-binding> |
| **Designing against Everything's Index Journal** | "Requires Everything 1.5" and is not part of the documented SDK surface. It cannot be a dependency of a shipped feature. | <https://www.voidtools.com/support/everything/index_journal/>, <https://www.voidtools.com/support/everything/sdk/> |

---

## Open questions to measure

Ordered so that each answer changes a decision. None of these can be settled from documentation;
all are cheap to instrument and expensive to guess.

1. **Where does the 100 ms actually go?** Instrument
   `hook → queryIssued → resultsApplied → layoutDone → firstFrameRendered` per surface and
   report p50/p95/max. Decide §8.1 (debounce) and §1 (rebuild) on this number, not on the
   arguments above. *Currently unmeasured.*
2. **What fraction of a Global Search keystroke is visual-tree construction vs ranking?**
   **Answered 2026-11-16:** construction ≈ **19 ms** at 43 rows / 27 ms at 80, ranking over
   50,000 rows ≈ **14 ms**. Construction is the larger half but both are small; neither justifies
   a rewrite (§8.6 item 11).
   Time `SectionsHost.Children.Clear()`+build (which is ~a dozen elements × N rows) against
   `SearchResultRanker.Shape` separately. If construction dominates, do §1; if ranking
   dominates, data-virtualise the *ranker* (§1.6) instead. *Currently conflated inside one
   method.*
3. **How much does `AppTheme` really cost per render?** The call count is now known statically:
   **17 per row** in `BuildRow` (124 in `GlobalSearchWindow.xaml.cs` overall), so ~17 × N rows
   per keystroke. What is *not* known is the per-call cost, and whether any key is **missing**
   — which would make `TryFindResource` walk into system resources (§2.1) instead of returning
   from the app dictionary. Instrument a per-key hit/miss counter first (cheap, and it settles
   the "silent fallback" risk), then time the render before/after a cached-token build. *No
   published magnitude; must be measured.*
4. **Does removing the 150 ms debounce make the median keystroke slower?** **Answered 2026-11-16:** no - a screen render is 19-27 ms and the name band is async 60-130 ms, against 150 ms of pure waiting. The debounce is gone (8.1).
5. **Is the Everything SDK's search state snapshotted per query?** **Attempted 2026-11-16 - no reply ever arrived** (Query(FALSE)=TRUE, error 0, no WM_COPYDATA to a message-only or hidden top-level window), so the reply-ID design stays unproven and the gate stays (8.2). Original: Prototype two overlapping
   `Everything_Query(FALSE)` calls with distinct `SetReplyID`s and *different* search strings;
   verify each reply corresponds to its own query. Only if yes can the `SemaphoreSlim _gate`
   be removed (§8.2). This is the largest single tail-latency item and the least documented.
6. **What does `EVERYTHING_REQUEST_ATTRIBUTES` cost, and does it change the IPC protocol
   variant?** The SDK documents a v2→v1 fallback when non-default flags are used
   (<https://www.voidtools.com/support/everything/sdk/everything_setrequestflags/>). Measure
   query time and result-completeness before/after, and confirm the win (removing the
   `File.GetAttributes` fallback in `DirectFolderListing.IsHiddenResult`) is real.
7. **How much GC pressure does the hook create today?** Already partly answered: `KeyboardEvent`
   is a `sealed record` (`KeyboardHookService.cs:133`), so every key-down allocates inside the
   callback. Measure the allocation rate (`.NET CLR Memory` → "Allocated Bytes/sec", or a
   PerfView allocation tick) while typing, and confirm the gen0 collection rate. Then make it a
   `readonly record struct` and confirm the rate drops to zero for the hook path. What remains
   uncertain is whether those gen0s ever land *during* a hook callback on a slow machine — which
   is the only case where it becomes a dropped-hook risk rather than a nuisance.
8. **Does `RenderOptions.ClearTypeHint` do anything on the transparent Global Search window?**
   Compare a screenshot of a glyph edge with the hint on/off against an opaque window. Per the
   docs the hint "does not force ClearType rendering" and needs "an opaque background behind the
   text" — the current window may be paying a property set for nothing (§1.7).
9. **What is the real page-fault cost of the working-set trim?** For anyone who insists on
   `EmptyWorkingSet` (§5.6): measure process private page faults across one keystroke with and
   without, plus keystroke-to-paint p95. This converts an argument into a number.
10. **Does `PublishReadyToRun` move first-keystroke latency on the target machine?** The docs
    say R2R helps "the first use of any code"; whether a mid-sized WPF app benefits is
    application-specific. Measure cold start and first-keystroke p50 with R2R on/off, and the
    published-size delta (expected 2-3×).
11. **Does `TieredCompilationQuickJitForLoops=true` help or hurt?** The hot paths here are
    short-lived-but-loopy. Measure p95 keystroke-to-paint for the first 20 keystrokes after
    launch with it on vs off — that is the window where tier-0 code dominates.
12. **Is a disconnected UNC folder reachable in practice for this user base?** If yes, the
    enumeration needs a bounded-time path-kind probe (§4.5). If no, that work is speculative and
    should be skipped. This is a product question the documentation cannot answer.
13. **Does the `Background`-priority `IconReveal` timer starve `ApplicationIdle`?** Verify that
    `SystemFileIcons.Warmup` actually runs on machines with continuous shell message traffic
    (§6.2). If it does not, the warmup has been silently not happening and first-render still
    pays cold shell calls.
14. **What is the actual p95 of `SHGetFileInfo` on this machine?** Neither Microsoft nor
    voidtools publishes a figure. Measure per-call time for the warmup extension set, and for a
    `.lnk`/`.exe` per-file extraction, to decide whether the background-thread move (§3.4) is
    urgent or merely correct.
