using System.Text;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// One persisted Global Search shortcut. Two shapes are supported (owner decision
/// 2026-11-11): a modifier tapped twice (<c>double-ctrl</c>, <c>double-shift</c>,
/// <c>double-alt</c>) or a chord of Ctrl/Alt/Shift/Win plus one non-modifier
/// key (<c>ctrl+alt+space</c>, <c>win+shift+f</c>). Parsing, formatting and
/// validation live here — the one owner — so the saved string, the recorder
/// label and the live hook can never disagree. Never throws.
/// </summary>
public sealed record ShortcutGesture(bool IsDoubleTap, int DoubleTapModifier, IReadOnlyList<string> ChordKeys)
{
    /// <summary>Factory default (owner decision 2026-11-11): tap Ctrl twice.</summary>
    public const string DefaultText = "double-ctrl";

    /// <summary>Virtual keys of the three double-tappable modifiers.</summary>
    public const int VkControl = 0x11;
    public const int VkShift = 0x10;
    public const int VkMenu = 0x12;

    // Side-specific modifier codes a low-level keyboard hook reports. The
    // gesture model uses the generic codes above, so a tap is normalized
    // before the detector sees it.
    private const int VkLeftShift = 0xA0;
    private const int VkRightShift = 0xA1;
    private const int VkLeftControl = 0xA2;
    private const int VkRightControl = 0xA3;
    private const int VkLeftMenu = 0xA4;
    private const int VkRightMenu = 0xA5;

    /// <summary>
    /// Maps a low-level hook's side-specific modifier code (VK_LCONTROL
    /// 0xA2, VK_RCONTROL 0xA3, VK_LSHIFT 0xA0, VK_RSHIFT 0xA1, VK_LMENU
    /// 0xA4, VK_RMENU 0xA5) onto the generic gesture code. A WH_KEYBOARD_LL
    /// callback sees 0xA2 for the left Ctrl key, never 0x11 — without this
    /// normalization a Ctrl tap can never match the detector and the
    /// double-tap shortcut silently never fires. Everything else is
    /// returned unchanged. Never throws.
    /// </summary>
    public static int NormalizeModifierVirtualKey(int virtualKey) => virtualKey switch
    {
        VkLeftControl or VkRightControl => VkControl,
        VkLeftShift or VkRightShift => VkShift,
        VkLeftMenu or VkRightMenu => VkMenu,
        _ => virtualKey,
    };

    /// <summary>Longest accepted tap gap in milliseconds.</summary>
    public const int MaxTapGapMs = 400;

    /// <summary>Longest a modifier may be held and still count as a tap.</summary>
    public const int MaxTapHoldMs = 300;

    private static readonly string[] ModifierNames = ["ctrl", "alt", "shift", "win"];

    /// <summary>Shortcut reserved by Windows; never accepted.</summary>
    private static readonly string[] Refused =
    [
        "ctrl+alt+delete", "alt+tab", "alt+f4", "win+l", "ctrl+escape", "win+tab",
        "ctrl+shift+escape", "alt+space", "alt+escape", "ctrl+alt+escape",
    ];

    /// <summary>The factory default gesture (Ctrl twice).</summary>
    public static ShortcutGesture Default { get; } =
        new(true, VkControl, Array.Empty<string>());

    /// <summary>True for the modifier-tap shape.</summary>
    public bool IsDoubleControl => IsDoubleTap && DoubleTapModifier == VkControl;

    /// <summary>True for the modifier-tap shape.</summary>
    public bool IsDoubleShift => IsDoubleTap && DoubleTapModifier == VkShift;

    /// <summary>True for the modifier-tap shape.</summary>
    public bool IsDoubleAlt => IsDoubleTap && DoubleTapModifier == VkMenu;

    /// <summary>
    /// Parses a saved value. Null, blank, unknown, or refused text is
    /// <see cref="Default"/> (fail-soft, matching the settings family).
    /// Never throws.
    /// </summary>
    public static ShortcutGesture Parse(string? saved)
    {
        try
        {
            string text = (saved ?? string.Empty).Trim().ToLowerInvariant();
            if (text.Length == 0)
                return Default;

            if (text is "double-ctrl" or "double-ctl")
                return new ShortcutGesture(true, VkControl, Array.Empty<string>());
            if (text == "double-shift")
                return new ShortcutGesture(true, VkShift, Array.Empty<string>());
            if (text == "double-alt")
                return new ShortcutGesture(true, VkMenu, Array.Empty<string>());

            string[] parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
                return Default;
            foreach (string part in parts)
            {
                if (!IsKnownKey(part.Trim()))
                    return Default;
            }
            var normalized = parts.Select(p => p.Trim()).ToArray();
            if (IsRefused(normalized))
                return Default;
            // Exactly one non-modifier, it must be last, and no modifier may
            // repeat (ctrl+ctrl+a is ambiguous — reject rather than guess).
            int modifiers = normalized.Count(p => IsModifier(p));
            if (modifiers == 0 || modifiers != normalized.Length - 1)
                return Default;
            if (IsModifier(normalized[^1]))
                return Default;
            if (normalized.Where(IsModifier).Distinct().Count() != modifiers)
                return Default;
            return new ShortcutGesture(false, 0, normalized);
        }
        catch
        {
            return Default;
        }
    }

