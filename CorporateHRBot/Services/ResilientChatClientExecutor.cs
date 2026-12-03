using Azure.AI.OpenAI;
using OpenAI.Chat;
using Polly;
using Polly.Retry;
using Polly.Timeout;
using System.ClientModel;

namespace CorporateHRBot.Services;

public interface IResilientChatClientExecutor
{
    Task<ClientResult<ChatCompletion>> CompleteChatAsync(string deploymentName,
        IEnumerable<ChatMessage> messages,
        ChatCompletionOptions? options = null,
        CancellationToken cancellationToken = default);
}

public sealed class ResilientChatClientExecutor : IResilientChatClientExecutor
{
    private readonly AzureOpenAIClient _azureOpenAIClient;
    private readonly ILogger<ResilientChatClientExecutor> _logger;


    public ResilientChatClientExecutor(AzureOpenAIClient azureOpenAIClient, ILogger<ResilientChatClientExecutor> logger)
    {
        _azureOpenAIClient = azureOpenAIClient;
        _logger = logger;
    }

    public async Task<ClientResult<ChatCompletion>> CompleteChatAsync(string deploymentName, 
        IEnumerable<ChatMessage> messages,
        ChatCompletionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var chatClient = _azureOpenAIClient.GetChatClient(deploymentName);
        var pipeline = GetOpenAiResiliencePipeline();

        return await pipeline.ExecuteAsync(
            async token => await chatClient.CompleteChatAsync(messages, options, token),
            cancellationToken);
    }

    private ResiliencePipeline GetOpenAiResiliencePipeline()
    {
        return new ResiliencePipelineBuilder()
            .AddTimeout(new TimeoutStrategyOptions
            {
                Timeout = TimeSpan.FromSeconds(45)
            })
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = 3,
                Delay = TimeSpan.FromSeconds(2),
                BackoffType = DelayBackoffType.Exponential,
                ShouldHandle = new PredicateBuilder()
                    .Handle<TimeoutRejectedException>()
                    .Handle<System.ClientModel.ClientResultException>(ex =>
                        ex.Status == 429 || (ex.Status >= 500 && ex.Status < 600)),
                OnRetry = args =>
                {
                    _logger.LogWarning(
                        "Azure OpenAI request failed. Attempt: {Attempt}. Retrying in {Delay}ms...",
                        args.AttemptNumber,
                        args.RetryDelay.TotalMilliseconds);

                    return ValueTask.CompletedTask;
                }
            })
            .Build();
    }
}
