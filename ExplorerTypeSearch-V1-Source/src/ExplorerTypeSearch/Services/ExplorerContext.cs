using System.Windows.Automation;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Explicit classification of the active keyboard context.
/// Only <see cref="FileList"/> is eligible for type-search interception.
/// Every other state — including <see cref="Unknown"/> — must fail closed
/// (keystroke passes through untouched, no popup).
/// </summary>
public enum ExplorerContextKind
{
    /// <summary>Explorer file-list item area (list container, item, or group).</summary>
    FileList,
    /// <summary>Explorer address bar (Alt+D).</summary>
    AddressBar,
    /// <summary>Explorer native search box.</summary>
    SearchBox,
    /// <summary>In-place rename field inside the file list.</summary>
    Rename,
    /// <summary>Top-level dialog window (#32770), e.g. Properties.</summary>
    Dialog,
    /// <summary>Explorer navigation pane (SysTreeView32).</summary>
    NavigationPane,
    /// <summary>Foreground window belongs to another application.</summary>
    NonExplorer,
    /// <summary>Context could not be confidently resolved. Always fail closed.</summary>
    Unknown,
}

/// <summary>
/// One UIA node: the focused element or a single ancestor.
/// Plain data — fully unit-testable without UIA/COM.
/// </summary>
public sealed record FocusNode(
    string ControlType,
    string ClassName,
    string AutomationId,
    string Name);

/// <summary>
/// Point-in-time snapshot of keyboard focus. Plain data; the classifier
/// (<see cref="ExplorerContextClassifier"/>) is a pure function over this.
/// </summary>
public sealed record ExplorerFocusSnapshot(
    /// <summary>Top-level (GA_ROOT-resolved) foreground window class, "" when none.</summary>
    string ForegroundRootClass,
    /// <summary>Raw foreground window class (may be a Win11 DirectUIHWND child).</summary>
    string ForegroundClass,
    /// <summary>Focused UIA element; null when unresolvable.</summary>
    FocusNode? Focused,
    /// <summary>Ancestors L1..Ln from the focused element upward.</summary>
    IReadOnlyList<FocusNode> Ancestors,
    /// <summary>
    /// True when the HWND that really owns keyboard focus
    /// (<c>GetGUIThreadInfo(hwndFocus)</c>) is the shell file list. UIA's
    /// <c>FocusedElement</c> names WHICH element, but on Win11 it can keep
    /// reporting a XAML-island text control after real focus left it — this
    /// is the non-stale cross-check (see <see cref="ExplorerContextClassifier"/>).
    /// False when unreadable or anything else: the classifier then keeps its
    /// UIA verdict (fail closed).
    /// </summary>
    bool RealFocusIsFileList = false);

/// <summary>
/// Cheap session-continuity identity: the (window, title, focused-control)
/// triple captured at session start. The per-keystroke fast path re-captures
/// it with O(1) user32 reads + ONE UIA property (no ancestor walk, no Shell
/// COM) and skips full classification when it still matches. Title catches
/// same-window folder navigation (Alt+Up, breadcrumbs, mouse double-click
/// into a subfolder); focused-class catches focus moves that keep the HWND
/// (address bar, search box, rename field, dialogs). Pure value —
/// fully unit-testable. Fail direction is always "no match → slow path".
/// </summary>
public readonly record struct SessionWindowBinding(IntPtr Hwnd, string Title, string FocusClass)
{
    /// <summary>
    /// True only on a full, confident triple match. Empty title/focus never
    /// match (a failed capture must force the slow verified path, and two
    /// consecutive failed captures must not match each other).
    /// </summary>
    public bool Matches(SessionWindowBinding other) =>
        Hwnd != IntPtr.Zero && other.Hwnd == Hwnd &&
        Title.Length != 0 && string.Equals(other.Title, Title, StringComparison.Ordinal) &&
        FocusClass.Length != 0 && string.Equals(other.FocusClass, FocusClass, StringComparison.Ordinal);
}

