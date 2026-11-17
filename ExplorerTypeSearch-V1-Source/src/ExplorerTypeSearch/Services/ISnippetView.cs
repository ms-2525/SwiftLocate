namespace ExplorerTypeSearch.Services;

/// <summary>
/// Everything the Snippets page draws. The controller owns the list, the
/// editor state, and every message; the view renders and dispatches intents.
/// <see cref="AliasOwner"/> answers "is this lower-case word already a folder
/// alias?" and <see cref="ListOwner"/> answers the same for a list alias, so
/// the page's live hint can dim Add for a reserved word exactly like
/// the store refuses it. Null means that alias feature is not wired.
/// </summary>
public sealed record SnippetPageState(
    bool Enabled,
    IReadOnlyList<SnippetItem> Items,
    string? EditingTrigger,
    string? Error,
    string? Warning,
    bool AddFormOpen,
    Func<string, bool>? AliasOwner = null,
    Func<string, bool>? ListOwner = null);

/// <summary>
/// Snippets-page seam. Production is <c>UI.SnippetWindow</c>; tests substitute
/// a recording fake so add/edit/remove/sort/pause policy stays deterministic
/// without a live window. Coordinates are physical pixels.
/// </summary>
public interface ISnippetView
{
    /// <summary>True while the Snippets window is on screen.</summary>
    bool IsVisible { get; }

    /// <summary>Shows the window filled to this physical rect, then focuses the trigger box.</summary>
    void ShowAt(double left, double top, double width, double height, double monitorScale);

    /// <summary>Hides the window; the next open reuses it.</summary>
    void Hide();

    /// <summary>Renders the whole page. Must run on the UI thread. Never throws.</summary>
    void Render(SnippetPageState state);

    /// <summary>Puts text into the add/edit boxes (a successful save clears them).</summary>
    void SetDraft(string trigger, string text);

    /// <summary>Puts keyboard focus on the trigger box (window already shown).</summary>
    void FocusTrigger();

    /// <summary>Raised by the toolbar's + Add snippet button.</summary>
    event EventHandler? AddRequested;

    /// <summary>Raised by Add/Save (or Enter in the trigger box) with both box values.</summary>
    event Action<string, string>? Submitted;

    /// <summary>Raised by Cancel while editing.</summary>
    event EventHandler? EditCancelled;

    /// <summary>Raised by a click on a row's text; carries the row's trigger.</summary>
    event Action<string>? EditRequested;

    /// <summary>Raised by a row's ×.</summary>
    event Action<string>? RemoveRequested;

    /// <summary>Raised by a row's ▲.</summary>
    event Action<string>? MoveUpRequested;

    /// <summary>Raised by a row's ▼.</summary>
    event Action<string>? MoveDownRequested;

    /// <summary>Raised by a row's PAUSE / ON chip.</summary>
    event Action<string>? ToggleRequested;

    /// <summary>Raised by the header master switch with the wanted state.</summary>
    event Action<bool>? EnabledChanged;

    /// <summary>Raised by Esc or the close ×.</summary>
    event EventHandler? DismissRequested;
}
