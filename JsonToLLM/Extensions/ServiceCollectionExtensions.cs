using JsonToLLM.Abstractions.Expressions;
using JsonToLLM.Expressions;
using JsonToLLM.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace JsonToLLM.Extensions
{
    public static class ServiceCollectionExtensions
    {
        private const string JsonToLLMSectionName = "JsonToLLM";

        public static IServiceCollection AddJsonToLLM(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<JsonToLLMSettings>(configuration.GetSection(JsonToLLMSectionName));

            services.TryAdd(ServiceDescriptor.Transient<IExpressionEngine, ExpressionEngine>());
            services.TryAdd(ServiceDescriptor.Transient<ITemplateEngine, TemplateEngine>());
            services.TryAdd(ServiceDescriptor.Transient<IFactoryOperator, FactoryOperator>());

            // Lookups: register ILookupProvider implementations; the catalog is loaded once at host startup.
            services.TryAddSingleton<ILookupCatalog, LookupCatalog>();
            services.AddHostedService<LookupCatalogInitializer>();

            return services;
        }

       
    }
}
