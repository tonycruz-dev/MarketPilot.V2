using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MarketPilot.IntegrationTests;

public sealed class ApiFoundationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public ApiFoundationTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:MarketPilot", "Server=(localdb)\\projectModels;Database=MarketPilot_CI_Synthetic;Integrated Security=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly");
            builder.UseSetting("SnapshotCollection:Enabled", "false");
        })
            .CreateClient();
    }

    [Fact]
    public async Task LiveHealthReturnsNoSensitiveDetails()
    {
        using var response = await _client.GetAsync("/health/live", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<HealthResponse>(TestContext.Current.CancellationToken);
        Assert.Equal("Healthy", body?.Status);
    }

    [Fact]
    public async Task VersionedStatusIsAvailableAtV2()
    {
        using var response = await _client.GetAsync("/api/v2/status", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiStatusResponse>(TestContext.Current.CancellationToken);
        Assert.Equal("Foundation", body?.Status);
        Assert.Equal("2.0", body?.Version);
    }

    [Fact]
    public async Task PublicMarketOverviewExposesOnlyAllowListedMetadataWhilePublicationIsDisabled()
    {
        using var response = await _client.GetAsync("/api/public/market-overview", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<MarketPilot.Api.PublicMarket.PublicMarketOverviewResponse>(TestContext.Current.CancellationToken);
        Assert.NotNull(body);
        Assert.False(body.DataPublicationEnabled);
        Assert.Equal("PublicationDisabled", body.Status);
        Assert.Equal(16, body.Instruments.Count);
        Assert.Equal(8, body.Instruments.Count(item => item.Provider == "OANDA"));
        Assert.Equal(8, body.Instruments.Count(item => item.Provider == "Alpaca"));
        Assert.All(body.Instruments, item =>
        {
            Assert.Null(item.LatestPrice);
            Assert.Null(item.ChangePercent);
            Assert.Null(item.ObservedAtUtc);
            Assert.Null(item.DataSource);
            Assert.Contains("not authorised", item.Freshness, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task DevelopmentOpenApiDocumentIsAvailable()
    {
        using var response = await _client.GetAsync("/openapi/v2.json", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var content = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("GetApiStatus", content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnknownApiRouteReturnsProblemDetails()
    {
        using var response = await _client.GetAsync("/api/v2/unknown", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    private sealed record HealthResponse(string Status);
    private sealed record ApiStatusResponse(string Name, string Version, string Status);
}
