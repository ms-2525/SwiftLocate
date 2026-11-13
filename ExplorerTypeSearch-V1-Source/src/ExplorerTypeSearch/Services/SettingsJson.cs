using System.Text.Json;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// The one rule for appending a nested object to the serializer-built
/// <c>settings.json</c> text.
/// <para/>
/// Why it matters: every settings section must leave the file
/// <b>byte-identical</b> when it holds its factory default, so an untouched
/// file is never rewritten just because the app started. That contract is the
/// same for all seven sections, and getting it wrong is silent — hence one
/// owner instead of a copy per section.
/// <para/>
/// Never throws: a malformed input returns the original text.
/// </summary>
public static class SettingsJson
{
    /// <summary>
    /// Appends <c>,"key":&lt;value&gt;</c> just inside the final <c>}</c> of
    /// <paramref name="settingsJson"/>.
    /// <para/>
    /// Returns <paramref name="settingsJson"/> unchanged when the value is
    /// factory-default, when the text is empty, or when it does not end in
    /// <c>}</c> — the caller decides what "factory default" means and passes
    /// null in that case.
    /// </summary>
    public static string Append(string settingsJson, string key, object? value)
    {
        try
        {
            if (value is null)
                return settingsJson;
            if (string.IsNullOrEmpty(settingsJson) || settingsJson[^1] != '}')
                return settingsJson;
            string withoutClose = settingsJson[..^1];
            return string.Concat(
                withoutClose,
                ",\"",
                key,
                "\":",
                JsonSerializer.Serialize(value),
                "}");
        }
        catch
        {
            return settingsJson;
        }
    }
}
