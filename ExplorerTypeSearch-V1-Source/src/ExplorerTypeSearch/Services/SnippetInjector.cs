using System.Globalization;
using System.Runtime.InteropServices;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Sole <c>SendInput</c> owner for Snippets (docs/Snippets-Logic.md rule 4,
/// rule 11). Replacement is one Backspace per typed trigger character, then
/// the expansion typed as Unicode — the clipboard is never touched and the
/// trigger itself is never swallowed from the target app.
/// Every event carries <see cref="Marker"/> in <c>dwExtraInfo</c>, so the
/// snippet hook can ignore SwiftLocate's own output and can never re-expand
/// it. The plan is pure and tested; tests never call <c>SendInput</c>.
/// Never throws.
/// </summary>
public static class SnippetInjector
{
    /// <summary>Tag written to every injected key ("SWLSNIP").</summary>
    public const ulong Marker = 0x0053_574C_534E_4950;

    /// <summary>Unicode character event (<c>KEYEVENTF_UNICODE</c>).</summary>
    public const uint Unicode = 0x0004;

    /// <summary>Key-up half of an event (<c>KEYEVENTF_KEYUP</c>).</summary>
    public const uint KeyUp = 0x0002;

    private const ushort VkBack = 0x08;
    private const ushort VkTab = 0x09;
    private const ushort VkReturn = 0x0D;

    private const uint InputKeyboard = 1;

    /// <summary>One planned key event (down or up).</summary>
    public readonly record struct InjectionKey(ushort VirtualKey, ushort ScanCode, uint Flags);

    /// <summary>
    /// Builds the exact event list for replacing <paramref name="trigger"/>
    /// with <paramref name="text"/>: Backspace down+up per trigger character
    /// (counted in text elements, so one emoji is one Backspace), then the
    /// expansion — a line break becomes Enter, a tab becomes Tab, and every
    /// other character becomes its Unicode event. Never throws.
    /// </summary>
    public static IReadOnlyList<InjectionKey> BuildPlan(string? trigger, string? text)
    {
        var plan = new List<InjectionKey>();
        try
        {
            int backspaces = CountTextElements(trigger);
            for (int i = 0; i < backspaces; i++)
            {
                AddKey(plan, VkBack);
                AddKeyUp(plan, VkBack);
            }

            string expansion = text ?? string.Empty;
            for (int i = 0; i < expansion.Length; i++)
            {
                char c = expansion[i];
                if (c == '\r')
                {
                    // CRLF is one line break, a lone CR is one too.
                    if (i + 1 < expansion.Length && expansion[i + 1] == '\n')
                        i++;
                    AddKey(plan, VkReturn);
                    AddKeyUp(plan, VkReturn);
                    continue;
                }
                if (c == '\n')
                {
                    AddKey(plan, VkReturn);
                    AddKeyUp(plan, VkReturn);
                    continue;
                }
                if (c == '\t')
                {
                    AddKey(plan, VkTab);
                    AddKeyUp(plan, VkTab);
                    continue;
                }
                if (char.IsControl(c))
                    continue;
                AddUnicode(plan, c);
                AddUnicodeUp(plan, c);
            }
        }
        catch { }
        return plan;
    }

    /// <summary>
    /// Sends the plan for this trigger and expansion. Returns false when
    /// Windows refuses the input (elevated target, UIPI) or anything throws.
    /// </summary>
    public static bool Inject(string? trigger, string? text)
    {
        try
        {
            IReadOnlyList<InjectionKey> plan = BuildPlan(trigger, text);
            if (plan.Count == 0)
                return true;
            var inputs = new INPUT[plan.Count];
            for (int i = 0; i < plan.Count; i++)
            {
                inputs[i] = new INPUT
                {
                    type = InputKeyboard,
                    U = new InputUnion
                    {
                        ki = new KEYBDINPUT
                        {
                            wVk = plan[i].VirtualKey,
                            wScan = plan[i].ScanCode,
                            dwFlags = plan[i].Flags,
                            dwExtraInfo = Marker,
                        },
                    },
                };
            }
            uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
            return sent == inputs.Length;
        }
        catch
        {
            return false;
        }
    }

    private static int CountTextElements(string? value)
    {
        string text = value ?? string.Empty;
        if (text.Length == 0)
            return 0;
        try { return new StringInfo(text).LengthInTextElements; }
        catch { return text.Length; }
    }

    private static void AddKey(List<InjectionKey> plan, ushort vk) =>
        plan.Add(new InjectionKey(vk, 0, 0));

    private static void AddKeyUp(List<InjectionKey> plan, ushort vk) =>
        plan.Add(new InjectionKey(vk, 0, KeyUp));

    private static void AddUnicode(List<InjectionKey> plan, char c) =>
        plan.Add(new InjectionKey(0, c, Unicode));

    private static void AddUnicodeUp(List<InjectionKey> plan, char c) =>
        plan.Add(new InjectionKey(0, c, Unicode | KeyUp));

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    // The union's largest member. Declared in full so Marshal.SizeOf<INPUT>
    // is the 40 bytes SendInput requires on x64.
    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public UIntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public ulong dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
}
