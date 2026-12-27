namespace ExplorerTypeSearch.Services;

/// <summary>
/// One modifier press/release as seen by the shortcut listener.
/// <paramref name="IsDown"/> true = key-down, false = key-up.
/// <paramref name="Ticks"/> is <c>Stopwatch.GetTimestamp()</c> at the event.
/// </summary>
public readonly record struct ModifierEvent(int VirtualKey, bool IsDown, long Ticks);

/// <summary>
/// Pure double-tap detector for Global Search shortcut (owner decision
/// 2026-11-11: "hotkey like ctrl+ctrl"). A tap is a clean press-release of
/// one modifier. Two taps of the same modifier arm the gesture only when:
/// <list type="number">
/// <item>the second press follows the first RELEASE within the gap
/// (<see cref="ShortcutGesture.MaxTapGapMs"/>);</item>
/// <item>no other key was pressed while that modifier was held — so
/// <c>Ctrl+C</c>, <c>Ctrl+V</c>, <c>Ctrl+Shift+S</c> never count as a tap;
/// </item>
/// <item>no other modifier was held at either tap;</item>
/// <item>each tap is short (<see cref="ShortcutGesture.MaxTapHoldMs"/>): a
/// Shift held for a capital letter is not a tap.</item>
/// </list>
/// The fire therefore happens on the second RELEASE, never on a press, so a
/// chord can never open Global Search. Observational only: this type decides,
/// it never swallows a key. Never throws.
/// </summary>
public sealed class DoubleTapDetector
{
    private readonly int _modifierVk;
    private readonly long _gapTicks;
    private static readonly long HoldTicks =
        ShortcutGesture.MaxTapHoldMs * System.Diagnostics.Stopwatch.Frequency / 1000;
    private bool _down;
    private bool _dirty;
    private long _lastReleaseTicks;
    private long _downTicks;
    private long _swallowedKeys;
    private bool _armed;

    /// <summary>
    /// Creates a detector for one modifier.
    /// <paramref name="gapMs"/> is clamped to a sane floor so a hand-edited
    /// settings file cannot make every keystroke fire Global Search.
    /// </summary>
    public DoubleTapDetector(int modifierVk, int gapMs = ShortcutGesture.MaxTapGapMs)
    {
        _modifierVk = modifierVk;
        int gap = gapMs <= 0 ? ShortcutGesture.MaxTapGapMs : gapMs;
        _gapTicks = gap * System.Diagnostics.Stopwatch.Frequency / 1000;
    }

    /// <summary>The modifier this detector watches.</summary>
    public int ModifierVirtualKey => _modifierVk;

    /// <summary>True between the first release and the second press.</summary>
    public bool IsArmed => _armed;

    /// <summary>
    /// Feeds one modifier event and reports whether the double tap just
    /// completed (true only on the firing release, then the detector resets).
    /// A stale arm (another key was pressed, another modifier joined, or the
    /// gap expired) clears silently. Never throws.
    /// </summary>
    public bool Observe(ModifierEvent e)
    {
        try
        {
            if (e.VirtualKey != _modifierVk)
                return false;
            return e.IsDown ? OnDown(e.Ticks) : OnUp(e.Ticks);
        }
        catch
        {
            Clear();
            return false;
        }
    }

    /// <summary>
    /// Reports that a NON-modifier key was pressed. Any held modifier tap
    /// becomes dirty (it was used as a modifier), so <c>Ctrl+C</c> can never
    /// leave an armed state behind. Never throws.
    /// </summary>
    public void OnOtherKeyPressed()
    {
        try
        {
            if (_down)
                _dirty = true;
            if (_armed)
                Clear();
        }
        catch { }
    }

    /// <summary>
    /// Feeds the running count of keys the typing hook swallowed. Such a key
    /// may never reach the shortcut hook, so a changed count is a key press.
    /// Never throws.
    /// </summary>
    public void SyncSwallowedKeys(long total)
    {
        if (total == _swallowedKeys)
            return;
        _swallowedKeys = total;
        OnOtherKeyPressed();
    }

    /// <summary>
    /// Reports that a different modifier was held during this tap
    /// (Ctrl+Shift tapped together is not a Ctrl tap). Never throws.
    /// </summary>
    public void OnOtherModifierHeld()
    {
        try
        {
            if (_down)
                _dirty = true;
            if (_armed)
                Clear();
        }
        catch { }
    }

    /// <summary>Resets the detector (Global Search closed, settings changed, resume).</summary>
    public void Reset()
    {
        try { Clear(); }
        catch { }
    }

    private bool OnDown(long ticks)
    {
        if (_down)
            return false;
        // A second press only counts when the previous tap was still armed.
        bool wasArmed = _armed && ticks - _lastReleaseTicks <= _gapTicks;
        _down = true;
        _downTicks = ticks;
        _dirty = false;
        _armed = wasArmed;
        return false;
    }

    private bool OnUp(long ticks)
    {
        if (!_down)
        {
            Clear();
            return false;
        }
        _down = false;
        if (_dirty || ticks - _downTicks > HoldTicks)
        {
            Clear();
            return false;
        }
        if (_armed)
        {
            Clear();
            return true;
        }
        _lastReleaseTicks = ticks;
        _armed = true;
        return false;
    }

    private void Clear()
    {
        _down = false;
        _dirty = false;
        _armed = false;
        _lastReleaseTicks = 0;
    }
}
