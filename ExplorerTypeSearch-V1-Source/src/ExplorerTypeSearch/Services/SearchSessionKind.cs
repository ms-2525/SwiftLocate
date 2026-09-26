namespace ExplorerTypeSearch.Services;

/// <summary>
/// Where a search was started. Explorer keeps today's behaviour.
/// A file picker searches the dialog's own folder and never opens a file.
/// </summary>
public enum SearchSessionKind
{
    Explorer = 0,
    FilePicker = 1,
}
