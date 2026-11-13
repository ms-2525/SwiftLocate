using System.IO;
using System.Text.Json;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Snippets persistence contract (docs/Snippets-Logic.md § 8): factory default
/// omits the key, a round trip keeps order/text/pause, and garbage falls back
/// on its own without throwing.
/// </summary>
public sealed class SnippetSettingsTests
{
    [Fact]
    public void Read_MissingNode_IsOffWithNoItems()
    {
        using JsonDocument doc = JsonDocument.Parse("""{"matchMode":"and"}""");

        SnippetSettings settings = SnippetSettings.Read(doc.RootElement);

        Assert.False(settings.Enabled);
        Assert.Empty(settings.Items);
    }

    [Fact]
    public void Read_ParsesItems_AndDefaultsAMissingPauseSwitchToOn()
    {
        using JsonDocument doc = JsonDocument.Parse("""
            {"snippets":{"enabled":true,"items":[
              {"trigger":"@gm@","text":"gmail.com"},
              {"trigger":"sig","text":"Best regards,","enabled":false}
            ]}}
            """);

        SnippetSettings settings = SnippetSettings.Read(doc.RootElement);

        Assert.True(settings.Enabled);
        Assert.Equal(2, settings.Items.Count);
        Assert.Equal("@gm@", settings.Items[0].Trigger);
        Assert.Equal("gmail.com", settings.Items[0].Text);
        Assert.True(settings.Items[0].Enabled);
        Assert.False(settings.Items[1].Enabled);
    }

    [Fact]
    public void Read_IgnoresWrongTypesAndEmptyTriggers()
    {
        using JsonDocument doc = JsonDocument.Parse("""
            {"snippets":{"enabled":"yes","items":[
              {"trigger":"","text":"x"},
              {"trigger":"   ","text":"x"},
              {"trigger":7,"text":"x"},
              "not an object",
              {"trigger":"ok","text":9}
            ]}}
            """);

        SnippetSettings settings = SnippetSettings.Read(doc.RootElement);

        Assert.False(settings.Enabled);
        SnippetItem item = Assert.Single(settings.Items);
        Assert.Equal("ok", item.Trigger);
        Assert.Equal(string.Empty, item.Text);
    }

    [Fact]
    public void Merge_FactoryDefault_LeavesTheJsonByteIdentical()
    {
        const string json = """{"matchMode":"and","maxResults":20}""";

        string merged = SnippetSettings.MergeSavedJson(json, new SnippetSettings());

        Assert.Equal(json, merged);
    }

    [Fact]
    public void SaveAndLoad_RoundTripsEveryField()
    {
        string path = Path.Combine(Path.GetTempPath(), "swiftlocate-snippets-" + Guid.NewGuid() + ".json");
        try
        {
            var settings = new SearchSettings();
            settings.Snippets.Enabled = true;
            settings.Snippets.Items.Add(new SnippetItem("@gm@", "gmail.com", true));
            settings.Snippets.Items.Add(new SnippetItem("sig", "Best regards,\nMayan \"M\"", false));

            settings.Save(path);
            SearchSettings loaded = SearchSettings.Load(path);

            Assert.True(loaded.Snippets.Enabled);
            Assert.Equal(2, loaded.Snippets.Items.Count);
            Assert.Equal(new SnippetItem("@gm@", "gmail.com", true), loaded.Snippets.Items[0]);
            Assert.Equal(new SnippetItem("sig", "Best regards,\nMayan \"M\"", false), loaded.Snippets.Items[1]);
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }
    }

    [Fact]
    public void Save_FactoryDefault_OmitsTheSnippetsKey()
    {
        string path = Path.Combine(Path.GetTempPath(), "swiftlocate-snippets-" + Guid.NewGuid() + ".json");
        try
        {
            new SearchSettings().Save(path);

            string json = File.ReadAllText(path);

            Assert.DoesNotContain("snippets", json);
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }
    }
}
