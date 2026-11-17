using System;
using System.Windows.Threading;

namespace ExplorerTypeSearch.UI;

/// <summary>
/// Sole owner of the trailing row-icon schedule. Every surface that lists
/// results — the Explorer popup and Global Search — paints its text first and
/// hands the icons to this type afterwards, so one repaint can never queue a
/// long run of shell lookups in front of the dispatcher.
/// <para>
/// Shape: the first batch lands <see cref="DelayMs"/> after the last arm (so
/// rapid typing pays zero shell calls), then <see cref="BatchSize"/> rows
/// every <see cref="GapMs"/>. A batch that is already running cannot be
/// preempted, which is why the batch stays small: Esc must interleave after
/// at most one batch.
/// </para>
/// <para>
/// A newer arm or a cancel bumps a generation, so a superseded render can
/// never fill a row that is no longer on screen. The timer body and the test
/// seam share <see cref="Advance"/>, so the batch size and the terminal
/// condition are proven without waiting on a clock. Runs on the UI thread.
/// Never throws.
/// </para>
/// </summary>
internal sealed class IconReveal : IDisposable
{
    /// <summary>
    /// Typing pause before the first batch, in milliseconds. One owner: both
    /// surfaces read this, never a literal delay of their own. Short on
    /// purpose — the icon placeholder is already painted, so the pause only
    /// decides how long a blank slot is visible, never when rows appear.
    /// </summary>
    public const int DelayMs = 125;

    /// <summary>
    /// Rows resolved per batch. Bounds each UI-thread block so Esc can
    /// interleave between batches instead of waiting behind a long list of
    /// shell calls. Never raised when the pauses are shortened: a faster list
    /// must not enlarge the shell burst.
    /// </summary>
    public const int BatchSize = 4;

    /// <summary>Gap between batches, in milliseconds (same owner as the pause).</summary>
    public const int GapMs = 15;

    private readonly DispatcherTimer _timer;
    private readonly Func<bool>? _stillValid;
    private Action<int>? _fill;
    private int _count;
    private int _index;
    private int _generation;
    private int _scheduledGeneration;

    /// <summary>
    /// Creates the schedule on <paramref name="dispatcher"/>.
    /// <paramref name="stillValid"/> is the host's own "is this surface still
    /// on screen" answer (the popup's session flag); a false answer stops the
    /// run, exactly like a superseded render. Null means always valid.
    /// </summary>
    public IconReveal(Dispatcher dispatcher, Func<bool>? stillValid = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        _timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher);
        _timer.Tick += OnTick;
        _stillValid = stillValid;
    }

    /// <summary>Rows still waiting for an icon in the current run.</summary>
    public int Pending => Math.Max(0, _count - _index);

    /// <summary>
    /// (Re)starts the schedule for <paramref name="count"/> rows.
    /// <paramref name="fill"/> receives the row index, in order. Anything
    /// armed before this call is abandoned (its generation can no longer
    /// match), so a burst of renders keeps only the newest list. Never throws.
    /// </summary>
    public void Arm(int count, Action<int> fill)
    {
        ArgumentNullException.ThrowIfNull(fill);
        _generation++;
        _fill = fill;
        _count = Math.Max(0, count);
        _index = 0;
        _scheduledGeneration = _generation;
        _timer.Stop();
        if (_count != 0)
        {
            _timer.Interval = TimeSpan.FromMilliseconds(DelayMs);
            _timer.Start();
        }
    }

    /// <summary>
    /// Abandons the current run (empty list, hidden surface, teardown). A tick
    /// that can no longer match its generation fills nothing.
    /// </summary>
    public void Cancel()
    {
        _generation++;
        _fill = null;
        _count = 0;
        _index = 0;
        _timer.Stop();
    }

    /// <summary>
    /// Fills the next batch now and reports whether rows are still pending.
    /// One step owner for the timer and for tests. Never throws.
    /// </summary>
    internal bool Advance()
    {
        if (_fill is null || _scheduledGeneration != _generation || !Valid())
            return false;
        int end = Math.Min(_index + BatchSize, _count);
        while (_index < end)
        {
            int at = _index;
            _index++;
            try { _fill(at); } catch { }
        }
        return _index < _count;
    }

    /// <summary>Fills every pending row now (tests, and an instant repaint).</summary>
    public void Flush()
    {
        while (Advance()) { }
    }

    private bool Valid()
    {
        if (_stillValid is null)
            return true;
        try { return _stillValid(); }
        catch { return false; }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        try
        {
            _timer.Stop();
            if (Advance())
            {
                _timer.Interval = TimeSpan.FromMilliseconds(GapMs);
                _timer.Start();
            }
        }
        catch { }
    }

    public void Dispose() => Cancel();
}
