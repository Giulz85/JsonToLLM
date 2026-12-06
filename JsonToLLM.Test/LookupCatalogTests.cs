using JsonToLLM.Abstractions.Expressions;
using JsonToLLM.Expressions;
using Xunit;

namespace JsonToLLM.Test;

public class LookupCatalogTests
{
    private sealed class FakeProvider(string name, Func<CancellationToken, Task<IReadOnlyDictionary<string, string>>> load) : ILookupProvider
    {
        public int Calls;
        public string LookupName { get; } = name;

        public Task<IReadOnlyDictionary<string, string>> GetLookupAsync(CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref Calls);
            return load(cancellationToken);
        }
    }

    private static FakeProvider Static(string name, params (string Key, string Value)[] items) =>
        new(name, _ => Task.FromResult<IReadOnlyDictionary<string, string>>(items.ToDictionary(i => i.Key, i => i.Value)));

    [Fact]
    public async Task GetLookupValue_ReturnsValue_ForKnownLookupAndKey()
    {
        var catalog = new LookupCatalog([Static("payment", ("DC", "Debit card"))]);
        await catalog.InitializeAsync();

        Assert.True(catalog.IsInitialized);
        Assert.Equal("Debit card", catalog.GetLookupValue("payment", "DC"));
        Assert.Equal("Debit card", catalog.GetLookupValue("PAYMENT", "DC")); // name is case-insensitive
        Assert.Null(catalog.GetLookupValue("payment", "dc"));                // key is exact
        Assert.Null(catalog.GetLookupValue("payment", "XX"));
        Assert.Null(catalog.GetLookupValue("unknown", "DC"));
    }

    [Fact]
    public void GetLookupValue_BeforeInitialize_Throws()
    {
        var catalog = new LookupCatalog([Static("payment")]);

        Assert.False(catalog.IsInitialized);
        Assert.Throws<InvalidOperationException>(() => catalog.GetLookupValue("payment", "DC"));
    }

    [Fact]
    public async Task InitializeAsync_LoadsProvidersOnlyOnce_EvenWhenCalledConcurrently()
    {
        var provider = Static("payment", ("DC", "Debit card"));
        var catalog = new LookupCatalog([provider]);

        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => catalog.InitializeAsync()));
        await catalog.InitializeAsync();

        Assert.Equal(1, provider.Calls);
    }

    [Fact]
    public async Task InitializeAsync_AfterFailure_Retries()
    {
        var attempts = 0;
        var provider = new FakeProvider("flaky", _ =>
            ++attempts == 1
                ? throw new IOException("transient")
                : Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string> { ["a"] = "b" }));
        var catalog = new LookupCatalog([provider]);

        await Assert.ThrowsAsync<IOException>(() => catalog.InitializeAsync());
        Assert.False(catalog.IsInitialized);

        await catalog.InitializeAsync();
        Assert.Equal("b", catalog.GetLookupValue("flaky", "a"));
    }

    [Fact]
    public async Task InitializeAsync_DuplicateLookupNames_Throws()
    {
        var catalog = new LookupCatalog([Static("payment"), Static("PAYMENT")]);

        await Assert.ThrowsAsync<InvalidOperationException>(() => catalog.InitializeAsync());
    }

    [Fact]
    public async Task InitializeAsync_PassesCancellationToken_AndHonoursIt()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var catalog = new LookupCatalog([Static("payment")]);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => catalog.InitializeAsync(cts.Token));
    }

    [Fact]
    public async Task InitializeAsync_WithNoProviders_Succeeds()
    {
        var catalog = new LookupCatalog([]);
        await catalog.InitializeAsync();

        Assert.True(catalog.IsInitialized);
        Assert.Null(catalog.GetLookupValue("any", "key"));
    }
}
