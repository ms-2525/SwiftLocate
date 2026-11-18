using System.Windows.Media;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the per-monitor text layout: GDI-snapped Display only at 100%,
/// smooth Ideal on every scaled monitor (laptop 150%, 32" at 175%).
/// </summary>
public sealed class TextCrispnessTests
{
    [Theory]
    [InlineData(1.0, TextFormattingMode.Display)]
    [InlineData(1.24, TextFormattingMode.Display)]
    [InlineData(1.25, TextFormattingMode.Ideal)]
    [InlineData(1.5, TextFormattingMode.Ideal)]
    [InlineData(1.75, TextFormattingMode.Ideal)]
    [InlineData(2.0, TextFormattingMode.Ideal)]
    public void ModeFollowsMonitorScale(double scale, TextFormattingMode expected) =>
        Assert.Equal(expected, TextCrispness.ModeFor(scale));
}
