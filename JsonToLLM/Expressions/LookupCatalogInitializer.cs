using JsonToLLM.Abstractions.Expressions;
using Microsoft.Extensions.Hosting;

namespace JsonToLLM.Expressions;

/// <summary>Loads the <see cref="ILookupCatalog"/> when the host starts, so startup fails fast if a lookup can't be loaded.</summary>
internal sealed class LookupCatalogInitializer(ILookupCatalog catalog) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => catalog.InitializeAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
