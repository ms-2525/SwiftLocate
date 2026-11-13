using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The one owner of the "append a nested section to settings.json" rule that
/// seven settings classes share. The load-bearing contract is the factory-
/// default rule: an untouched file must stay BYTE-IDENTICAL, so the section
/// callers pass null and nothing is written.
/// </summary>
public sealed class SettingsJsonTests
{
    [Fact]
    public void Append_InsertsJustInsideTheFinalBrace()
    {
        string json = "{\"matchMode\":\"And\",\"maxResults\":20}";

        string result = SettingsJson.Append(json, "snippets", new { enabled = true });

        Assert.Equal("{\"matchMode\":\"And\",\"maxResults\":20,\"snippets\":{\"enabled\":true}}", result);
    }

    [Fact]
    public void Append_Null_LeavesTheFileByteIdentical()
    {
        const string json = "{\"a\":1}";

        Assert.Same(json, SettingsJson.Append(json, "anything", null));
    }

    [Fact]
    public void Append_EmptyOrNonObjectText_IsReturnedUnchanged()
    {
        Assert.Equal(string.Empty, SettingsJson.Append(string.Empty, "k", new { v = 1 }));
        Assert.Equal("  ", SettingsJson.Append("  ", "k", new { v = 1 }));
        Assert.Equal("[1,2]", SettingsJson.Append("[1,2]", "k", new { v = 1 }));
        Assert.Equal("{}x", SettingsJson.Append("{}x", "k", new { v = 1 }));
    }

    [Fact]
    public void Append_KeepsPropertyOrderAndTheOriginalText()
    {
        // The write path must not re-serialise the whole document: a section
        // added later may only ever append, never reorder or reformat what the
        // serializer already wrote.
        string json = "{\"z\":1,\"a\":2}";

        string result = SettingsJson.Append(json, "snippets", new { enabled = false });

        Assert.StartsWith("{\"z\":1,\"a\":2,", result);
        Assert.EndsWith("}", result);
    }

    [Fact]
    public void Append_ProducesParseableJson()
    {
        string result = SettingsJson.Append("{\"a\":1}", "list", new[] { "x", "y" });

        using var doc = System.Text.Json.JsonDocument.Parse(result);
        Assert.Equal(1, doc.RootElement.GetProperty("a").GetInt32());
        Assert.Equal(2, doc.RootElement.GetProperty("list").GetArrayLength());
    }
}