/// <summary>
/// Pure classifier over <see cref="ExplorerFocusSnapshot"/>.
/// Precedence is load-bearing and pinned by unit tests:
/// Dialog &gt; desktop-Unknown &gt; NonExplorer &gt; Rename &gt; AddressBar &gt;
/// SearchBox &gt; NavigationPane &gt; FileList &gt; Unknown.
/// Rename precedes FileList because the rename element lives INSIDE the
/// items-view ancestry; an Edit inside the items view is rename, not a list.
/// </summary>
public static class ExplorerContextClassifier
{
    // Evidence: live probes on Win11 26200 (see report). All comparisons
    // ordinal; class/automation-id strings are stable framework identifiers,
    // Name matches are last-resort fallbacks only.
    private const string Cabinet = "CabinetWClass";
    private const string Explore = "ExploreWClass";
    private const string DialogClass = "#32770";

    private const string ItemsViewClass = "UIItemsView";
    private const string ShellViewClass = "DUIListView";
    private const string ShellViewAid = "listview";
    private const string RenameClass = "UIRenameTextElement";
    private const string NavTreeClass = "SysTreeView32";
    private const string NavTreeAid = "100";
    private const string NavHostClass = "ProperTreeHost";
    private const string AddressBoxAid = "PART_AutoSuggestBox";
    private const string SearchBoxAid = "FileExplorerSearchBox";
    private const string HeaderClass = "UIViewHeader";
    private const string ColumnHeaderClass = "UIColumnHeader";

    // --- Stale-UIA rescue (live 2026-11-14) ---
    // Win11's address bar and search box are XAML islands
    // (InputSiteWindowClass under Microsoft.UI.Content.DesktopChildSiteBridge).
    // UIA's FocusedElement can keep naming the island's edit AFTER real
    // keyboard focus has moved back to the file list, so a keystroke that
    // Explorer's own type-ahead demonstrably consumed was still classified
    // AddressBar and every press failed closed (popup never showed until a
    // restart). The evidence itself lives in ExplorerContextService (it reads
    // Win32); the classifier only consumes the boolean.

