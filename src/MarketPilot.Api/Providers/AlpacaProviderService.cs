using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace MarketPilot.Api.Providers;

public sealed class AlpacaProviderService(
    IHttpClientFactory clients,
    IOptionsMonitor<AlpacaProviderOptions> options,
    ProviderSnapshotCache cache)
{
    private static readonly string[] ExpectedSymbols = ["AAVEUSD", "BCHUSD", "BTCUSD", "DOTUSD", "ETHUSD", "LINKUSD", "LTCUSD", "SOLUSD"];
    private const string Source = "Alpaca Paper Trading API · read-only";

    public Task<ProviderEnvelope<AlpacaPortfolio>> GetPortfolioAsync(bool refresh, CancellationToken cancellationToken)
    {
        var config = ProviderConfigurationValidation.CheckAlpaca(options.CurrentValue);
        if (!config.IsValid)
            return Task.FromResult(new ProviderEnvelope<AlpacaPortfolio>("Alpaca Paper", Source, "ConfigurationMissing", "USD",
                DateTimeOffset.UtcNow, null, false, false, config.MissingOrInvalidKeys, config.SafeError, null));
        return cache.GetAsync("provider:alpaca:portfolio", "Alpaca Paper", Source, "USD", refresh, cancellationToken,
            ct => FetchPortfolioAsync(options.CurrentValue, config.BaseUrl!, ct));
    }

    public async Task<ProviderEnvelope<AlpacaActivityReview>> GetActivityReviewAsync(bool refresh, CancellationToken cancellationToken)
    {
        var config = ProviderConfigurationValidation.CheckAlpaca(options.CurrentValue);
        if (!config.IsValid)
            return new("Alpaca Paper", Source, "ConfigurationMissing", "USD", DateTimeOffset.UtcNow, null, false, false,
                config.MissingOrInvalidKeys, config.SafeError, null);
        return await cache.GetAsync("provider:alpaca:activities", "Alpaca Paper", Source, "USD", refresh, cancellationToken,
            ct => FetchActivitiesAsync(options.CurrentValue, config.BaseUrl!, ct));
    }

    private async Task<AlpacaPortfolio> FetchPortfolioAsync(AlpacaProviderOptions settings, string baseUrl, CancellationToken ct)
    {
        var client = clients.CreateClient("AlpacaPaper");
        var accountTask = ObserveAsync(SendAsync<AlpacaAccount>(client, baseUrl, "v2/account", settings, ct));
        var positionsTask = ObserveAsync(SendAsync<List<AlpacaPosition>>(client, baseUrl, "v2/positions", settings, ct));
        await Task.WhenAll(accountTask, positionsTask);
        var (account, accountObservedAt) = await accountTask;
        if (!string.Equals(account.Currency, "USD", StringComparison.OrdinalIgnoreCase))
            throw new ProviderCallException("Alpaca account currency did not match the expected USD account.");
        var (rawPositions, positionsObservedAt) = await positionsTask;
        var marketValues = rawPositions.Select(position => Decimal(position.MarketValue)).ToArray();
        var valuesComplete = marketValues.All(value => value.HasValue);
        decimal? valueSum = valuesComplete ? marketValues.Sum(value => value!.Value) : null;
        var positions = rawPositions.Select(position =>
        {
            var marketValue = Decimal(position.MarketValue);
            return new AlpacaPositionSnapshot(position.Symbol ?? "Unknown", position.AssetClass ?? "Unknown",
                Decimal(position.Qty), Decimal(position.QtyAvailable), Decimal(position.AvgEntryPrice), Decimal(position.CurrentPrice),
                marketValue, Decimal(position.CostBasis), Decimal(position.UnrealizedPl), Decimal(position.UnrealizedPlpc),
                Decimal(position.UnrealizedIntradayPl), Decimal(account.Equity) is { } equity && equity != 0m && marketValue.HasValue
                    ? marketValue / equity : null);
        }).ToArray();
        var basisReviews = rawPositions.Where(position => Decimal(position.AvgEntryPrice) == 0m || Decimal(position.CostBasis) == 0m)
            .Select(position => new AlpacaBasisReview(position.Symbol ?? "Unknown", Decimal(position.AvgEntryPrice) == 0m,
                Decimal(position.CostBasis) == 0m, 0, null, null, null, false,
                "The current positions response reports zero average entry price and/or cost basis; inspect the separate fill activity review."))
            .ToArray();

        var actual = rawPositions.Select(p => p.Symbol ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var differences = ExpectedSymbols.Where(symbol => !actual.Contains(symbol)).ToArray();
        var unexpected = actual.Where(symbol => !ExpectedSymbols.Contains(symbol, StringComparer.OrdinalIgnoreCase)).ToArray();
        var status = differences.Length == 0 && unexpected.Length == 0 ? account.Status : $"{account.Status} · position set differs from confirmed eight";
        return new(settings.AccountLabel, account.Currency, status, Decimal(account.Equity), Decimal(account.Cash), Decimal(account.BuyingPower),
            Decimal(account.NonMarginableBuyingPower), valueSum, accountObservedAt, positionsObservedAt,
            Decimal(account.PortfolioValue), Decimal(account.LongMarketValue), Decimal(account.ShortMarketValue), positions,
            [.. basisReviews,
             .. differences.Select(s => new AlpacaBasisReview(s, false, false, 0, null, null, null, false, "Expected position is not currently open.")),
             .. unexpected.Select(s => new AlpacaBasisReview(s, false, false, 0, null, null, null, false, "Unexpected open symbol; verify account configuration."))]);
    }

    private static async Task<(T Data, DateTimeOffset ObservedAtUtc)> ObserveAsync<T>(Task<T> request)
    {
        var data = await request;
        return (data, DateTimeOffset.UtcNow);
    }

    private async Task<AlpacaActivityReview> FetchActivitiesAsync(AlpacaProviderOptions settings, string baseUrl, CancellationToken ct)
    {
        var client = clients.CreateClient("AlpacaPaper");
        var fills = new List<AlpacaFill>();
        string? token = null;
        const int maxPages = 10;
        for (var page = 0; page < maxPages; page++)
        {
            var path = "v2/account/activities?activity_types=FILL&direction=asc&page_size=100" +
                (token is null ? "" : "&page_token=" + Uri.EscapeDataString(token));
            using var request = CreateRequest(baseUrl, path, settings);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode) throw new ProviderCallException("Provider request failed.", (int)response.StatusCode);
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            var batch = await System.Text.Json.JsonSerializer.DeserializeAsync<List<AlpacaActivity>>(stream,
                new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web), ct) ?? [];
            fills.AddRange(batch.Select(item => new AlpacaFill(item.Symbol ?? "Unknown", item.Side ?? "Unknown", Decimal(item.Qty), Decimal(item.Price),
                DateTimeOffset.TryParse(item.TransactionTime, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) ? time : null)));
            if (batch.Count < 100 || string.IsNullOrEmpty(batch[^1].Id))
                return new(fills.Count, false, fills, "Bounded fill activity history retrieved; use as a basis cross-check, not as a replacement for broker position cost basis.");
            token = batch[^1].Id;
        }
        return new(fills.Count, true, fills, "Review is limited to the newest 1,000 fill activities; older activity may be omitted.");
    }

    private static Task<T> SendAsync<T>(HttpClient client, string baseUrl, string path, AlpacaProviderOptions settings, CancellationToken ct) =>
        ProviderHttp.GetJsonAsync<T>(client, () => CreateRequest(baseUrl, path, settings), ct);

    private static HttpRequestMessage CreateRequest(string baseUrl, string path, AlpacaProviderOptions settings)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, new Uri(new Uri(baseUrl), path));
        request.Headers.Add("APCA-API-KEY-ID", settings.ApiKey);
        request.Headers.Add("APCA-API-SECRET-KEY", settings.ApiSecret);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }

    private static decimal? Decimal(string? value) => decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var result) ? result : null;

    private sealed class AlpacaAccount
    {
        public string? Status { get; set; } public string? Currency { get; set; } public string? Equity { get; set; } public string? Cash { get; set; }
        [JsonPropertyName("buying_power")] public string? BuyingPower { get; set; }
        [JsonPropertyName("non_marginable_buying_power")] public string? NonMarginableBuyingPower { get; set; }
        [JsonPropertyName("portfolio_value")] public string? PortfolioValue { get; set; }
        [JsonPropertyName("long_market_value")] public string? LongMarketValue { get; set; }
        [JsonPropertyName("short_market_value")] public string? ShortMarketValue { get; set; }
    }
    private sealed class AlpacaPosition
    {
        public string? Symbol { get; set; } [JsonPropertyName("asset_class")] public string? AssetClass { get; set; }
        public string? Qty { get; set; } [JsonPropertyName("qty_available")] public string? QtyAvailable { get; set; }
        [JsonPropertyName("avg_entry_price")] public string? AvgEntryPrice { get; set; }
        [JsonPropertyName("current_price")] public string? CurrentPrice { get; set; }
        [JsonPropertyName("market_value")] public string? MarketValue { get; set; }
        [JsonPropertyName("cost_basis")] public string? CostBasis { get; set; }
        [JsonPropertyName("unrealized_pl")] public string? UnrealizedPl { get; set; }
        [JsonPropertyName("unrealized_plpc")] public string? UnrealizedPlpc { get; set; }
        [JsonPropertyName("unrealized_intraday_pl")] public string? UnrealizedIntradayPl { get; set; }
    }
    private sealed class AlpacaActivity { public string? Id { get; set; } public string? Symbol { get; set; } public string? Side { get; set; }
        public string? Qty { get; set; } public string? Price { get; set; } [JsonPropertyName("transaction_time")] public string? TransactionTime { get; set; } }
}
