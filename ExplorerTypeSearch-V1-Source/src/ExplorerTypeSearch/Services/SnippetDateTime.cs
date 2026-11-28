using System.Globalization;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Date/time variables for snippet expansions (docs/Snippets-Logic.md rule 15).
/// A saved expansion may contain <c>{date}</c>, <c>{time}</c>,
/// <c>{datetime}</c> (system short forms) or a custom .NET format after a
/// colon, e.g. <c>{date:dd-MM-yyyy}</c>, <c>{time:hh:mm tt}</c>.
/// Resolution happens at expansion moment with the current time, so the
/// saved template stays untouched in settings. Unknown names, bad formats,
/// and a missing <c>}</c> are left literal (fail-soft, like Beeftext).
/// <c>{{date}}</c> types a literal <c>{date}</c>. Pure and never throws.
/// </summary>
public static class SnippetDateTime
{
    /// <summary>True when the template holds at least one resolvable variable. Never throws.</summary>
    public static bool HasVariable(string? template)
    {
        try
        {
            if (string.IsNullOrEmpty(template) || template.IndexOf('{') < 0)
                return false;
            int length = template.Length;
            for (int i = 0; i < length; i++)
            {
                if (template[i] != '{')
                    continue;
                if (i + 1 < length && template[i + 1] == '{')
                {
                    i++;
                    continue;
                }
                int close = template.IndexOf('}', i + 1);
                if (close < 0)
                    return false;
                if (NameOf(template.Substring(i + 1, close - i - 1)) is not null)
                    return true;
                i = close;
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Resolves with the current local time. Never throws.</summary>
    public static string Resolve(string? template) => Resolve(template, DateTime.Now);

    /// <summary>
    /// Resolves every date/time variable with <paramref name="now"/>.
    /// Tests inject a fixed clock; production passes <see cref="DateTime.Now"/>
    /// at inject time. Never throws.
    /// </summary>
    public static string Resolve(string? template, DateTime now)
    {
        if (string.IsNullOrEmpty(template))
            return template ?? string.Empty;
        try
        {
            var output = new System.Text.StringBuilder(template.Length + 16);
            int length = template.Length;
            int i = 0;
            while (i < length)
            {
                char c = template[i];
                if (c == '{' && i + 1 < length && template[i + 1] == '{')
                {
                    output.Append('{');
                    i += 2;
                    continue;
                }
                if (c == '}' && i + 1 < length && template[i + 1] == '}')
                {
                    output.Append('}');
                    i += 2;
                    continue;
                }
                if (c != '{')
                {
                    output.Append(c);
                    i++;
                    continue;
                }
                int close = template.IndexOf('}', i + 1);
                if (close < 0)
                {
                    output.Append(template, i, length - i);
                    break;
                }
                string inner = template.Substring(i + 1, close - i - 1);
                string? resolved = ResolveToken(inner, now);
                if (resolved is null)
                    output.Append(template, i, close - i + 1);
                else
                    output.Append(resolved);
                i = close + 1;
            }
            return output.ToString();
        }
        catch
        {
            return template;
        }
    }

    private static string? NameOf(string inner)
    {
        int colon = inner.IndexOf(':');
        string name = (colon < 0 ? inner : inner.Substring(0, colon)).Trim();
        return name.Equals("date", StringComparison.OrdinalIgnoreCase)
            || name.Equals("time", StringComparison.OrdinalIgnoreCase)
            || name.Equals("datetime", StringComparison.OrdinalIgnoreCase)
            ? name
            : null;
    }

    private static string? ResolveToken(string inner, DateTime now)
    {
        try
        {
            int colon = inner.IndexOf(':');
            string name = colon < 0 ? inner.Trim() : inner.Substring(0, colon).Trim();
            string? format = colon < 0 ? null : inner.Substring(colon + 1);
            bool isDate = name.Equals("date", StringComparison.OrdinalIgnoreCase);
            bool isTime = name.Equals("time", StringComparison.OrdinalIgnoreCase);
            bool isDateTime = name.Equals("datetime", StringComparison.OrdinalIgnoreCase);
            if (!isDate && !isTime && !isDateTime)
                return null;
            if (string.IsNullOrEmpty(format))
            {
                // Bare forms follow the system region, like Beeftext.
                string shortForm = isDate ? "d" : isTime ? "t" : "g";
                return now.ToString(shortForm, CultureInfo.CurrentCulture);
            }
            return now.ToString(format, CultureInfo.CurrentCulture);
        }
        catch (FormatException)
        {
            // A bad format is the owner's typo: leave it as typed.
            return null;
        }
        catch
        {
            return null;
        }
    }
}
