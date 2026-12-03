using Azure;
using Azure.AI.OpenAI;
using Azure.Core;
using CorporateHRBot.Helpers;
using CorporateHRBot.Infrastructure;
using CorporateHRBot.Options;
using CorporateHRBot.Services;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using OpenAI.Chat;

namespace CorporateHRBot.Extensions;

public static class ServicesExtensions
{
    public static void AddCustomService(this IServiceCollection services, ConfigurationManager configuration)
    {
        services.AddStackExchangeRedisCache(options =>
        {
            var redisSection = configuration.GetSection("Redis");

            options.Configuration = redisSection["Endpoint"]
                ?? throw new InvalidOperationException("Redis:ConnectionString is missing.");

            options.InstanceName = redisSection["Name"]
                ?? "CorporateHRBot:";
        });
        services.Decorate<IDistributedCache, ResilientDistributedCache>();
        
        services.AddTransient(provider =>
        {
            var options = provider
                .GetRequiredService<IOptions<AzureOpenAIOptions>>()
                .Value;
            return new AzureOpenAIClient(
                new Uri(options.Endpoint),
                new AzureKeyCredential(options.ApiKey));
        });
        services.AddTransient<IResilientChatClientExecutor, ResilientChatClientExecutor>();
        services.AddTransient<IUnitOfWork, UnitOfWork>();
        services.AddTransient<IModelEvaluatorToolService, ModelEvaluatorToolService>();
        services.AddTransient<IHrRagService, HrRagService>();
        services.AddTransient<IDocumentService, DocumentService>();
        services
            .AddMcpServer()
            .WithHttpTransport()
            .WithToolsFromAssembly();
    }
}
