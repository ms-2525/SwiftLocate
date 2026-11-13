namespace ExplorerTypeSearch.Services;

/// <summary>One trigger that must be replaced: the exact saved trigger and its text.</summary>
public readonly record struct SnippetExpansion(string Trigger, string Text);

/// <summary>
/// Pure snippet engine (docs/Snippets-Logic.md): feeds printable characters
/// into <see cref="SnippetTextBuffer"/>, asks <see cref="SnippetMatcher"/> on
/// every character, and returns the expansion to inject. The Win32 host
/// (<see cref="SnippetExpander"/>) only resolves characters and injects; all
/// matching rules live here so they stay testable without a hook. Never throws.
/// </summary>
public sealed class SnippetEngine
{
    /// <summary>Quiet window after an expansion, so output can never chain.</summary>
    public const int CooldownMs = 150;

    private readonly SnippetTextBuffer _buffer = new();
    private readonly Func<long> _nowMs;
    private IReadOnlyList<SnippetItem> _items = Array.Empty<SnippetItem>();
    private long _cooldownUntilMs;

    /// <summary>Creates the engine; tests inject a clock. Never throws.</summary>
    public SnippetEngine(Func<long>? nowMs = null) =>
        _nowMs = nowMs ?? (() => Environment.TickCount64);

    /// <summary>Characters currently held (tests + diagnostics only).</summary>
    public int BufferLength => _buffer.Length;

    /// <summary>Replaces the saved snippets the engine matches against.</summary>
    public void SetItems(IReadOnlyList<SnippetItem>? items) =>
        _items = items ?? Array.Empty<SnippetItem>();

    /// <summary>Forgets the typed tail and starts the next expansion clean.</summary>
    public void Reset() => _buffer.Clear();

    /// <summary>
    /// Feeds one printable, unmodified character. Returns the expansion when
    /// this character completed a trigger (the buffer is cleared first so the
    /// same trigger cannot fire twice). A character arriving inside the
    /// post-expansion cooldown is dropped. Never throws.
    /// </summary>
    public SnippetExpansion? Type(char value)
    {
        long now = _nowMs();
        if (now < _cooldownUntilMs)
        {
            _buffer.Clear();
            return null;
        }
        _buffer.Append(value);
        SnippetItem? match = SnippetMatcher.Match(_buffer.Text, _items);
        if (match is null)
            return null;
        _buffer.Clear();
        _cooldownUntilMs = now + CooldownMs;
        return new SnippetExpansion(match.Trigger, match.Text);
    }

    /// <summary>Backspace removes the last typed character.</summary>
    public void Backspace() => _buffer.Backspace();

    /// <summary>Any non-character key (navigation, Enter, Esc, a modifier) forgets the tail.</summary>
    public void Clear() => _buffer.Clear();
}
