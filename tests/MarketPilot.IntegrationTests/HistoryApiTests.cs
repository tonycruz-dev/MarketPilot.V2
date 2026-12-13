using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace MarketPilot.IntegrationTests;

public sealed class HistoryApiTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string Token = "test-only-phase2c-history-token";
    private static readonly IConfiguration TestSettings = new ConfigurationBuilder()
        .SetBasePath(AppContext.BaseDirectory)
        .AddJsonFile("appsettings.Development.json", optional: true)
        .AddEnvironmentVariables()
        .Build();
    private static string HistoryDatabase => TestSettings["HistoryTest:Database"] ?? "MarketPilot_CI_Synthetic";
    private static string HistorySchema => TestSettings["HistoryTest:LegacySchema"] ?? "synthetic_legacy";
    private readonly HttpClient _client;
    private readonly HttpClient _anonymous;

    public HistoryApiTests(WebApplicationFactory<Program> factory)
    {
        var testFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:MarketPilot", $"Server=(localdb)\\projectModels;Database={HistoryDatabase};Integrated Security=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly");
            builder.UseSetting("Database:ApprovedLocalDatabase", HistoryDatabase);
            builder.UseSetting("Database:LegacySchema", HistorySchema);
            builder.UseSetting("History:DevelopmentAccessToken", Token);
            builder.UseSetting("History:DevelopmentAccessTokenEnabled", "true");
            builder.UseSetting("History:DevelopmentPrivateAccessEnabled", "true");
            builder.UseSetting("SnapshotCollection:Enabled", "false");
        });
        _client = testFactory.CreateClient();
        _anonymous = testFactory.CreateClient();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
    }

    [Fact]
    public async Task HistoricalRoutesRejectAnonymousRequestsAndHealthRemainsPublic()
    {
        using var history = await _anonymous.GetAsync("/api/v2/history/indices/summary", TestContext.Current.CancellationToken);
        using var providers = await _anonymous.GetAsync("/api/v2/providers/status", TestContext.Current.CancellationToken);
        using var analytics = await _anonymous.GetAsync("/api/v2/analytics/metrics", TestContext.Current.CancellationToken);
        using var intelligence = await _anonymous.GetAsync("/api/v2/intelligence/alerts", TestContext.Current.CancellationToken);
        using var ai = await _anonymous.GetAsync("/api/v2/ai/models", TestContext.Current.CancellationToken);
        using var marketData = await _anonymous.GetAsync("/api/v2/market-data/overview", TestContext.Current.CancellationToken);
        using var health = await _anonymous.GetAsync("/health/live", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, history.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, providers.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, analytics.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, intelligence.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, ai.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, marketData.StatusCode);
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
    }

    [Fact]
    public async Task AuthenticatedMetricDictionaryExplainsSourcesAndLimitations()
    {
        var metrics = await _client.GetFromJsonAsync<MetricDefinition[]>("/api/v2/analytics/metrics", TestContext.Current.CancellationToken);
        Assert.NotNull(metrics);
        Assert.Contains(metrics, metric => metric.Key == "oanda.nav");
        Assert.Contains(metrics, metric => metric.Key == "alpaca.equity");
        var legacy = Assert.Single(metrics, metric => metric.Key == "history.legacy.totalAmount");
        Assert.Contains("Never reinterpret", legacy.Limitations, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProviderSummariesKeepCurrenciesUnverifiedAndExposeRealCoverage()
    {
        var indices = await _client.GetFromJsonAsync<Summary>("/api/v2/history/indices/summary", TestContext.Current.CancellationToken);
        var crypto = await _client.GetFromJsonAsync<Summary>("/api/v2/history/crypto/summary", TestContext.Current.CancellationToken);
        Assert.NotNull(indices); Assert.NotNull(crypto);
        Assert.Equal(8, indices.InstrumentCount); Assert.Equal(112321, indices.RecordCount); Assert.Null(indices.CurrencyCode);
        Assert.Equal(9, crypto.InstrumentCount); Assert.Equal(103568, crypto.RecordCount); Assert.Null(crypto.CurrencyCode);
        Assert.Contains(crypto.Instruments, item => item.Symbol == "USDTUSD");
        var aave = Assert.Single(crypto.Instruments, item => item.Symbol == "AAVEUSD");
        var tether = Assert.Single(crypto.Instruments, item => item.Symbol == "USDTUSD");
        Assert.Equal(8725, aave.RecordCount);
        Assert.Equal(4221, tether.RecordCount);
        Assert.Contains(crypto.Instruments, item => item.MinimumValue < 0 && item.MaximumValue > 0);
    }

    [Fact]
    public async Task DailyAggregationUsesLatestTimestampThenHighestIdAndReportsDuplicates()
    {
        var result = await _client.GetFromJsonAsync<SeriesResponse>(
            "/api/v2/history/indices/series?symbols=US30_USD&start=2025-01-03&end=2025-01-03&aggregation=daily",
            TestContext.Current.CancellationToken);
        Assert.NotNull(result);
        var series = Assert.Single(result.Series);
        Assert.Equal(11, series.SourceRecordCount);
        Assert.Equal(1, series.ReturnedPointCount);
        Assert.Equal(10, result.DuplicateBuckets);
        Assert.Equal("daily", result.Aggregation);
        Assert.Equal(0, series.MissingCalendarBuckets);
        Assert.Equal("US30_USD", series.Symbol);
        Assert.Single(series.Points);
    }

    [Fact]
    public async Task AutomaticResolutionAndAllTimePayloadsAreBoundedForBothProviders()
    {
        foreach (var provider in new[] { "indices", "crypto" })
        {
            var allTime = await _client.GetFromJsonAsync<SeriesResponse>(
                $"/api/v2/history/{provider}/series?aggregation=auto&limit=120000",
                TestContext.Current.CancellationToken);
            Assert.NotNull(allTime);
            Assert.Equal("daily", allTime.Aggregation);
            Assert.True(allTime.ReturnedPointCount > 0);
            Assert.True(allTime.ReturnedPointCount <= 120000);
            Assert.InRange(allTime.SqlQueryMilliseconds, 0, 3000);

            var shortRange = await _client.GetFromJsonAsync<SeriesResponse>(
                $"/api/v2/history/{provider}/series?aggregation=auto&start=2026-12-01&end=2026-12-08&limit=120000",
                TestContext.Current.CancellationToken);
            Assert.NotNull(shortRange);
            Assert.Equal("hourly", shortRange.Aggregation);
        }
    }

    [Fact]
    public async Task AllTimeDailySelectionUsesLatestValidObservationPerDay()
    {
        var result = await _client.GetFromJsonAsync<SeriesResponse>(
            "/api/v2/history/crypto/series?symbols=BTCUSD&aggregation=auto",
            TestContext.Current.CancellationToken);
        Assert.NotNull(result);
        Assert.Equal("daily", result.Aggregation);
        var bitcoin = Assert.Single(result.Series);
        Assert.Equal(bitcoin.Points.Length, bitcoin.ReturnedPointCount);
        Assert.All(bitcoin.Points, point => Assert.True(point.SourceRowsInBucket >= 1));
        Assert.Null(result.RequestedStart);
        Assert.Null(result.RequestedEnd);
    }

    [Fact]
    public async Task HistoricalRangePerformanceIsMeasuredForBothProviders()
    {
        var ranges = new (string Name, string? Start, string? End)[]
        {
            ("1-day", "2026-12-08", "2026-12-08"),
            ("7-day", "2026-12-02", "2026-12-08"),
            ("30-day", "2026-11-09", "2026-12-08"),
            ("90-day", "2026-09-10", "2026-12-08"),
            ("12-month", "2025-12-09", "2026-12-08"),
            ("all-time", null, null),
            ("custom", "2025-01-03", "2026-12-08")
        };

        foreach (var provider in new[] { "indices", "crypto" })
        foreach (var range in ranges)
        {
            var query = new System.Collections.Generic.List<string> { "aggregation=auto", "limit=120000" };
            if (range.Start is not null) query.Add($"start={range.Start}");
            if (range.End is not null) query.Add($"end={range.End}");
            using var response = await _client.GetAsync($"/api/v2/history/{provider}/series?{string.Join('&', query)}", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
            var data = JsonSerializer.Deserialize<SeriesResponse>(bytes, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            Assert.NotNull(data);
            Assert.InRange(data.SqlQueryMilliseconds, 0, 3000);
            Assert.True(data.ReturnedPointCount <= 120000);
            Assert.True(bytes.Length < 10_000_000);
            Console.WriteLine($"Historical query {provider} {range.Name}: {data.SqlQueryMilliseconds:F1} ms, {data.ReturnedPointCount} points, {bytes.Length} bytes");
        }
    }

    [Fact]
    public async Task SupportedAggregationsAndSameTimestampDuplicatesRemainDeterministic()
    {
        foreach (var aggregation in new[] { "hourly", "daily", "weekly", "monthly", "yearly" })
        {
            var response = await _client.GetFromJsonAsync<SeriesResponse>(
                $"/api/v2/history/crypto/series?symbols=BTCUSD&start=2025-03-16&end=2025-03-16&aggregation={aggregation}",
                TestContext.Current.CancellationToken);
            Assert.NotNull(response);
            Assert.Equal(aggregation, response.Aggregation);
            Assert.True(response.ReturnedPointCount <= 24);
            Assert.All(response.Series.SelectMany(item => item.Points), point => Assert.True(point.SourceRowsInBucket >= 1));
        }

        var repeated = await _client.GetFromJsonAsync<SeriesResponse>(
            "/api/v2/history/crypto/series?symbols=BTCUSD&start=2025-03-16&end=2025-03-16&aggregation=daily",
            TestContext.Current.CancellationToken);
        Assert.NotNull(repeated);
        Assert.True(Assert.Single(Assert.Single(repeated.Series).Points).SourceRowsInBucket >= 2,
            "The daily bucket must account for all repeated source observations.");
    }

    [Fact]
    public async Task AaveMislabelIsMappedWithoutLosingTheHistoricalUsdtSeries()
    {
        var aave = await _client.GetFromJsonAsync<SeriesResponse>(
            "/api/v2/history/crypto/series?symbols=AAVEUSD&start=2025-09-16&end=2025-09-16&aggregation=daily",
            TestContext.Current.CancellationToken);
        Assert.NotNull(aave);
        Assert.Equal(5, Assert.Single(aave.Series).SourceRecordCount);
        Assert.Equal("Aave", aave.Series[0].DisplayName);
        var usdt = await _client.GetFromJsonAsync<SeriesResponse>(
            "/api/v2/history/crypto/series?symbols=USDTUSD&start=2025-09-16&end=2025-09-16&aggregation=daily",
            TestContext.Current.CancellationToken);
        Assert.NotNull(usdt);
        var historicalUsdt = Assert.Single(usdt.Series);
        Assert.True(historicalUsdt.LatestRecorded < new DateTime(2025, 9, 16, 20, 0, 0));
    }

    [Fact]
    public async Task InvalidRangeReturnsValidationProblemAndCsvMatchesJsonPoints()
    {
        using var invalid = await _client.GetAsync("/api/v2/history/crypto/series?start=2026-01-02&end=2026-01-01", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal("application/problem+json", invalid.Content.Headers.ContentType?.MediaType);

        const string query = "symbols=US30_USD&start=2025-01-03&end=2025-01-03&aggregation=daily";
        var json = await _client.GetFromJsonAsync<SeriesResponse>($"/api/v2/history/indices/series?{query}", TestContext.Current.CancellationToken);
        using var csv = await _client.GetAsync($"/api/v2/history/indices/series?{query}&format=csv", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        Assert.Equal("text/csv", csv.Content.Headers.ContentType?.MediaType);
        var text = await csv.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(json);
        Assert.Contains(json.Series[0].Points[0].Value.ToString(System.Globalization.CultureInfo.InvariantCulture), text, StringComparison.Ordinal);
        Assert.Contains("timezone unknown", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RequestedRangeAndLimitAreValidated()
    {
        using var badLimit = await _client.GetAsync("/api/v2/history/indices/series?limit=120001", TestContext.Current.CancellationToken);
        using var badDate = await _client.GetAsync("/api/v2/history/indices/series?start=not-a-date", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, badLimit.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badDate.StatusCode);
        var range = await _client.GetFromJsonAsync<SeriesResponse>(
            "/api/v2/history/crypto/series?symbols=BTCUSD&start=2026-12-01&end=2026-12-03&aggregation=hourly",
            TestContext.Current.CancellationToken);
        Assert.NotNull(range);
        Assert.Equal("BTCUSD", Assert.Single(range.Series).Symbol);
        Assert.Equal(3, (range.RequestedEnd!.Value.Date - range.RequestedStart!.Value.Date).Days + 1);
    }

    private sealed record Summary(string Provider, string? CurrencyCode, long RecordCount, int InstrumentCount, Instrument[] Instruments);
    private sealed record Instrument(string Symbol, string DisplayName, long RecordCount, decimal? MinimumValue, decimal? MaximumValue);
    private sealed record SeriesResponse(string Aggregation, long SourceRecordCount, int ReturnedPointCount, int DuplicateBuckets, long MissingCalendarBuckets, double SqlQueryMilliseconds, DateTime? RequestedStart, DateTime? RequestedEnd, Series[] Series);
    private sealed record Series(string Symbol, string DisplayName, long SourceRecordCount, int ReturnedPointCount, long MissingCalendarBuckets, DateTime LatestRecorded, Point[] Points);
    private sealed record Point(DateTime Timestamp, decimal Value, int SourceRowsInBucket);
    private sealed record MetricDefinition(string Key, string Name, string Meaning, string Source, string Currency, string Calculation, string Limitations);
}
