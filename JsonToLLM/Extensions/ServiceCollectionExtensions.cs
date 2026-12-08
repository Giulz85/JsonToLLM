using JsonToLLM.Abstractions.Expressions;
using JsonToLLM.Services;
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

            services.TryAddSingleton<ILookupCatalog, LookupCatalog>();
            services.AddHostedService<LookupCatalogInitializer>();

            return services;
        }

        public static IServiceCollection AddLookupProvider<T>(this IServiceCollection services) where T : class, ILookupProvider
        {
            services.TryAddEnumerable(ServiceDescriptor.Singleton<ILookupProvider, T>());
            return services;
        }
    }
}
