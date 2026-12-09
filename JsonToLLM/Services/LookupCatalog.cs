using System.Collections.Concurrent;
using JsonToLLM.Abstractions.Expressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace JsonToLLM.Services;

public sealed class LookupCatalog : ILookupCatalog
{
    /// <summary>One<see cref="Entry"/> represents one loaded lookup</summary>
    private sealed record Entry(Dictionary<string, string> Data, DateTimeOffset LoadedAt, TimeSpan? RefreshInterval);

    private sealed class RefreshState
    {
        // One expired-data reload at a time per lookup; other readers of that lookup wait for it.
        public readonly SemaphoreSlim Gate = new(1, 1);

        // Earliest time (UTC ticks) at which a reload may be attempted again after a failure.
        public long NextAttemptTicks;
    }

    private readonly ILookupProvider[] _providers;
    private readonly ILogger _logger;
    private readonly TimeProvider _time;

    // Serializes writers (initialize / refresh). Readers never take it.
    private readonly SemaphoreSlim _gate = new(1, 1);

    private readonly ConcurrentDictionary<string, RefreshState> _refreshStates = new(StringComparer.OrdinalIgnoreCase);

    private volatile Dictionary<string, Entry>? _lookups;

    public LookupCatalog(IEnumerable<ILookupProvider> providers, ILogger<LookupCatalog>? logger = null, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(providers);
        _providers = providers.ToArray();
        _logger = logger ?? NullLogger<LookupCatalog>.Instance;
        _time = timeProvider ?? TimeProvider.System;
    }

    public bool IsInitialized => _lookups is not null;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (IsInitialized)
            return;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (IsInitialized)
                return;

            var duplicate = _providers
                .GroupBy(p => p.LookupName, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(g => g.Count() > 1);
            if (duplicate is not null)
                throw new InvalidOperationException($"Multiple lookup providers are registered for lookup '{duplicate.Key}'.");

            _lookups = Merge(new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase),
                await LoadAsync(_providers, cancellationToken).ConfigureAwait(false));
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RefreshAsync(string? lookupName = null, CancellationToken cancellationToken = default)
    {
        if (!IsInitialized)
        {
            await InitializeAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        ILookupProvider[] targets = _providers;
        if (lookupName is not null)
        {
            var provider = _providers.FirstOrDefault(p => string.Equals(p.LookupName, lookupName, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"No lookup provider is registered for lookup '{lookupName}'.", nameof(lookupName));
            targets = [provider];
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loaded = await LoadAsync(targets, cancellationToken).ConfigureAwait(false);
            _lookups = Merge(_lookups!, loaded);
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

        if(!IsInitialized)
            throw new InvalidOperationException(
                "LookupCatalog is not initialized. Call InitializeAsync (done automatically at startup when using AddJsonToLLM in a generic host).");

        if (! _lookups!.TryGetValue(lookupName, out var entry))
            return null;

        entry = ReloadIfExpired(lookupName, entry);

        return entry.Data.TryGetValue(key, out var value) ? value : null;
    }

    /// <summary>
    /// Returns fresh data when <paramref name="entry"/> has expired: the first reader reloads (blocking) while the
    /// other readers of the same lookup wait for that single reload. If the reload fails, the stale entry is returned
    /// and no new attempt is made until one interval has passed.
    /// </summary>
    private Entry ReloadIfExpired(string lookupName, Entry entry)
    {
        // No refresh interval means the data never goes stale.
        if (entry.RefreshInterval is not { } interval || interval <= TimeSpan.Zero)
            return entry;
        // The data is still fresh.
        var now = _time.GetUtcNow();
        if (now - entry.LoadedAt < interval)
            return entry;

        // The reload fails in last attempt, the stale entry is returned and no new attempt is made until one interval has passed.
        var state = _refreshStates.GetOrAdd(lookupName, _ => new RefreshState());
        if (now.UtcTicks < Volatile.Read(ref state.NextAttemptTicks))
            return entry;

        state.Gate.Wait();
        try
        {
            // Someone else may have reloaded (or failed) while we were waiting.
            var current = _lookups!.TryGetValue(lookupName, out var latest) ? latest : entry;
            now = _time.GetUtcNow();
            if (now - current.LoadedAt < interval || now.UtcTicks < Volatile.Read(ref state.NextAttemptTicks))
                return current;

            try
            {
                // Task.Run keeps the blocking wait from deadlocking on a captured synchronization context.
                Task.Run(() => RefreshAsync(lookupName)).GetAwaiter().GetResult();
                return _lookups!.TryGetValue(lookupName, out latest) ? latest : current;
            }
            catch (Exception ex)
            {
                Volatile.Write(ref state.NextAttemptTicks, (now + interval).UtcTicks);
                _logger.LogWarning(ex, "Refresh of lookup '{LookupName}' failed; serving the previous data until the next attempt.", lookupName);
                return current;
            }
        }
        finally
        {
            state.Gate.Release();
        }
    }

    private Dictionary<string, Entry> Merge(
        Dictionary<string, Entry> current,
        (string Name, Dictionary<string, string> Data, TimeSpan? Interval)[] loaded)
    {
        var loadedAt = _time.GetUtcNow();
        var next = new Dictionary<string, Entry>(current, StringComparer.OrdinalIgnoreCase);
        foreach (var (name, data, interval) in loaded)
            next[name] = new Entry(data, loadedAt, interval);
        return next;
    }

    private static Task<(string Name, Dictionary<string, string> Data, TimeSpan? Interval)[]> LoadAsync(
        IEnumerable<ILookupProvider> providers, CancellationToken ct) =>
        Task.WhenAll(providers.Select(async p =>
        {
            if (string.IsNullOrWhiteSpace(p.LookupName))
                throw new InvalidOperationException($"{p.GetType().Name} has an empty LookupName.");

            var data = await p.GetLookupAsync(ct).ConfigureAwait(false)
                ?? throw new InvalidOperationException($"Lookup provider '{p.LookupName}' returned null.");

            return (p.LookupName, new Dictionary<string, string>(data, StringComparer.Ordinal), p.RefreshInterval);
        }));
}
