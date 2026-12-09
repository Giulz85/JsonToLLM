namespace JsonToLLM.Abstractions.Expressions;

/// <summary>
/// Supplies a single named lookup table (key -> value) to the <see cref="ILookupCatalog"/>.
/// </summary>
public interface ILookupProvider
{
    /// <summary>Unique, case-insensitive name of the lookup. Must not change over the provider's lifetime.</summary>
    string LookupName { get; }

    /// <summary>
    /// How long loaded data is considered fresh. <c>null</c> (default) means it never goes stale (loaded once at startup).
    /// </summary>
    TimeSpan? RefreshInterval => null;

    /// <summary>Loads the lookup.</summary>
    Task<IReadOnlyDictionary<string, string>> GetLookupAsync(CancellationToken cancellationToken = default);
}
