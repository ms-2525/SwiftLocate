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
    private int _hookId;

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

        _hookId = hookId;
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
    /// Removes the hook but keeps the callback, so <see cref="Restart"/>
    /// can put the same listener back. Used while no file window is in
    /// front. A no-op before <see cref="Install"/> and when the hook is
    /// already down (including when Windows already dropped it).
    /// </summary>
    public void Pause()
    {
        if (_hook == IntPtr.Zero)
            return;
        try { Native.UnhookWindowsHookEx(_hook); } catch { }
        _hook = IntPtr.Zero;
    }

    /// <summary>
    /// Re-installs this hook on the SAME hook id and callback. Windows
    /// silently removes a low-level hook whose callback misses
    /// <c>LowLevelHooksTimeout</c> (sleep/hibernate resume, a long UI stall,
    /// a locked desktop) and the old handle stays non-zero — so
    /// <see cref="IsInstalled"/> cannot see the loss, and typing simply stops
    /// until the process restarts. The listener calls this on its own thread
    /// after sleep, after a dropped hook, and on a short timer while a file
    /// window is in front. A no-op before <see cref="Install"/>; throws
    /// <see cref="System.ComponentModel.Win32Exception"/> when the system
    /// refuses the new hook (the caller logs and keeps running — the next
    /// tick retries).
    /// </summary>
    public void Restart()
    {
        if (_proc is null) return;
        if (_hook != IntPtr.Zero)
        {
            // FALSE here means Windows already dropped it: exactly the state
            // this method exists to repair. Never throw for that.
            try { Native.UnhookWindowsHookEx(_hook); } catch { }
            _hook = IntPtr.Zero;
        }
        Install(_hookId, _proc);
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
