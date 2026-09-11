namespace ExplorerTypeSearch.Services;

/// <summary>
/// How multiple query words combine (owner requirement: user-toggleable,
/// default <see cref="And"/>).
/// <list type="bullet">
/// <item><see cref="And"/>: a name must contain EVERY word.</item>
/// <item><see cref="Or"/>: a name must contain AT LEAST ONE word.</item>
/// </list>
/// Single-word queries behave identically in both modes.
/// </summary>
public enum SearchMatchMode
{
    /// <summary>Every word must match (default).</summary>
    And = 0,
    /// <summary>Any word may match.</summary>
    Or = 1,
}
