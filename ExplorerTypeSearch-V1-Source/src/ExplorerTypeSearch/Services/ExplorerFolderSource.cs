using System.Runtime.InteropServices;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Reads the folders open in Explorer right now (the panel's Open section).
/// Only what Explorer reports: one row per <c>Shell.Windows</c> entry from
/// its <c>LocationURL</c> (via <see
/// cref="ExplorerContextService.FileUrlToPath"/> — the one conversion owner),
/// existence-gated, distinct, in enumeration order. Windows 11 tabs sharing
/// a frame enumerate as Explorer reports them (first tab per window is the
/// known reality) — never guessed, never rewritten here. Off the UI thread
/// (COM needs STA, so the async hop owns a short-lived STA thread with a
/// bounded wait); fail-soft everywhere (empty list, never throws).
/// </summary>
public static class ExplorerFolderSource
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Live read. Blocking; requires STA (COM). Empty on any failure.
    /// Never throws. Call <see cref="ReadLiveAsync"/> from the UI thread.
    /// </summary>
    public static IReadOnlyList<string> ReadLive()
    {
        var folders = new List<string>();
        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType is null)
                return folders;

            dynamic shell = Activator.CreateInstance(shellType)!;
            try
            {
                dynamic windows = shell.Windows();
                try
                {
                    int count = 0;
                    try { count = Convert.ToInt32(windows.Count); }
                    catch { return folders; }
                    for (int i = 0; i < count; i++)
                    {
                        dynamic window = null!;
                        try
                        {
                            window = windows.Item(i);
                            string url = Convert.ToString(window.LocationURL) ?? string.Empty;
                            string path = ExplorerContextService.FileUrlToPath(url);
                            if (path.Length != 0
                                && System.IO.Directory.Exists(path)
                                && !folders.Contains(path, StringComparer.OrdinalIgnoreCase))
                            {
                                folders.Add(path);
                            }
                        }
                        catch { }
                        finally
                        {
                            if (window is not null)
                            {
                                try { Marshal.FinalReleaseComObject(window); } catch { }
                            }
                        }
                    }
                }
                finally
                {
                    try { Marshal.FinalReleaseComObject(windows); } catch { }
                }
            }
            finally
            {
                try { Marshal.FinalReleaseComObject(shell); } catch { }
            }
        }
        catch { }
        return folders;
    }

    /// <summary>
    /// Live read off the calling thread: <see cref="ReadLive"/> runs on a
    /// short-lived STA thread joined with a bounded wait (default 3s). Past
    /// the wait the list is empty (a wedged COM server must never stall the
    /// panel). Never throws.
    /// </summary>
    public static Task<IReadOnlyList<string>> ReadLiveAsync(TimeSpan? timeout = null)
    {
        TimeSpan wait = timeout ?? DefaultTimeout;
        return Task.Run(() =>
        {
            IReadOnlyList<string> result = Array.Empty<string>();
            try
            {
                var thread = new Thread(() =>
                {
                    try { result = ReadLive(); }
                    catch { result = Array.Empty<string>(); }
                });
                thread.SetApartmentState(ApartmentState.STA);
                thread.IsBackground = true;
                thread.Start();
                if (!thread.Join(wait))
                    result = Array.Empty<string>();
            }
            catch
            {
                result = Array.Empty<string>();
            }
            return result;
        });
    }
}