    /// <summary>
    /// The persisted spelling of this gesture (round-trips through
    /// <see cref="Parse"/>). Never throws.
    /// </summary>
    public string ToSaved()
    {
        try
        {
            if (IsDoubleTap)
            {
                return DoubleTapModifier switch
                {
                    VkShift => "double-shift",
                    VkMenu => "double-alt",
                    _ => "double-ctrl",
                };
            }
            return string.Join("+", ChordKeys ?? Array.Empty<string>());
        }
        catch
        {
            return DefaultText;
        }
    }

    /// <summary>
    /// Plain-language label for the recorder row and pill
    /// (<c>Ctrl Ctrl</c>, <c>Ctrl + Alt + Space</c>). Never throws.
    /// </summary>
    public string ToDisplay()
    {
        try
        {
            if (IsDoubleTap)
            {
                string name = DoubleTapModifier switch
                {
                    VkShift => "Shift",
                    VkMenu => "Alt",
                    _ => "Ctrl",
                };
                return name + " " + name;
            }
            var parts = (ChordKeys ?? Array.Empty<string>()).Select(DisplayKey);
            return string.Join(" + ", parts);
        }
        catch
        {
            return "Ctrl Ctrl";
        }
    }

    /// <summary>
    /// True when the gesture can be registered/accepted at all. A bare key,
    /// a lone modifier, or a Windows-reserved chord is never valid.
    /// Never throws.
    /// </summary>
    public bool IsValid()
    {
        try
        {
            if (IsDoubleTap)
                return DoubleTapModifier is VkControl or VkShift or VkMenu;
            if (ChordKeys is null || ChordKeys.Count < 2)
                return false;
            if (ChordKeys.Any(k => !IsKnownKey(k)))
                return false;
            int modifiers = ChordKeys.Count(IsModifier);
            if (modifiers == 0 || modifiers != ChordKeys.Count - 1)
                return false;
            return !IsRefused(ChordKeys);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Builds a chord gesture from a recorder capture: the modifier words
    /// held down plus the key that was pressed. Returns null when the
    /// capture is not a usable chord (no modifier, unknown key, refused
    /// combination, or a modifier as the final key). Never throws.
    /// </summary>
    public static ShortcutGesture? FromCapture(IReadOnlyList<string>? heldModifiers, int finalVirtualKey)
    {
        try
        {
            if (heldModifiers is null || heldModifiers.Count == 0)
                return null;
            string? final = KeyWordOf(finalVirtualKey);
            if (final is null)
                return null;
            var keys = heldModifiers
                .Select(m => (m ?? string.Empty).Trim().ToLowerInvariant())
                .Where(IsModifier)
                .Distinct()
                .OrderBy(m => Array.IndexOf(ModifierNames, m))
                .ToList();
            if (keys.Count == 0 || keys.Count != heldModifiers.Count)
                return null;
            keys.Add(final);
            var gesture = new ShortcutGesture(false, 0, keys);
            return gesture.IsValid() ? gesture : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>True when the text is refused by Windows (never registerable).</summary>
    public static bool IsRefused(IReadOnlyList<string> keys)
    {
        try
        {
            if (keys is null || keys.Count == 0)
                return true;
            string joined = string.Join("+", keys.Select(k => k.Trim().ToLowerInvariant()));
            return Refused.Contains(joined);
        }
        catch
        {
            return true;
        }
    }

    /// <summary>True for the four modifier words. Never throws.</summary>
    public static bool IsModifier(string? key)
    {
        try
        {
            return key is not null && ModifierNames.Contains(key.Trim().ToLowerInvariant());
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Modifier bit mask for RegisterHotKey (MOD_ALT/WIN/CONTROL/SHIFT).
    /// Zero for the double-tap shape. Never throws.
    /// </summary>
    public int ModifierMask()
    {
        try
        {
            if (IsDoubleTap)
                return 0;
            int mask = 0;
            foreach (string key in ChordKeys ?? Array.Empty<string>())
            {
                mask |= key switch
                {
                    "alt" => 0x0001,
                    "ctrl" => 0x0002,
                    "shift" => 0x0004,
                    "win" => 0x0008,
                    _ => 0,
                };
            }
            return mask;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>Final (non-modifier) chord key, or zero for the double-tap shape.</summary>
    public int FinalVirtualKey()
    {
        try
        {
            if (IsDoubleTap || ChordKeys is null || ChordKeys.Count == 0)
                return 0;
            return VirtualKeyOf(ChordKeys[^1]);
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>
    /// Virtual key for a key word. Letters, digits, F1–F24, space and the
    /// arrow/navigation names are supported; anything else is zero.
    /// Never throws.
    /// </summary>
    public static int VirtualKeyOf(string? key)
    {
        try
        {
            string text = (key ?? string.Empty).Trim().ToLowerInvariant();
            if (text.Length == 0)
                return 0;
            if (text.Length == 1)
            {
                char c = char.ToUpperInvariant(text[0]);
                if (c is >= 'A' and <= 'Z')
                    return c;
                if (c is >= '0' and <= '9')
                    return c;
            }
            if (text.Length is 2 or 3 && text[0] == 'f'
                && int.TryParse(text.AsSpan(1), out int fn) && fn is >= 1 and <= 24)
            {
                return 0x70 + (fn - 1);
            }
            return text switch
            {
                "space" => 0x20,
                "enter" or "return" => 0x0D,
                "tab" => 0x09,
                "backspace" => 0x08,
                "insert" => 0x2D,
                "delete" or "del" => 0x2E,
                "home" => 0x24,
                "end" => 0x23,
                "pageup" or "pgup" => 0x21,
                "pagedown" or "pgdn" => 0x22,
                "left" => 0x25,
                "up" => 0x26,
                "right" => 0x27,
                "down" => 0x28,
                "-" or "minus" => 0xBD,
                "=" or "equals" => 0xBB,
                "," or "comma" => 0xBC,
                "." or "period" => 0xBE,
                "/" or "slash" => 0xBF,
                ";" or "semicolon" => 0xBA,
                "'" or "quote" => 0xDE,
                "[" or "lbracket" => 0xDB,
                "]" or "rbracket" => 0xDD,
                "\\" or "backslash" => 0xDC,
                "`" or "backtick" => 0xC0,
                _ => 0,
            };
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>
    /// True when the key word maps to a real virtual key or is a modifier
    /// word. Never throws.
    /// </summary>
    public static bool IsKnownKey(string? key) =>
        IsModifier(key) || VirtualKeyOf(key) != 0;

    /// <summary>Key word for a virtual key (recorder capture → saved text).</summary>
    public static string? KeyWordOf(int virtualKey)
    {
        if (virtualKey is >= 0x41 and <= 0x5A)
            return ((char)virtualKey).ToString().ToLowerInvariant();
        if (virtualKey is >= 0x30 and <= 0x39)
            return ((char)virtualKey).ToString();
        if (virtualKey is >= 0x70 and <= 0x87)
            return "f" + (virtualKey - 0x70 + 1);
        return virtualKey switch
        {
            0x20 => "space",
            0x0D => "enter",
            0x09 => "tab",
            0x08 => "backspace",
            0x2D => "insert",
            0x2E => "delete",
            0x24 => "home",
            0x23 => "end",
            0x21 => "pageup",
            0x22 => "pagedown",
            0x25 => "left",
            0x26 => "up",
            0x27 => "right",
            0x28 => "down",
            0xBD => "-",
            0xBB => "=",
            0xBC => ",",
            0xBE => ".",
            0xBF => "/",
            0xBA => ";",
            0xDE => "'",
            0xDB => "[",
            0xDD => "]",
            0xDC => "\\",
            0xC0 => "`",
            _ => null,
        };
    }

    private static string DisplayKey(string key) => key switch
    {
        "ctrl" => "Ctrl",
        "alt" => "Alt",
        "shift" => "Shift",
        "win" => "Win",
        _ => Capitalize(key),
    };

    private static string Capitalize(string key)
    {
        if (string.IsNullOrEmpty(key))
            return string.Empty;
        var sb = new StringBuilder(key.Length);
        sb.Append(char.ToUpperInvariant(key[0]));
        sb.Append(key, 1, key.Length - 1);
        return sb.ToString();
    }
}
