using JsonToLLM.Abstractions.Expressions;
using JsonToLLM.Expressions;
using JsonToLLM.Model;
using Newtonsoft.Json.Linq;

namespace JsonToLLM.Test;

public class LookupExpressionTests
{
    private sealed class StaticProvider(string name, Dictionary<string, string> data) : ILookupProvider
    {
        public string LookupName { get; } = name;
        public Task<IReadOnlyDictionary<string, string>> GetLookupAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(data);
    }

    private static async Task<ExpressionEngine> CreateEngineAsync()
    {
        var catalog = new LookupCatalog([new StaticProvider("payment", new() { ["DC"] = "Debit card", ["CC"] = "Credit card" })]);
        await catalog.InitializeAsync();
        return new ExpressionEngine(catalog);
    }

    private static JToken Evaluate(ExpressionEngine engine, string expression, JObject? local = null) =>
        engine.Evaluate(new JValue(expression), TemplateContext.Create(new JObject(), local ?? new JObject()));

    [Theory]
    [InlineData("@lookup(payment,DC,unknown)", "Debit card")]
    [InlineData("@lookup(payment, CC, unknown)", "Credit card")]
    [InlineData("@lookup(PAYMENT, DC, unknown)", "Debit card")]
    [InlineData("@lookup(payment, XX, default value)", "default value")]
    [InlineData("@lookup(missing, DC, default value)", "default value")]
    [InlineData("@lookup(payment, XX, `a b`)", "a b")]
    [InlineData("@lookup(payment, XX)", "null")]
    public async Task Lookup_ResolvesValueOrDefault(string expression, string expected)
    {
        var engine = await CreateEngineAsync();

        Assert.Equal(expected, Evaluate(engine, expression).ToString());
    }

    [Theory]
    [InlineData("DC", "Debit card")]
    [InlineData("ZZ", "default value")]
    public async Task Lookup_KeyFromNestedValueFunction(string method, string expected)
    {
        var engine = await CreateEngineAsync();
        var local = new JObject { ["method"] = method };

        Assert.Equal(expected, Evaluate(engine, "@lookup(payment, @value(method), default value)", local).ToString());
    }

    [Fact]
    public async Task Lookup_MissingKeyInContext_UsesDefault()
    {
        var engine = await CreateEngineAsync();

        Assert.Equal("default value", Evaluate(engine, "@lookup(payment, @value(method), default value)").ToString());
    }

    [Fact]
    public async Task Lookup_ComposesWithOtherText()
    {
        var engine = await CreateEngineAsync();

        Assert.Equal("Paid by Debit card", Evaluate(engine, "Paid by @lookup(payment, DC, n/a)").ToString());
    }

    [Fact]
    public void Lookup_WithoutCatalog_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => Evaluate(new ExpressionEngine(), "@lookup(payment, DC, x)"));
    }

    [Theory]
    [InlineData("DC", "Depit Card")]
    [InlineData("ZZ", "n/a")]
    public void Lookup_WithoutCatalogAndLookupFunction_Throws(string method, string expected)
    {
        var engine = new ExpressionEngine();
        var local = new JObject { ["DC"] = "Depit Card" };

        Assert.Equal($"Paid by {expected}", Evaluate(engine, $"Paid by @value({method}, n/a)", local).ToString());
    }

    [Fact]
    public async Task Lookup_WrongParameterCount_Throws()
    {
        var engine = await CreateEngineAsync();

        Assert.Throws<ArgumentException>(() => Evaluate(engine, "@lookup(payment)"));
        Assert.Throws<ArgumentException>(() => Evaluate(engine, "@lookup(a,b,c,d)"));
    }

    [Fact]
    public void Lookup_CatalogNotInitialized_Throws()
    {
        var engine = new ExpressionEngine(new LookupCatalog([]));

        Assert.Throws<InvalidOperationException>(() => Evaluate(engine, "@lookup(payment, DC, x)"));
    }
}
