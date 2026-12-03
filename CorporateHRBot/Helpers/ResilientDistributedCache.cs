using Microsoft.Extensions.Caching.Distributed;
using Polly;
using Polly.Retry;
using Polly.Timeout;

namespace CorporateHRBot.Helpers;

public sealed class ResilientDistributedCache : IDistributedCache
{
    private readonly IDistributedCache _innerCache;
    private readonly ResiliencePipeline _resiliencePipeline;
    private readonly ILogger<ResilientDistributedCache> _logger;

    public ResilientDistributedCache(
        IDistributedCache innerCache,
        ILogger<ResilientDistributedCache> logger)
    {
        _innerCache = innerCache;
        _logger = logger;

        _resiliencePipeline = new ResiliencePipelineBuilder()
            .AddTimeout(new TimeoutStrategyOptions
            {
                Timeout = TimeSpan.FromSeconds(3)
            })
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = 3,
                Delay = TimeSpan.FromSeconds(1),
                BackoffType = DelayBackoffType.Exponential,
                ShouldHandle = new PredicateBuilder()
                    .Handle<TimeoutRejectedException>()
                    .Handle<StackExchange.Redis.RedisConnectionException>()
                    .Handle<StackExchange.Redis.RedisTimeoutException>()
                    .Handle<System.Net.Sockets.SocketException>(),
                OnRetry = args =>
                {
                    _logger.LogWarning(
                        "Redis operation failed. Attempt: {Attempt}. Retrying in {Delay}ms...",
                        args.AttemptNumber,
                        args.RetryDelay.TotalMilliseconds);

                    return ValueTask.CompletedTask;
                }
            })
            .Build();
    }

    public byte[]? Get(string key)
    {
        try
        {
            return _resiliencePipeline.Execute(() => _innerCache.Get(key));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis Get failed after retries. Returning null (Cache Miss / Fallback).");
            return null;
        }
    }

    public async Task<byte[]?> GetAsync(string key, CancellationToken token = default)
    {
        try
        {
            return await _resiliencePipeline.ExecuteAsync(
                async cancellationToken => await _innerCache.GetAsync(key, cancellationToken),
                token);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis GetAsync failed after retries. Returning null (Cache Miss / Fallback).");
            return null;
        }
    }

    public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
    {
        try
        {
            _resiliencePipeline.Execute(() => _innerCache.Set(key, value, options));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis Set failed after retries. Skipping cache write.");
        }
    }

    public async Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
    {
        try
        {
            await _resiliencePipeline.ExecuteAsync(
                async cancellationToken => await _innerCache.SetAsync(key, value, options, cancellationToken),
                token);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis SetAsync failed after retries. Skipping cache write.");
        }
    }

    public void Refresh(string key)
    {
        try
        {
            _resiliencePipeline.Execute(() => _innerCache.Refresh(key));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis Refresh failed after retries.");
        }
    }

    public async Task RefreshAsync(string key, CancellationToken token = default)
    {
        try
        {
            await _resiliencePipeline.ExecuteAsync(
                async cancellationToken => await _innerCache.RefreshAsync(key, cancellationToken),
                token);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis RefreshAsync failed after retries.");
        }
    }

    public void Remove(string key)
    {
        try
        {
            _resiliencePipeline.Execute(() => _innerCache.Remove(key));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis Remove failed after retries.");
        }
    }

    public async Task RemoveAsync(string key, CancellationToken token = default)
    {
        try
        {
            await _resiliencePipeline.ExecuteAsync(
                async cancellationToken => await _innerCache.RemoveAsync(key, cancellationToken),
                token);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis RemoveAsync failed after retries.");
        }
    }
}
