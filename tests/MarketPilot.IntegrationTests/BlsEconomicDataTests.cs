using System.Net;
using MarketPilot.Api.Research;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace MarketPilot.IntegrationTests;

public sealed class BlsEconomicDataTests
{
    [Fact]
    public async Task Public_v1_cpi_response_is_presented_as_an_observation_period_not_a_release_date()
    {
        var handler = new FixtureHandler();
        var service = new BlsEconomicDataService(new FixtureClientFactory(handler), new MemoryCache(new MemoryCacheOptions()),
            TimeProvider.System, NullLogger<BlsEconomicDataService>.Instance);

        var result = await service.GetLatestCpiAsync(CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("CUUR0000SA0", result.SeriesId);
        Assert.Equal("November 2026", result.ObservationPeriod);
        Assert.Equal(328m, result.Value);
        Assert.Equal(2.5m, result.YearOverYearPercent);
        Assert.Contains("not a release timestamp", result.Limitation);
        Assert.Equal("api.bls.gov", handler.RequestUri?.Host);
        Assert.Contains("/publicAPI/v1/timeseries/data/CUUR0000SA0", handler.RequestUri?.AbsolutePath);
    }

    private sealed class FixtureClientFactory(FixtureHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class FixtureHandler : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            const string json = """{"status":"REQUEST_SUCCEEDED","Results":{"series":[{"seriesID":"CUUR0000SA0","data":[{"year":"2026","period":"M11","value":"328"},{"year":"2025","period":"M11","value":"320"}]}]}}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }
}
