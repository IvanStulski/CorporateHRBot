using Azure.AI.OpenAI;
using CorporateHRBot.Entities;
using CorporateHRBot.Options;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using OpenAI.Chat;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CorporateHRBot.Services;

public interface IModelEvaluatorToolService
{
    Task<string> GetDeploymentNameByComplexity(string input, CancellationToken token);
}

public sealed class ModelEvaluatorToolService : IModelEvaluatorToolService
{
    private const int AbsoluteExpirationRelativeToNow = 12;
    private const int RedisSlidingExpiration = 2;
    private const string EvaluateModelComplexityToolName = "EvaluateModelComplexity";

    private readonly AzureOpenAIClient _azureOpenAIClient;
    private readonly IOptions<AIRequestsOptions> _azureOpenAIOptions;
    private readonly ILogger<ModelEvaluatorToolService> _logger;
    private readonly IResilientChatClientExecutor _resilientChatClientExecutor;
    private readonly IDistributedCache _cache;

    public ModelEvaluatorToolService(
        AzureOpenAIClient azureOpenAIClient,
        IOptions<AIRequestsOptions> azureOpenAIOptions,
        ILogger<ModelEvaluatorToolService> logger,
        IResilientChatClientExecutor resilientChatClientExecutor,
        IDistributedCache cache)
    {
        _azureOpenAIClient = azureOpenAIClient;
        _azureOpenAIOptions = azureOpenAIOptions;
        _logger = logger;
        _resilientChatClientExecutor = resilientChatClientExecutor;
        _cache = cache;
    }

    public async Task<string> GetDeploymentNameByComplexity(string input, CancellationToken token)
    {
        var complexity = await GetRequestComplexity(input, token);
        
        return complexity switch
        {
            Complexity.Low => _azureOpenAIOptions.Value.LowComplexityModel,
            Complexity.Middle => _azureOpenAIOptions.Value.MiddleComplexityModel,
            Complexity.High => _azureOpenAIOptions.Value.HighComplexityModel,
            _ => _azureOpenAIOptions.Value.LowComplexityModel
        };
    }

    private async Task<Complexity> GetRequestComplexity(
    string input,
    CancellationToken cancellationToken)
    {
        var cacheKey = CreateComplexityCacheKey(input);

        try
        {
            string? cachedValue = await _cache.GetStringAsync(
                cacheKey,
                cancellationToken);

            if (!string.IsNullOrWhiteSpace(cachedValue) &&
                Enum.TryParse(
                    cachedValue,
                    ignoreCase: true,
                    out Complexity cachedComplexity))
            {
                return cachedComplexity;
            }
        }
        catch (Exception exception)
        {
            _logger.LogWarning("Redis does't works at time {Timestamp}. Input: {input}. {exception}", DateTime.UtcNow, input, exception.Message);
        }

        var chatClient = _azureOpenAIClient.GetChatClient(
            _azureOpenAIOptions.Value.BaseEvaluateModel);

        var conversation = new List<ChatMessage>
        {
            new SystemChatMessage("""
                Use the EvaluateModelComplexity tool exactly once.

                Pass the user request as the input argument.
                Do not determine complexity yourself.
                """),

            new UserChatMessage(input)
        };

        var evaluateComplexityTool = ChatTool.CreateFunctionTool(
            functionName: EvaluateModelComplexityToolName,
            functionDescription: """
            Evaluates a input and returns its complexity:
            0 = low, 1 = middle, 2 = high.
            """,
            functionParameters: BinaryData.FromString("""
            {
              "type": "object",
              "properties": {
                "input": {
                  "type": "string",
                  "description": "The user input to evaluate."
                }
              },
              "required": ["input"],
              "additionalProperties": false
            }
            """));

        var options = new ChatCompletionOptions
        {
            Temperature = 0.0f,
            Tools = { evaluateComplexityTool }
        };

        try
        {
            var response = await _resilientChatClientExecutor.CompleteChatAsync(
                _azureOpenAIOptions.Value.BaseEvaluateModel,
                conversation,
                options,
                cancellationToken: cancellationToken);

            if (response.Value.FinishReason != ChatFinishReason.ToolCalls)
            {
                return await EvaluateModelComplexityToolAsync(
                    input,
                    cacheKey,
                    cancellationToken);
            }

            foreach (ChatToolCall toolCall in response.Value.ToolCalls)
            {
                if (toolCall.FunctionName != EvaluateModelComplexityToolName)
                {
                    continue;
                }

                using JsonDocument document = JsonDocument.Parse(
                    toolCall.FunctionArguments);

                string prompt = document.RootElement.TryGetProperty("input", out var promptElement)
                        ? promptElement.GetString() ?? input
                        : input;

                return await EvaluateModelComplexityToolAsync(
                    prompt,
                    cacheKey,
                    cancellationToken);
            }

            return Complexity.Middle;
        }
        catch (Exception exception)
        {
            _logger.LogWarning("Problem with Redis or AI tools encountered at time. Input: {input}. {exception}", input, exception.Message);
            return Complexity.Middle;
        }
    }

