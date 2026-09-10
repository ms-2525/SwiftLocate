namespace ExplorerTypeSearch.Services;

/// <summary>
/// What ENTER does with the selected result. Ordered by contract priority.
/// </summary>
public enum ActivationAction
{
    /// <summary>Folder: navigate the existing session window (TDD §13).</summary>
    NavigateInExistingWindow,
    /// <summary>Open immediately via ShellExecute (owner decision 2026-09-09).</summary>
    OpenWithShell,
    /// <summary>Last resort only: reveal via explorer.exe /select.</summary>
    RevealWithSelect,
}

/// <summary>
/// Pure activation policy. Pins the ENTER-001 contract so the
/// /select-first regression cannot silently return:
/// ENTER opens immediately; /select is strictly the last resort.
/// Execution lives in <see cref="ExplorerSelectionService"/> + AppController.
/// </summary>
public static class ActivationPolicy
{
    /// <summary>
    /// Primary action. Folders bound to a live session window navigate in
    /// place; everything else opens via the shell immediately.
    /// </summary>
    public static ActivationAction Primary(bool isFolder, bool haveSessionWindow) =>
        isFolder && haveSessionWindow
            ? ActivationAction.NavigateInExistingWindow
            : ActivationAction.OpenWithShell;

    /// <summary>
    /// Fallback when the primary action throws. Always reveal-with-select:
    /// something predictable must happen rather than nothing.
    /// </summary>
    public static ActivationAction Fallback() => ActivationAction.RevealWithSelect;
}
