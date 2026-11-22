using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins that the shortcut service actually registers and tears down without
/// throwing, and that the double-tap hook wiring survives a headless run.
/// A live low-level hook does need a real desktop, so the assertions here are
/// deliberately behavioural ("no exception, correct state") rather than
/// synthesising keystrokes into the owner's session.
/// </summary>
public sealed class GlobalShortcutServiceTests
{
    [Fact]
    public void ApplyingADoubleTapGesture_StartsAndStopsCleanly()
    {
        int triggers = 0;
        using var service = new GlobalShortcutService(() => triggers++);

        string? error = service.Apply(ShortcutGesture.Default, enabled: true);

        Assert.Null(error);
        Assert.True(service.IsActive);
        Assert.Equal(ShortcutGesture.Default, service.Gesture);

        service.Stop();
        Assert.False(service.IsActive);
        Assert.Equal(0, triggers);
    }

    [Fact]
    public void ApplyingWhileDisabled_RegistersNothing()
    {
        using var service = new GlobalShortcutService(() => { });
        string? error = service.Apply(ShortcutGesture.Default, enabled: false);

        Assert.Null(error);
        Assert.False(service.IsActive);
    }

    [Fact]
    public void InvalidGesture_FallsBackToCtrlTwice()
    {
        using var service = new GlobalShortcutService(() => { });
        // A bare key is never a valid gesture; parse already coerced it.
        string? error = service.Apply(ShortcutGesture.Parse("a"), enabled: true);

        Assert.Null(error);
        Assert.Equal(ShortcutGesture.DefaultText, service.Gesture.ToSaved());
    }

    [Fact]
    public void ChordGesture_RegistersOrReportsAPlainEnglishError()
    {
        using var service = new GlobalShortcutService(() => { });
        ShortcutGesture chord = ShortcutGesture.Parse("ctrl+alt+shift+f12");

        string? error = service.Apply(chord, enabled: true);

        // Either it registered on this desktop, or it reported a plain-English
        // reason the owner can act on. It must never throw, and never stay
        // half-registered after a failure.
        if (error is null)
        {
            Assert.True(service.IsActive);
            service.Stop();
        }
        else
        {
            Assert.False(service.IsActive);
            Assert.Contains("shortcut", error, StringComparison.OrdinalIgnoreCase);
            Assert.EndsWith("another.", error);
        }
    }

    [Fact]
    public void RepairWhileInactive_DoesNothing()
    {
        int triggers = 0;
        using var service = new GlobalShortcutService(() => triggers++);

        service.Repair();

        Assert.False(service.IsActive);
        Assert.Equal(0, triggers);
    }

    [Fact]
    public void RepairingTheLiveShortcut_KeepsItArmedWithoutSpuriousTriggers()
    {
        // The service now runs a one-second hook repair (Windows silently drops
        // a late low-level hook and leaves the handle non-zero, so nothing else
        // can notice). Repair is that timer's action: it must never downgrade a
        // live shortcut, and re-arming must not fake a press.
        int triggers = 0;
        using var service = new GlobalShortcutService(() => triggers++);
        Assert.Null(service.Apply(ShortcutGesture.Default, enabled: true));
        Assert.True(service.IsActive);

        service.Repair();
        service.Repair();
        service.Repair();

        Assert.True(service.IsActive);
        Assert.Equal(ShortcutGesture.DefaultText, service.Gesture.ToSaved());
        Assert.Null(service.LastError);
        Assert.Equal(0, triggers);
    }

    [Fact]
    public void SwitchingShape_TearsDownThePreviousOne()
    {
        using var service = new GlobalShortcutService(() => { });

        service.Apply(ShortcutGesture.Default, enabled: true);
        Assert.True(service.IsActive);

        service.Apply(ShortcutGesture.Parse("ctrl+alt+shift+f11"), enabled: true);

        // Whatever the desktop allows, the service reports one live gesture
        // (or a clean failure), never a leftover double-tap hook beside it.
        Assert.NotNull(service.Gesture);

        service.Stop();
        Assert.False(service.IsActive);
    }

    [Fact]
    public void DisposeWithoutApplying_IsSafe()
    {
        var service = new GlobalShortcutService(() => { });
        service.Dispose();
        service.Dispose();
        Assert.False(service.IsActive);
    }

    [Fact]
    public void ARestoredGesture_IsReported_AndTheWorkingOneStaysLive()
    {
        // docs/Global-Search-Spec.md rule 9: a chord another app already owns
        // is reported AND the working shortcut stays active. The desktop may
        // allow the chord, so the physical refusal is environment-dependent —
        // what is pinned here is that Apply never downgrades a live shortcut
        // to nothing and always reports through its return value.
        using var service = new GlobalShortcutService(() => { });
        Assert.Null(service.Apply(ShortcutGesture.Default, enabled: true));
        Assert.True(service.IsActive);

        string? error = service.Apply(ShortcutGesture.Parse("ctrl+alt+shift+f10"), enabled: true);

        if (error is null)
        {
            Assert.True(service.IsActive);
        }
        else
        {
            // Refused: the working gesture must be back, still active.
            Assert.True(service.IsActive);
            Assert.Equal(ShortcutGesture.DefaultText, service.Gesture.ToSaved());
            Assert.Equal(error, service.LastError);
        }
        service.Stop();
    }
}
