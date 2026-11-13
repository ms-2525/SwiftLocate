using System.Text.Json;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Saved Snippets choices (docs/Snippets-Logic.md § 8): one master switch plus
/// the ordered snippet list. Default OFF, because a fresh install must expand
/// nothing until the owner turns it on.
/// The nested shape is
/// <c>{"enabled":bool,"items":[{"trigger":"…","text":"…","enabled":bool}]}</c>.
/// Missing or wrong-typed fields fall back on their own; the store sanitizes
/// what is read (see <see cref="SnippetStore"/>). Never throws. Mirrors
/// <see cref="GlobalSearchSettings"/>.
/// </summary>
public sealed class SnippetSettings
{
    /// <summary>True after the owner turns the feature on. Default false.</summary>
    public bool Enabled { get; set; }

    /// <summary>The saved snippets in owner order.</summary>
    public List<SnippetItem> Items { get; set; } = new();

    /// <summary>True when a save must not add the nested key.</summary>
    public static bool IsFactoryDefault(SnippetSettings? options) =>
        options is null || (!options.Enabled && options.Items.Count == 0);

    /// <summary>
    /// Reads <c>snippets</c> from a settings object. Missing, null, or the
    /// wrong shape is the factory default. Each bad field falls back on its
    /// own. A snippet missing its per-item switch reads as unpaused. Never
    /// throws.
    /// </summary>
    public static SnippetSettings Read(JsonElement root)
    {
        var options = new SnippetSettings();
        try
        {
            if (root.ValueKind != JsonValueKind.Object)
                return options;
            if (!root.TryGetProperty("snippets", out JsonElement node) ||
                node.ValueKind != JsonValueKind.Object)
                return options;

            if (node.TryGetProperty("enabled", out JsonElement enabled) &&
                (enabled.ValueKind == JsonValueKind.True || enabled.ValueKind == JsonValueKind.False))
            {
                options.Enabled = enabled.GetBoolean();
            }

            if (node.TryGetProperty("items", out JsonElement items) &&
                items.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement entry in items.EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.Object)
                        continue;
                    if (!entry.TryGetProperty("trigger", out JsonElement trigger) ||
                        trigger.ValueKind != JsonValueKind.String)
                    {
                        continue;
                    }
                    string triggerText = (trigger.GetString() ?? string.Empty).Trim();
                    if (triggerText.Length == 0)
                        continue;
                    string text = string.Empty;
                    if (entry.TryGetProperty("text", out JsonElement expansion) &&
                        expansion.ValueKind == JsonValueKind.String)
                    {
                        text = expansion.GetString() ?? string.Empty;
                    }
                    bool paused = true;
                    if (entry.TryGetProperty("enabled", out JsonElement on) &&
                        (on.ValueKind == JsonValueKind.True || on.ValueKind == JsonValueKind.False))
                    {
                        paused = on.GetBoolean();
                    }
                    options.Items.Add(new SnippetItem(triggerText, text, paused));
                }
            }
        }
        catch { }
        return options;
    }

    /// <summary>
    /// Appends the nested object to serializer-built settings JSON. The
    /// factory default (off, no snippets) returns
    /// <paramref name="settingsJson"/> unchanged so an untouched file stays
    /// byte-identical. Never throws.
    /// </summary>
    public static string MergeSavedJson(string settingsJson, SnippetSettings? options)
    {
        try
        {
            if (options is null || IsFactoryDefault(options))
                return settingsJson;
            if (string.IsNullOrEmpty(settingsJson) || settingsJson[^1] != '}')
                return settingsJson;

            string nested = JsonSerializer.Serialize(new
            {
                enabled = options.Enabled,
                items = options.Items.Select(item => new
                {
                    trigger = item.Trigger,
                    text = item.Text,
                    enabled = item.Enabled,
                }).ToArray(),
            });
            return string.Concat(
                settingsJson.AsSpan(0, settingsJson.Length - 1),
                ",\"snippets\":",
                nested,
                "}");
        }
        catch
        {
            return settingsJson;
        }
    }
}
