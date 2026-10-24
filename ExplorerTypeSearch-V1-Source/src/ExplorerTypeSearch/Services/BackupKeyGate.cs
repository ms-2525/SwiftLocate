namespace ExplorerTypeSearch.Services;

/// <summary>
/// Drops a backup key that the main listener already delivered. The backup
/// hears the same key a moment later; delivering both would type the letter
/// twice. A key the main listener missed is delivered, which is how the
/// list still opens after Windows drops the main listener. One thread.
/// </summary>
public sealed class BackupKeyGate
{
    /// <summary>
    /// How long a main-listener letter suppresses the same backup letter.
    /// Long enough for the backup notice to arrive, short enough that a
    /// repeated letter still gets through once the main listener is dead.
    /// </summary>
    public const long DuplicateWindowMs = 80;

    private int _vk;
    private long _at = long.MinValue;

    public void NotePrimary(int virtualKey, long now)
    {
        _vk = virtualKey;
        _at = now;
    }

    /// <summary>
    /// True when the backup should deliver this key. Records it so a second
    /// notice of the same key inside the window is not delivered twice.
    /// </summary>
    public bool Accept(int virtualKey, long now)
    {
        if (virtualKey <= 0)
            return false;
        if (_vk == virtualKey && now >= _at && now - _at <= DuplicateWindowMs)
            return false;
        _vk = virtualKey;
        _at = now;
        return true;
    }
}
