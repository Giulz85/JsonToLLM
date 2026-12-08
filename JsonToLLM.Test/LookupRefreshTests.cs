using JsonToLLM.Abstractions.Expressions;
using JsonToLLM.Services;

namespace JsonToLLM.Test;

public class LookupRefreshTests
{
    private sealed class MutableProvider(string name, string initialValue, TimeSpan? refreshInterval = null) : ILookupProvider
    {
        public string LookupName { get; } = name;
        public TimeSpan? RefreshInterval { get; } = refreshInterval;
        public string Value = initialValue;
        public bool Fail;
        public int Calls;

        public Task<IReadOnlyDictionary<string, string>> GetLookupAsync(CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref Calls);
            if (Fail) throw new IOException("source down");
            return Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string> { ["k"] = Value });
        }
    }

    [Fact]
    public async Task RefreshAsync_ByName_ReloadsOnlyThatLookup()
    {
        var a = new MutableProvider("a", "a1");
        var b = new MutableProvider("b", "b1");
        var catalog = new LookupCatalog([a, b]);
        await catalog.InitializeAsync();

        a.Value = "a2"; b.Value = "b2";
        await catalog.RefreshAsync("A"); // case-insensitive

        Assert.Equal("a2", catalog.GetLookupValue("a", "k"));
        Assert.Equal("b1", catalog.GetLookupValue("b", "k"));
        Assert.Equal(2, a.Calls);
        Assert.Equal(1, b.Calls);
    }

    [Fact]
    public async Task RefreshAsync_All_ReloadsEveryLookup()
    {
        var a = new MutableProvider("a", "a1");
        var b = new MutableProvider("b", "b1");
        var catalog = new LookupCatalog([a, b]);
        await catalog.InitializeAsync();

        a.Value = "a2"; b.Value = "b2";
        await catalog.RefreshAsync();

        Assert.Equal("a2", catalog.GetLookupValue("a", "k"));
        Assert.Equal("b2", catalog.GetLookupValue("b", "k"));
    }

    [Fact]
    public async Task RefreshAsync_OnFailure_Throws_AndKeepsPreviousData()
    {
        var a = new MutableProvider("a", "a1");
        var catalog = new LookupCatalog([a]);
        await catalog.InitializeAsync();

        a.Value = "a2"; a.Fail = true;
        await Assert.ThrowsAsync<IOException>(() => catalog.RefreshAsync("a"));

        Assert.True(catalog.IsInitialized);
        Assert.Equal("a1", catalog.GetLookupValue("a", "k"));
    }

    [Fact]
    public async Task RefreshAll_IsAllOrNothing()
    {
        var a = new MutableProvider("a", "a1");
        var b = new MutableProvider("b", "b1");
        var catalog = new LookupCatalog([a, b]);
        await catalog.InitializeAsync();

        a.Value = "a2"; b.Fail = true;
        await Assert.ThrowsAsync<IOException>(() => catalog.RefreshAsync());

        Assert.Equal("a1", catalog.GetLookupValue("a", "k"));
        Assert.Equal("b1", catalog.GetLookupValue("b", "k"));
    }

    [Fact]
    public async Task RefreshAsync_UnknownLookup_Throws()
    {
        var catalog = new LookupCatalog([new MutableProvider("a", "a1")]);
        await catalog.InitializeAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => catalog.RefreshAsync("nope"));
    }

    [Fact]
    public async Task RefreshAsync_BeforeInitialize_Initializes()
    {
        var catalog = new LookupCatalog([new MutableProvider("a", "a1")]);

        Assert.False(catalog.IsInitialized);

        await catalog.RefreshAsync("a");

        Assert.True(catalog.IsInitialized);
        Assert.Equal("a1", catalog.GetLookupValue("a", "k"));
    }

    private sealed class ManualTime : TimeProvider
    {
        private long _ticks = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).UtcTicks;
        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _ticks), TimeSpan.Zero);
        public void Advance(TimeSpan by) => Interlocked.Add(ref _ticks, by.Ticks);
    }

    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    [Fact]
    public async Task Read_WhileFresh_DoesNotRefresh()
    {
        var time = new ManualTime();
        var p = new MutableProvider("a", "v1", Interval);
        var catalog = new LookupCatalog([p], timeProvider: time);
        await catalog.InitializeAsync();

        p.Value = "v2";
        time.Advance(Interval - TimeSpan.FromSeconds(1));
        Assert.Equal("v1", catalog.GetLookupValue("a", "k"));
        await Task.Delay(100);

        Assert.Equal(1, p.Calls);
        Assert.Equal("v1", catalog.GetLookupValue("a", "k"));
    }

    [Fact]
    public async Task Read_WhenExpired_ReloadsFirst_AndReturnsFreshValue()
    {
        var time = new ManualTime();
        var p = new MutableProvider("a", "v1", Interval);
        var catalog = new LookupCatalog([p], timeProvider: time);
        await catalog.InitializeAsync();

        p.Value = "v2";
        time.Advance(Interval);

        Assert.Equal("v2", catalog.GetLookupValue("a", "k")); // fresh value on the very first read
        Assert.Equal(2, p.Calls);

        // freshly loaded again: no further reload until another interval passes
        Assert.Equal("v2", catalog.GetLookupValue("a", "k"));
        Assert.Equal(2, p.Calls);
    }

    [Fact]
    public async Task Read_WithoutInterval_NeverRefreshes()
    {
        var time = new ManualTime();
        var p = new MutableProvider("a", "v1");
        var catalog = new LookupCatalog([p], timeProvider: time);
        await catalog.InitializeAsync();

        p.Value = "v2";
        time.Advance(TimeSpan.FromDays(365));

        Assert.Equal("v1", catalog.GetLookupValue("a", "k"));
        Assert.Equal(1, p.Calls);
    }

    [Fact]
    public async Task ConcurrentExpiredReads_ShareASingleReload_AndAllSeeFreshValue()
    {
        var time = new ManualTime();
        var p = new MutableProvider("a", "v1", Interval);
        var catalog = new LookupCatalog([p], timeProvider: time);
        await catalog.InitializeAsync();

        p.Value = "v2";
        time.Advance(Interval);
        var results = new string?[200];
        Parallel.For(0, results.Length, i => results[i] = catalog.GetLookupValue("a", "k"));

        Assert.All(results, r => Assert.Equal("v2", r));
        Assert.Equal(2, p.Calls);
    }

    [Fact]
    public async Task FailedReload_ServesStaleData_AndRetriesOncePerInterval_UntilItSucceeds()
    {
        var time = new ManualTime();
        var p = new MutableProvider("a", "v1", Interval);
        var catalog = new LookupCatalog([p], timeProvider: time);
        await catalog.InitializeAsync();

        p.Fail = true; p.Value = "v2";
        time.Advance(Interval);
        Assert.Equal("v1", catalog.GetLookupValue("a", "k")); // reload failed -> stale data
        Assert.Equal(2, p.Calls);

        // still expired, but the failed attempt backs off for one interval: many reads, no new attempts
        for (var i = 0; i < 50; i++) Assert.Equal("v1", catalog.GetLookupValue("a", "k"));
        Assert.Equal(2, p.Calls);

        // next attempt fails again -> still stale
        time.Advance(Interval);
        Assert.Equal("v1", catalog.GetLookupValue("a", "k"));
        Assert.Equal(3, p.Calls);

        // source recovers -> next attempt succeeds and fresh data is served
        p.Fail = false;
        time.Advance(Interval);
        Assert.Equal("v2", catalog.GetLookupValue("a", "k"));
        Assert.Equal(4, p.Calls);
    }

    private sealed class SlowProvider(string name) : ILookupProvider
    {
        private int _running;
        public int MaxConcurrent;
        public int Calls;
        public string LookupName { get; } = name;

        public async Task<IReadOnlyDictionary<string, string>> GetLookupAsync(CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref Calls);
            var running = Interlocked.Increment(ref _running);
            InterlockedMax(ref MaxConcurrent, running);
            await Task.Delay(30, cancellationToken);
            Interlocked.Decrement(ref _running);
            return new Dictionary<string, string> { ["k"] = "v" };
        }

        private static void InterlockedMax(ref int target, int value)
        {
            int current;
            while (value > (current = Volatile.Read(ref target)) &&
                   Interlocked.CompareExchange(ref target, value, current) != current) { }
        }
    }

    [Fact]
    public async Task ConcurrentRefreshAll_NeverCallsTheSameProviderInParallel()
    {
        var a = new SlowProvider("a");
        var b = new SlowProvider("b");
        var catalog = new LookupCatalog([a, b]);
        await catalog.InitializeAsync();

        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => catalog.RefreshAsync()));

        Assert.Equal(1, a.MaxConcurrent);
        Assert.Equal(1, b.MaxConcurrent);
        Assert.Equal(11, a.Calls); // initial load + 10 refreshes, one after the other
    }
}
