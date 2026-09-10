using System.Runtime.InteropServices;

namespace ExplorerTypeSearch.Services;

/// <summary>Which mouse button went down (low-level hook observation only).</summary>
public enum MouseButton
{
    Left,
    Right,
    Middle,
    X,
}

/// <summary>
/// One observed button-down: physical-pixel cursor position plus button.
/// </summary>
public sealed record MouseClickEvent(int X, int Y, MouseButton Button);

/// <summary>
/// Process-wide low-level mouse observer (WH_MOUSE_LL — same no-injection
/// family as <see cref="KeyboardHookService"/>: our own process receives the
/// events, nothing is injected into other processes). OBSERVES ONLY: unlike
/// the keyboard hook it can never swallow — every event flows to
/// CallNextHookEx unconditionally, so clicks always reach their target.
/// <para/>
/// The callback captures only the cursor position + button from the
/// MSLLHOOKSTRUCT (two O(1) reads — the point already arrives in physical
/// pixels, no GetCursorPos needed) and hands them to the non-blocking
/// dispatch target; classification, popup hit-testing and dismissal all
/// happen on the dispatcher. No COM, WPF, disk I/O, logging, waits, or
/// sleeps here. Button-UP, moves and wheel events are ignored at the
/// callback (wheel scrolling must never dismiss a session).
/// </summary>
public sealed class MouseHookService : GlobalHook
{
    private const int WH_MOUSE_LL = 14;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_RBUTTONDOWN = 0x0204;
    private const int WM_MBUTTONDOWN = 0x0207;
    private const int WM_XBUTTONDOWN = 0x020B;
    // MSLLHOOKSTRUCT layout: pt.x(0) pt.y(4) mouseData(8) flags(12) time(16) extra(20).
    private const int PointXOffset = 0;
    private const int PointYOffset = 4;

    private Action<MouseClickEvent>? _dispatch;
    private Func<bool>? _isActive;

    /// <summary>
    /// Installs the hook. <paramref name="dispatch"/> receives button-down
    /// events and MUST be non-blocking (enqueue only, e.g.
    /// Dispatcher.BeginInvoke). <paramref name="isActive"/> is a fast
    /// volatile read (e.g. session-active flag): while idle, clicks are not
    /// even dispatched, so the hook costs one boolean read per click when
    /// the app has nothing to dismiss.
    /// </summary>
    public void Start(Action<MouseClickEvent> dispatch, Func<bool>? isActive = null)
    {
        if (IsInstalled) return;

        _dispatch = dispatch ?? throw new ArgumentNullException(nameof(dispatch));
        _isActive = isActive;
        Install(WH_MOUSE_LL, HookCallback);
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        // Observe-only: capture point + button, dispatch, ALWAYS chain.
        // The try/catch mirrors KeyboardHookService — the input chain
        // outranks diagnostics (a throwing dispatch means teardown is in
        // progress; freezing the user's mouse is never acceptable).
        if (nCode >= 0 && _isActive?.Invoke() == true)
        {
            MouseButton? button = ((int)wParam) switch
            {
                WM_LBUTTONDOWN => MouseButton.Left,
                WM_RBUTTONDOWN => MouseButton.Right,
                WM_MBUTTONDOWN => MouseButton.Middle,
                WM_XBUTTONDOWN => MouseButton.X,
                _ => null,
            };
            if (button.HasValue)
            {
                try
                {
                    int x = Marshal.ReadInt32(lParam, PointXOffset);
                    int y = Marshal.ReadInt32(lParam, PointYOffset);
                    _dispatch?.Invoke(new MouseClickEvent(x, y, button.Value));
                }
                catch
                {
                }
            }
        }

        return Chain(nCode, wParam, lParam);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        _dispatch = null;
        _isActive = null;
    }
}
