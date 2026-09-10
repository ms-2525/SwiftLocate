using System.Runtime.InteropServices;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Shared install/uninstall core for the process-wide low-level input hooks
/// (WH_KEYBOARD_LL, WH_MOUSE_LL): owns the hook handle, the rooted callback
/// delegate, and the user32/kernel32 imports. Each concrete hook keeps ONLY
/// its event parsing + dispatch gate + callback. The foreground watcher
/// deliberately does NOT derive (SetWinEventHook: different install call and
/// callback contract — forcing it under this base would be a false
/// abstraction, not consolidation).
/// </summary>
public abstract class GlobalHook : IDisposable
{
    private IntPtr _hook;
    private HookProc? _proc;

    /// <summary>Low-level hook callback contract (shared by keyboard + mouse).</summary>
    protected delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    /// <summary>True after a successful <see cref="Install"/>.</summary>
    protected bool IsInstalled => _hook != IntPtr.Zero;

    /// <summary>
    /// Installs the hook (idempotent — a second call is a no-op). Throws a
    /// <see cref="System.ComponentModel.Win32Exception"/> when the system
    /// refuses the hook, so a dead hook can never run silent (fail fast).
    /// </summary>
    protected void Install(int hookId, HookProc callback)
    {
        if (_hook != IntPtr.Zero) return;

        _proc = callback ?? throw new ArgumentNullException(nameof(callback));
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        using var module = process.MainModule!;
        _hook = Native.SetWindowsHookEx(
            hookId,
            _proc,
            Native.GetModuleHandle(module.ModuleName),
            0);

        if (_hook == IntPtr.Zero)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    /// <summary>
    /// Chains to the next hook in the input chain (pass-through). The
    /// callback must always reach this except for swallowed keys.
    /// </summary>
    protected IntPtr Chain(int nCode, IntPtr wParam, IntPtr lParam) =>
        Native.CallNextHookEx(_hook, nCode, wParam, lParam);

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (_hook != IntPtr.Zero)
        {
            Native.UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
        _proc = null;
    }

    private static class Native
    {
        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint threadId);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr GetModuleHandle(string? lpModuleName);
    }
}
