using MarketPilot.Api.Research;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace MarketPilot.IntegrationTests;

public sealed class OfficialFinancialResearchTests
{
    private static OfficialFinancialResearchService CreateService() => new(
        new EmptyClientFactory(), new MemoryCache(new MemoryCacheOptions()), TimeProvider.System,
        NullLogger<OfficialFinancialResearchService>.Instance);

    [Theory]
    [InlineData("https://www.federalreserve.gov/feeds/press_monetary.xml", true)]
    [InlineData("http://www.federalreserve.gov/", false)]
    [InlineData("https://federalreserve.gov/", false)]
    [InlineData("https://www.federalreserve.gov.attacker.invalid/", false)]
    [InlineData("https://example.com/", false)]
    public void Research_urls_require_exact_approved_https_host(string url, bool expected) =>
        Assert.Equal(expected, OfficialFinancialResearchService.IsApprovedSourceUrl(url));

    [Fact]
    public async Task News_request_rejects_excessive_search_and_result_bounds_before_network()
    {
        var service = CreateService();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.GetNewsAsync(new string('x', 121), 8, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.GetNewsAsync(null, 21, CancellationToken.None));
    }

    [Fact]
    public async Task News_returns_successful_publishers_when_an_individual_feed_is_unavailable()
    {
        var service = new OfficialFinancialResearchService(new PartialNewsClientFactory(),
            new MemoryCache(new MemoryCacheOptions()), TimeProvider.System,
            NullLogger<OfficialFinancialResearchService>.Instance);

        var result = await service.GetNewsAsync(null, 20, CancellationToken.None);

        Assert.Equal(4, result.Items.Count);
        Assert.Equal(4, result.Sources.Count(source => source.Status == "Available"));
        Assert.Single(result.Sources, source => source.Status == "Unavailable");
        Assert.Equal(4, result.Sources.Where(source => source.Status == "Available").Sum(source => source.ItemCount));
    }

    [Fact]
    public async Task Economic_calendar_rejects_unbounded_lookahead_before_network() =>
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => CreateService().GetUpcomingEventsAsync(32, CancellationToken.None));

    [Fact]
    public async Task Ecb_calendar_keeps_each_date_paired_with_its_own_meeting_description()
    {
        const string calendar = "<dl><dt>17/12/2026</dt><dd>Governing Council of the ECB: monetary policy meeting in Frankfurt (Day 1)</dd>" +
            "<dt>18/12/2026</dt><dd>Governing Council of the ECB: monetary policy meeting in Frankfurt (Day 2), followed by press conference</dd></dl>";
        var service = new OfficialFinancialResearchService(new FixtureClientFactory(calendar),
            new MemoryCache(new MemoryCacheOptions()), TimeProvider.System, NullLogger<OfficialFinancialResearchService>.Instance);

        var result = await service.GetUpcomingEventsAsync(31, CancellationToken.None);
        var ecb = result.Events.Where(item => item.Publisher == "European Central Bank").ToArray();

        Assert.Equal(2, ecb.Length);
        Assert.Equal(new DateOnly(2026, 12, 17), ecb[0].EventDate);
        Assert.Contains("Day 1", ecb[0].Title);
        Assert.DoesNotContain("Day 2", ecb[0].Title);
        Assert.Equal(new DateOnly(2026, 12, 18), ecb[1].EventDate);
        Assert.Contains("Day 2", ecb[1].Title);
        Assert.DoesNotContain("Day 1", ecb[1].Title);
    }

    private sealed class EmptyClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new HttpMessageHandlerStub());
        private sealed class HttpMessageHandlerStub : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable));
        }
    }

    private sealed class FixtureClientFactory(string ecbCalendar) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new FixtureHandler(ecbCalendar));
        private sealed class FixtureHandler(string ecbCalendar) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var body = request.RequestUri?.Host == "www.ecb.europa.eu" ? ecbCalendar :
                    request.RequestUri?.Query.Contains("release-type=type-upcoming", StringComparison.Ordinal) == true ? "<rss><channel></channel></rss>" : "<html></html>";
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                { RequestMessage = request, Content = new StringContent(body, System.Text.Encoding.UTF8, "text/html") });
            }
        }
    }

    private sealed class PartialNewsClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new PartialNewsHandler());

        private sealed class PartialNewsHandler : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var host = request.RequestUri!.Host;
                if (host == "www.bankofengland.co.uk")
                    return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable) { RequestMessage = request });

                var xml = $"<rss><channel><item><title>{host} official update</title>" +
                    $"<link>https://{host}/news/story</link><description>Publisher supplied update.</description>" +
                    "<pubDate>Fri, 11 Dec 2026 12:00:00 GMT</pubDate></item></channel></rss>";
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    RequestMessage = request,
                    Content = new StringContent(xml, System.Text.Encoding.UTF8, "application/rss+xml")
                });
            }
        }
    }
}
