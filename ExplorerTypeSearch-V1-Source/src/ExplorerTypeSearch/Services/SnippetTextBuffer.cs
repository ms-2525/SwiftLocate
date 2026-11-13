namespace ExplorerTypeSearch.Services;

/// <summary>
/// The recent characters typed in the app in front, kept only as long as the
/// longest trigger can be (<see cref="SnippetStore.MaxTriggerLength"/>). A new
/// character past the cap drops the oldest one. Never throws.
/// </summary>
public sealed class SnippetTextBuffer
{
    private readonly char[] _chars = new char[SnippetStore.MaxTriggerLength];
    private int _count;

    /// <summary>Number of characters currently held.</summary>
    public int Length => _count;

    /// <summary>The held characters, oldest first.</summary>
    public ReadOnlySpan<char> Text => new(_chars, 0, _count);

    /// <summary>Forgets every character (focus change, navigation key, our own window).</summary>
    public void Clear() => _count = 0;

    /// <summary>Appends one printable character, dropping the oldest at the cap.</summary>
    public void Append(char value)
    {
        if (_count == _chars.Length)
        {
            Array.Copy(_chars, 1, _chars, 0, _chars.Length - 1);
            _count--;
        }
        _chars[_count++] = value;
    }

    /// <summary>Removes the last character (Backspace).</summary>
    public void Backspace()
    {
        if (_count > 0)
            _count--;
    }
}
