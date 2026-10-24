using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The backup must not type a letter the main listener already delivered,
/// and must deliver a letter the main listener missed.
/// </summary>
public sealed class BackupKeyGateTests
{
    [Fact]
    public void Accept_AfterPrimary_SameLetterInsideTheWindow_IsDropped()
    {
        var gate = new BackupKeyGate();
        gate.NotePrimary(0x41, now: 1_000);
        Assert.False(gate.Accept(0x41, now: 1_000 + BackupKeyGate.DuplicateWindowMs));
    }

    [Fact]
    public void Accept_WhenPrimaryMissed_DeliversAndDoesNotRepeat()
    {
        var gate = new BackupKeyGate();
        Assert.True(gate.Accept(0x41, now: 1_000));
        Assert.False(gate.Accept(0x41, now: 1_020));
    }

    [Fact]
    public void Accept_DifferentLetter_IsDelivered()
    {
        var gate = new BackupKeyGate();
        gate.NotePrimary(0x41, now: 1_000);
        Assert.True(gate.Accept(0x42, now: 1_010));
    }

    [Fact]
    public void Accept_SameLetterAfterTheWindow_IsDelivered()
    {
        var gate = new BackupKeyGate();
        gate.NotePrimary(0x41, now: 1_000);
        Assert.True(gate.Accept(0x41, now: 1_000 + BackupKeyGate.DuplicateWindowMs + 1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Accept_NonKey_IsDropped(int virtualKey)
    {
        var gate = new BackupKeyGate();
        Assert.False(gate.Accept(virtualKey, now: 1_000));
    }

    [Fact]
    public void Accept_ClockMovedBackward_IsDelivered()
    {
        var gate = new BackupKeyGate();
        gate.NotePrimary(0x41, now: 5_000);
        Assert.True(gate.Accept(0x41, now: 4_000));
    }
}