    private async Task<Complexity> EvaluateModelComplexityToolAsync(
    string prompt,
    string cacheKey,
    CancellationToken cancellationToken)
    {
        var complexity = await EvaluateComplexityByAiAsync(
            prompt,
            cancellationToken);

        try
        {
            await _cache.SetStringAsync(
                cacheKey,
                complexity.ToString(),
                new DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(AbsoluteExpirationRelativeToNow),
                    SlidingExpiration = TimeSpan.FromHours(RedisSlidingExpiration)
                },
                cancellationToken);
        }
        catch (Exception exception)
        {
            _logger.LogWarning("Problem with Redis or AI tools encountered at time. Input: {prompt}. {exception}", prompt, exception.Message);
        }

        return complexity;
    }

    private async Task<Complexity> EvaluateComplexityByAiAsync(
    string prompt,
    CancellationToken cancellationToken)
    {
        ChatClient chatClient = _azureOpenAIClient.GetChatClient(
            _azureOpenAIOptions.Value.BaseEvaluateModel);

        var messages = new List<ChatMessage>
        {
            new SystemChatMessage("""
                Evaluate the complexity of the user request.

                Return JSON only, without Markdown or explanation.

                Valid values:
                {"complexity": 0} - low complexity.
                {"complexity": 1} - middle complexity.
                {"complexity": 2} - high complexity.
                """),

            new UserChatMessage(prompt)
        };

        var options = new ChatCompletionOptions
        {
            ResponseFormat = ChatResponseFormat.CreateJsonObjectFormat(),
            Temperature = 0.0f,
            MaxOutputTokenCount = 20
        };

        try
        {
            var response = await _resilientChatClientExecutor.CompleteChatAsync(
                _azureOpenAIOptions.Value.BaseEvaluateModel,
                messages,
                options,
                cancellationToken: cancellationToken);

            string jsonResponse = response.Value.Content[0].Text.Trim();

            using JsonDocument document = JsonDocument.Parse(jsonResponse);

            if (!document.RootElement.TryGetProperty(
                    "complexity",
                    out JsonElement complexityElement))
            {
                return Complexity.Middle;
            }

            int complexityValue = complexityElement.ValueKind switch
            {
                JsonValueKind.Number => complexityElement.GetInt32(),
                JsonValueKind.String when int.TryParse(
                    complexityElement.GetString(),
                    out int parsedComplexity) => parsedComplexity,

                _ => 1
            };

            return complexityValue switch
            {
                0 => Complexity.Low,
                1 => Complexity.Middle,
                2 => Complexity.High,
                _ => Complexity.Middle
            };
        }
        catch (Exception exception)
        {
            _logger.LogWarning("Problem with Redis or AI tools encountered at time. Input: {prompt}. {exception}", prompt, exception.Message);
            return Complexity.Middle;
        }
    }

    private static string CreateComplexityCacheKey(string input)
    {
        string normalizedInput = input
            .Trim()
            .ToLowerInvariant()
            .Replace("\r\n", "\n")
            .Replace("\n", " ");

        byte[] hash = SHA256.HashData(
            Encoding.UTF8.GetBytes(normalizedInput));

        return $"complexity:{Convert.ToHexString(hash)}";
    }
}