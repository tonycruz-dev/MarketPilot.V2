using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace MarketPilot.Api.Providers;

public sealed class ProviderSnapshotCache(IMemoryCache memoryCache, ILogger<ProviderSnapshotCache> logger)
{
    private static readonly TimeSpan FreshFor = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan RetainFor = TimeSpan.FromMinutes(10);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.Ordinal);

    public async Task<ProviderEnvelope<T>> GetAsync<T>(
        string key,
        string provider,
        string source,
        string? currency,
        bool refresh,
        CancellationToken cancellationToken,
        Func<CancellationToken, Task<T>> retrieve)
    {
        var now = DateTimeOffset.UtcNow;
        if (TryGet<T>(key, out var cached) && !refresh && now - cached.RetrievedAtUtc < FreshFor)
            return new(provider, source, "Available", currency, now, cached.RetrievedAtUtc, true, false, [], null, cached.Data);

        var gate = _locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            now = DateTimeOffset.UtcNow;
            if (TryGet<T>(key, out cached) && !refresh && now - cached.RetrievedAtUtc < FreshFor)
                return new(provider, source, "Available", currency, now, cached.RetrievedAtUtc, true, false, [], null, cached.Data);

            try
            {
                var data = await retrieve(cancellationToken);
                var entry = new CacheEntry<T>(data, DateTimeOffset.UtcNow);
                memoryCache.Set(key, entry, RetainFor);
                return new(provider, source, "Available", currency, entry.RetrievedAtUtc, entry.RetrievedAtUtc, false, false, [], null, data);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                var statusCode = (exception as ProviderCallException)?.StatusCode;
                logger.LogWarning("Read-only provider refresh failed. Provider={Provider}; HttpStatus={HttpStatus}; ErrorType={ErrorType}",
                    provider, statusCode, exception.GetType().Name);
                var safeError = statusCode is { } status ? $"Provider returned HTTP {status}." : "Provider data is temporarily unavailable.";
                if (TryGet<T>(key, out cached))
                    return new(provider, source, "Stale", currency, DateTimeOffset.UtcNow, cached.RetrievedAtUtc, true, true, [], safeError, cached.Data);
                return new(provider, source, "Unavailable", currency, DateTimeOffset.UtcNow, null, false, false, [], safeError, default);
            }
        }
        finally { gate.Release(); }
    }

    private bool TryGet<T>(string key, out CacheEntry<T> entry)
    {
        if (memoryCache.TryGetValue(key, out CacheEntry<T>? found) && found is not null)
        {
            entry = found;
            return true;
        }
        entry = default!;
        return false;
    }

    private sealed record CacheEntry<T>(T Data, DateTimeOffset RetrievedAtUtc);
}

public static class ProviderHttp
{
    private const int MaxAttempts = 3;
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMilliseconds(500);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task<T> GetJsonAsync<T>(HttpClient client, Func<HttpRequestMessage> createRequest, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            using var request = createRequest();
            try
            {
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                if (IsTransient(response.StatusCode) && attempt < MaxAttempts)
                {
                    ProviderRetryTelemetry.RecordRetry();
                    var wait = response.Headers.RetryAfter?.Delta is { } delta && delta > TimeSpan.Zero
                        ? delta > MaxRetryDelay ? MaxRetryDelay : delta
                        : TimeSpan.FromMilliseconds(100 * attempt);
                    await Task.Delay(wait, cancellationToken);
                    continue;
                }
                if (!response.IsSuccessStatusCode)
                    throw new ProviderCallException("Provider request failed.", (int)response.StatusCode);
                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, cancellationToken)
                    ?? throw new ProviderCallException("Provider returned an empty response.");
            }
            catch (HttpRequestException) when (attempt < MaxAttempts)
            {
                ProviderRetryTelemetry.RecordRetry();
                await Task.Delay(TimeSpan.FromMilliseconds(100 * attempt), cancellationToken);
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested && attempt < MaxAttempts)
            {
                ProviderRetryTelemetry.RecordRetry();
                await Task.Delay(TimeSpan.FromMilliseconds(100 * attempt), cancellationToken);
            }
            catch (JsonException)
            {
                throw new ProviderCallException("Provider returned an invalid response.");
            }
        }
        throw new ProviderCallException("Provider request timed out or failed.");
    }

    private static bool IsTransient(HttpStatusCode code) => code is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests || (int)code >= 500;
}

/// <summary>Per-async-flow retry count; one OANDA portfolio can issue concurrent account requests.</summary>
public static class ProviderRetryTelemetry
{
    private static readonly AsyncLocal<Counter?> Current = new();

    public static Scope BeginScope()
    {
        var previous = Current.Value;
        var counter = new Counter();
        Current.Value = counter;
        return new Scope(previous, counter);
    }

    public static void RecordRetry()
    {
        var counter = Current.Value;
        if (counter is not null) Interlocked.Increment(ref counter.Count);
    }

    internal sealed class Counter { public int Count; }

    public sealed class Scope : IDisposable
    {
        private readonly Counter? previous;
        private readonly Counter counter;
        internal Scope(Counter? previous, Counter counter) { this.previous = previous; this.counter = counter; }
        public int RetryCount => Volatile.Read(ref counter.Count);
        public void Dispose() => Current.Value = previous;
    }
}
