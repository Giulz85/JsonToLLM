using JsonToLLM.Abstractions.Expressions;

namespace JsonToLLM.Expressions;

public sealed class LookupCatalog : ILookupCatalog
{
    private readonly ILookupProvider[] _providers;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile Dictionary<string, Dictionary<string, string>>? _lookups;

    public LookupCatalog(IEnumerable<ILookupProvider> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);
        _providers = providers.ToArray();
    }

    public bool IsInitialized => _lookups is not null;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_lookups is not null)
            return;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _lookups ??= await LoadAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public string? GetLookupValue(string lookupName, string key)
    {
        ArgumentNullException.ThrowIfNull(lookupName);
        ArgumentNullException.ThrowIfNull(key);

        var lookups = _lookups ?? throw new InvalidOperationException(
            "LookupCatalog is not initialized. Call InitializeAsync (done automatically at startup when using AddJsonToLLM in a generic host).");

        return lookups.TryGetValue(lookupName, out var lookup) && lookup.TryGetValue(key, out var value)
            ? value
            : null;
    }

    private async Task<Dictionary<string, Dictionary<string, string>>> LoadAsync(CancellationToken ct)
    {
        var duplicate = _providers
            .GroupBy(p => p.LookupName, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
            throw new InvalidOperationException($"Multiple lookup providers are registered for lookup '{duplicate.Key}'.");

        var loaded = await Task.WhenAll(_providers.Select(async p =>
        {
            if (string.IsNullOrWhiteSpace(p.LookupName))
                throw new InvalidOperationException($"{p.GetType().Name} has an empty LookupName.");

            var data = await p.GetLookupAsync(ct).ConfigureAwait(false)
                ?? throw new InvalidOperationException($"Lookup provider '{p.LookupName}' returned null.");

            return (p.LookupName, Data: new Dictionary<string, string>(data, StringComparer.Ordinal));
        })).ConfigureAwait(false);

        return loaded.ToDictionary(l => l.LookupName, l => l.Data, StringComparer.OrdinalIgnoreCase);
    }
}
