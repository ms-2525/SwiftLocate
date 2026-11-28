using System.Globalization;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Date/time variable contract (docs/Snippets-Logic.md rule 15): bare names
/// use the system short forms, <c>{name:format}</c> uses that .NET format,
/// and unknown names, bad formats, or a missing brace stay literal.
/// </summary>
public sealed class SnippetDateTimeTests
{
    private static readonly DateTime At = new(2026, 11, 28, 14, 5, 7);

    [Fact]
    public void CustomDateFormat_Resolves()
    {
        Assert.Equal("28-11-2026", SnippetDateTime.Resolve("{date:dd-MM-yyyy}", At));
    }

    [Fact]
    public void DayNames_Resolve()
    {
        Assert.Equal(
            At.ToString("dddd", CultureInfo.CurrentCulture),
            SnippetDateTime.Resolve("{date:dddd}", At));
        Assert.Equal(
            At.ToString("ddd", CultureInfo.CurrentCulture),
            SnippetDateTime.Resolve("{date:ddd}", At));
    }

    [Fact]
    public void MonthNames_Resolve()
    {
        Assert.Equal(
            At.ToString("MMMM", CultureInfo.CurrentCulture),
            SnippetDateTime.Resolve("{date:MMMM}", At));
        Assert.Equal(
            At.ToString("MMM", CultureInfo.CurrentCulture),
            SnippetDateTime.Resolve("{date:MMM}", At));
    }

    [Fact]
    public void TwelveAndTwentyFourHour_Resolve()
    {
        Assert.Equal("14:05", SnippetDateTime.Resolve("{time:HH:mm}", At));
        Assert.Equal("02:05 PM", SnippetDateTime.Resolve("{time:hh:mm tt}", At));
    }

    [Fact]
    public void Names_AreCaseInsensitive_ButFormatsAreNot()
    {
        Assert.Equal("28-11-2026", SnippetDateTime.Resolve("{DATE:dd-MM-yyyy}", At));
        // mm is minute, MM is month: the distinction is preserved.
        Assert.Equal("11", SnippetDateTime.Resolve("{date:MM}", At));
        Assert.Equal("05", SnippetDateTime.Resolve("{date:mm}", At));
    }

    [Fact]
    public void BareNames_UseSystemShortForms()
    {
        Assert.Equal(At.ToString("d", CultureInfo.CurrentCulture), SnippetDateTime.Resolve("{date}", At));
        Assert.Equal(At.ToString("t", CultureInfo.CurrentCulture), SnippetDateTime.Resolve("{time}", At));
        Assert.Equal(At.ToString("g", CultureInfo.CurrentCulture), SnippetDateTime.Resolve("{datetime}", At));
    }

    [Fact]
    public void MixedText_ResolvesInline()
    {
        Assert.Equal(
            "Report 28-11-2026 14:05 done",
            SnippetDateTime.Resolve("Report {date:dd-MM-yyyy} {time:HH:mm} done", At));
    }

    [Fact]
    public void UnknownName_StaysLiteral()
    {
        Assert.Equal("{foo}", SnippetDateTime.Resolve("{foo}", At));
        Assert.Equal("{date", SnippetDateTime.Resolve("{date", At));
    }

    [Fact]
    public void BadFormat_StaysLiteral()
    {
        // Unmatched quote can never be a valid .NET format.
        Assert.Equal("{date:'}", SnippetDateTime.Resolve("{date:'}", At));
    }

    [Fact]
    public void DoubledBraces_TypeLiteralBraces()
    {
        Assert.Equal("{date}", SnippetDateTime.Resolve("{{date}}", At));
        Assert.Equal("a{b", SnippetDateTime.Resolve("a{{b", At));
    }

    [Fact]
    public void HasVariable_DetectsOnlyRealTokens()
    {
        Assert.True(SnippetDateTime.HasVariable("on {date:dd-MM-yyyy}"));
        Assert.True(SnippetDateTime.HasVariable("{time}"));
        Assert.False(SnippetDateTime.HasVariable("plain text"));
        Assert.False(SnippetDateTime.HasVariable("{foo}"));
        Assert.False(SnippetDateTime.HasVariable("{{date}}"));
        Assert.False(SnippetDateTime.HasVariable(null));
    }

    [Fact]
    public void NullAndEmpty_AreSafe()
    {
        Assert.Equal(string.Empty, SnippetDateTime.Resolve(null, At));
        Assert.Equal(string.Empty, SnippetDateTime.Resolve(string.Empty, At));
    }
}
