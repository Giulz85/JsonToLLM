namespace JsonToLLM.Abstractions.Expressions;

/// <summary>
/// Read-only, in-memory snapshot of all registered <see cref="ILookupProvider"/> lookups.
/// </summary>
public interface ILookupCatalog
{
    /// <summary>True once every provider has been loaded successfully.</summary>
    bool IsInitialized { get; }

    /// <summary>
    /// Loads all lookups. When using <c>AddJsonToLLM</c> in a generic host this runs
    /// automatically at startup; otherwise call it once before evaluating expressions.
    /// </summary>
    Task InitializeAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Reloads <paramref name="lookupName"/> (case-insensitive), or all lookups when <c>null</c>.
    /// </summary>
    /// <exception cref="ArgumentException">No provider is registered for <paramref name="lookupName"/>.</exception>
    Task RefreshAsync(string? lookupName = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the value for <paramref name="key"/> in <paramref name="lookupName"/> (name is case-insensitive,
    /// key is exact), or <c>null</c> if either is unknown.
    /// </summary>
    /// <exception cref="InvalidOperationException">The catalog has not been initialized.</exception>
    string? GetLookupValue(string lookupName, string key);
}
