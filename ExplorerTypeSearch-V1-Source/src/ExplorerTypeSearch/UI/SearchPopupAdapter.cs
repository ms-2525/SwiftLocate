using System.Windows.Threading;
using ExplorerTypeSearch.Services;

namespace ExplorerTypeSearch.UI;

/// <summary>
/// Production <see cref="ISearchPopup"/>: thin pass-through to the real WPF
/// popup. Zero logic — every call forwards verbatim so E2E behavior is
/// identical to the pre-seam code that called the popup directly.
/// </summary>
public sealed class SearchPopupAdapter : ISearchPopup
{
    private readonly SearchPopup _popup;

    public SearchPopupAdapter(SearchPopup popup)
    {
        _popup = popup ?? throw new ArgumentNullException(nameof(popup));
    }

    public bool IsVisible => _popup.IsSessionVisible;
    public void ShowFor(IntPtr explorerHwnd, string folder, long hookTimestamp = 0, long sessionId = 0) =>
        _popup.ShowFor(explorerHwnd, folder, hookTimestamp, sessionId);
    public void ShowForFilePicker(IntPtr dialogHwnd, string folder, long hookTimestamp = 0, long sessionId = 0) =>
        _popup.ShowForFilePicker(dialogHwnd, folder, hookTimestamp, sessionId);
    public void SetQuery(string query) => _popup.SetQuery(query);
    public void SetQueryCaret(int caret, int selectionStart, int selectionLength) =>
        _popup.SetQueryCaret(caret, selectionStart, selectionLength);
    public void ShowEmptyQuery() => _popup.ShowEmptyQuery();
    public void ShowEngineUnavailable() => _popup.ShowEngineUnavailable();
    public void SetEverythingStatus(EverythingHostStatus status) => _popup.SetEverythingStatus(status);
    public void SetQuerySelection(bool selected) => _popup.SetQuerySelection(selected);
    public void SetSearching(bool searching) => _popup.SetSearching(searching);
    public void SetResults(IReadOnlyList<SearchResult> results, string query, bool truncated = false) =>
        _popup.SetResults(results, query, truncated);
    public void SetError(string message) => _popup.SetError(message);
    public void Hide() => _popup.Hide();
    public void MoveSelection(int delta) => _popup.MoveSelection(delta);
    public void SelectFirst() => _popup.SelectFirst();
    public void SelectLast() => _popup.SelectLast();
    public void ActivateSelected() => _popup.ActivateSelected();
    public SearchResult? SelectedResult => _popup.SelectedResult;
    public bool ContainsScreenPoint(int x, int y) => _popup.ContainsPhysicalPoint(x, y);
}