    /// <summary>
    /// True for top-level Explorer windows (dialog folder-follow reuses the
    /// same identifiers as classification — one owner, no string fork).
    /// </summary>
    public static bool IsExplorerRootClass(string rootClass) =>
        Cabinet.Equals(rootClass, StringComparison.OrdinalIgnoreCase)
        || Explore.Equals(rootClass, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True for top-level dialog windows (<c>#32770</c> — file pickers,
    /// Properties, and friends; the navigator fails closed on non-file ones).
    /// </summary>
    public static bool IsDialogRootClass(string rootClass) =>
        DialogClass.Equals(rootClass, StringComparison.OrdinalIgnoreCase);

    public static ExplorerContextKind Classify(ExplorerFocusSnapshot snapshot)
    {
        if (snapshot is null)
            return ExplorerContextKind.Unknown;

        string root = snapshot.ForegroundRootClass ?? string.Empty;
        if (root.Length == 0)
            return ExplorerContextKind.Unknown;

        // A dialog owns the keyboard even when Explorer sits behind it.
        if (root.Equals(DialogClass, StringComparison.OrdinalIgnoreCase))
            return ExplorerContextKind.Dialog;

        bool isExplorer = root.Equals(Cabinet, StringComparison.OrdinalIgnoreCase)
            || root.Equals(Explore, StringComparison.OrdinalIgnoreCase);
        if (!isExplorer)
        {
            // The desktop shell view looks list-like but is not an Explorer
            // file list we can confidently own: fail closed as Unknown.
            if (root.Equals("Progman", StringComparison.OrdinalIgnoreCase)
                || root.Equals("WorkerW", StringComparison.OrdinalIgnoreCase))
                return ExplorerContextKind.Unknown;

            return ExplorerContextKind.NonExplorer;
        }

        var focused = snapshot.Focused;
        var ancestors = snapshot.Ancestors ?? Array.Empty<FocusNode>();
        if (focused is null)
            return ExplorerContextKind.Unknown;

        // --- Rename: the rename element sits inside the items view, so this
        // must precede the FileList ancestry check. ---
        if (focused.ClassName.Equals(RenameClass, StringComparison.Ordinal))
            return ExplorerContextKind.Rename;

        bool underItemsView = IsItemsViewContainer(focused)
            || (ChainContains(ancestors, ItemsViewClass)
                && ChainContains(ancestors, ShellViewClass, ShellViewAid));

        // --- Text entry: address bar / search box / unknown edit. ---
        if (IsEdit(focused))
        {
            string parentAid = ancestors.Count > 0 ? ancestors[0].AutomationId ?? string.Empty : string.Empty;
            if (parentAid.Equals(AddressBoxAid, StringComparison.Ordinal)
                || focused.Name.Equals("Address Bar", StringComparison.Ordinal))
                return RescuedFromStaleTextEntry(snapshot, ExplorerContextKind.AddressBar);

            if (parentAid.Equals(SearchBoxAid, StringComparison.Ordinal)
                || focused.Name.StartsWith("Search ", StringComparison.Ordinal))
                return RescuedFromStaleTextEntry(snapshot, ExplorerContextKind.SearchBox);

            // An edit surface inside the items view is the rename field
            // (older builds expose it as Edit rather than UIRenameTextElement).
            if (underItemsView)
                return ExplorerContextKind.Rename;

            return ExplorerContextKind.Unknown;
        }

        // --- Navigation pane. ---
        if (focused.ClassName.Equals(NavTreeClass, StringComparison.Ordinal)
            || ChainContains(ancestors, NavTreeClass, NavTreeAid)
            || ChainContainsClass(ancestors, NavHostClass))
            return ExplorerContextKind.NavigationPane;

        // --- File list: eligible item-area nodes under the shell items view.
        // Column/header nodes are deliberately NOT eligible (fail closed).
        if (underItemsView)
        {
            if (focused.ClassName.Equals(HeaderClass, StringComparison.Ordinal)
                || focused.ClassName.Equals(ColumnHeaderClass, StringComparison.Ordinal)
                || IsHeaderType(focused.ControlType))
                return ExplorerContextKind.Unknown;

            if (IsFileListNode(focused))
                return ExplorerContextKind.FileList;

            return ExplorerContextKind.Unknown;
        }

        return ExplorerContextKind.Unknown;
    }

    private static bool IsEdit(FocusNode node) =>
        node.ControlType.Equals(ControlType.Edit.ProgrammaticName, StringComparison.Ordinal);

    /// <summary>
    /// Rescues a text-entry verdict when UIA is stale: Win11 keeps reporting
    /// the address-bar / search-box edit after real keyboard focus has already
    /// returned to the file list, which made every keystroke fail closed and
    /// the popup never appear until a restart (live 2026-11-14).
    /// <para/>
    /// One-way only, deliberately: the caller has already decided the focus
    /// IS a text entry, so the sole question is whether real focus contradicts
    /// it. Returns <paramref name="textEntry"/> unless real focus is provably
    /// the file list. Unreadable real focus keeps the text-entry verdict (fail
    /// closed), never a false FileList.
    /// </summary>
    private static ExplorerContextKind RescuedFromStaleTextEntry(
        ExplorerFocusSnapshot snapshot, ExplorerContextKind textEntry) =>
        snapshot.RealFocusIsFileList
            ? ExplorerContextKind.FileList
            : textEntry;

    // Focus directly on the list container (no item): still the item area.
    private static bool IsItemsViewContainer(FocusNode node) =>
        node.ControlType.Equals(ControlType.List.ProgrammaticName, StringComparison.Ordinal)
        && node.ClassName.Equals(ItemsViewClass, StringComparison.Ordinal);

    private static bool IsHeaderType(string controlType) =>
        controlType.Equals(ControlType.Header.ProgrammaticName, StringComparison.Ordinal)
        || controlType.Equals(ControlType.HeaderItem.ProgrammaticName, StringComparison.Ordinal);

    // Eligible set is exactly what live probes observe in the item area:
    // the list container, items, and group headers. Nothing else.
    private static bool IsFileListNode(FocusNode node) =>
        node.ControlType.Equals(ControlType.List.ProgrammaticName, StringComparison.Ordinal)
        || node.ControlType.Equals(ControlType.ListItem.ProgrammaticName, StringComparison.Ordinal)
        || node.ControlType.Equals(ControlType.Group.ProgrammaticName, StringComparison.Ordinal);

    private static bool ChainContains(IReadOnlyList<FocusNode> chain, string className) =>
        chain.Any(n => className.Equals(n.ClassName, StringComparison.Ordinal));

    private static bool ChainContains(IReadOnlyList<FocusNode> chain, string className, string automationId) =>
        chain.Any(n => className.Equals(n.ClassName, StringComparison.Ordinal)
            && automationId.Equals(n.AutomationId, StringComparison.Ordinal));

    private static bool ChainContainsClass(IReadOnlyList<FocusNode> chain, string className) =>
        ChainContains(chain, className);
}
