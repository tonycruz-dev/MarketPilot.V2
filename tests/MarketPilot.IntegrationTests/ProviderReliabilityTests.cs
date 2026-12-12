using System.Net;
using System.Net.Http.Headers;
using System.Text;
using MarketPilot.Api.Providers;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace MarketPilot.IntegrationTests;

public sealed class ProviderReliabilityTests
{
    [Fact]
    public async Task FailedManualRefreshUsesLastSuccessfulSnapshotAsStale()
    {
        var cache = NewCache();
        var initial = await cache.GetAsync("oanda", "OANDA", "Practice", "GBP", false, CancellationToken.None,
            _ => Task.FromResult(new[] { 10m, -2m }));
        var failed = await cache.GetAsync("oanda", "OANDA", "Practice", "GBP", true, CancellationToken.None,
            _ => Task.FromException<decimal[]>(new ProviderCallException("sensitive request data", 503)));

        Assert.Equal("Available", initial.Availability);
        Assert.Equal("Stale", failed.Availability);
        Assert.True(failed.IsCached);
        Assert.True(failed.IsStale);
        Assert.Equal(initial.LastSuccessfulAtUtc, failed.LastSuccessfulAtUtc);
        Assert.Equal(new[] { 10m, -2m }, failed.Data);
        Assert.DoesNotContain("sensitive request data", failed.Error ?? "");
    }

    [Fact]
    public async Task FailedFirstRequestReturnsSafeUnavailableStateWithoutData()
    {
        var cache = NewCache();
        var result = await cache.GetAsync("alpaca", "Alpaca", "Paper", "USD", true, CancellationToken.None,
            _ => Task.FromException<string>(new ProviderCallException("secret header", 401)));

        Assert.Equal("Unavailable", result.Availability);
        Assert.Null(result.Data);
        Assert.Equal("Provider returned HTTP 401.", result.Error);
        Assert.DoesNotContain("secret header", result.Error ?? "");
    }

    [Fact]
    public async Task TransientRateLimitIsRetriedWithBoundedDelay()
    {
        var handler = new RateLimitThenSuccessHandler();
        using var client = new HttpClient(handler);
        var data = await ProviderHttp.GetJsonAsync<TestResponse>(client,
            () => new HttpRequestMessage(HttpMethod.Get, "https://example.invalid/read-only"), CancellationToken.None);

        Assert.Equal(2, handler.Calls);
        Assert.Equal("available", data.Status);
    }

    private static ProviderSnapshotCache NewCache() => new(
        new MemoryCache(new MemoryCacheOptions()), NullLogger<ProviderSnapshotCache>.Instance);

    private sealed record TestResponse(string Status);

    private sealed class RateLimitThenSuccessHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            if (Calls == 1)
            {
                var limited = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                limited.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMilliseconds(1));
                return Task.FromResult(limited);
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"status\":\"available\"}", Encoding.UTF8, "application/json")
            });
        }
    }
}
