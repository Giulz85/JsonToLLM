namespace JsonToLLM.Abstractions.Expressions;

/// <summary>
/// Supplies a single named lookup table (key -> value) to the <see cref="ILookupCatalog"/>.
/// </summary>
public interface ILookupProvider
{
    /// <summary>Unique, case-insensitive name of the lookup. Must not change over the provider's lifetime.</summary>
    string LookupName { get; }

    Task<IReadOnlyDictionary<string, string>> GetLookupAsync(CancellationToken cancellationToken = default);
}
