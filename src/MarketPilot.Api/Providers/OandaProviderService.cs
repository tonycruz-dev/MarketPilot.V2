using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace MarketPilot.Api.Providers;

public sealed class OandaProviderService(
    IHttpClientFactory clients,
    IOptionsMonitor<OandaProviderOptions> options,
    IOptionsMonitor<OandaBusinessOptions> business,
    ProviderSnapshotCache cache)
{
    private const string Source = "OANDA v20 Practice API · read-only";

    public async Task<ProviderEnvelope<OandaPortfolio>> GetPortfolioAsync(bool refresh, CancellationToken cancellationToken)
    {
        var config = ProviderConfigurationValidation.CheckOanda(options.CurrentValue);
        if (!config.IsValid)
            return new ProviderEnvelope<OandaPortfolio>("OANDA Practice", Source, "ConfigurationMissing", null,
                DateTimeOffset.UtcNow, null, false, false, config.MissingOrInvalidKeys, config.SafeError, null);
        var currency = "GBP";
        var result = await cache.GetAsync("provider:oanda:portfolio", "OANDA Practice", Source, currency, refresh, cancellationToken,
            ct => FetchPortfolioAsync(options.CurrentValue, business.CurrentValue, config.BaseUrl!, ct));
        if (result.Data is null) return result;
        var availability = result.Data.AvailableAccountCount == 0 ? "Unavailable"
            : result.Data.AvailableAccountCount == result.Data.ConfiguredAccountCount ? result.Availability : "Partial";
        return result with { Availability = availability };
    }

    public async Task<ProviderEnvelope<OandaAccountSnapshot>> GetAccountAsync(string symbol, bool refresh, CancellationToken cancellationToken)
    {
        var portfolio = await GetPortfolioAsync(refresh, cancellationToken);
        if (portfolio.Data is null) return new(portfolio.Provider, portfolio.Source, portfolio.Availability, portfolio.Currency,
            portfolio.RetrievedAtUtc, portfolio.LastSuccessfulAtUtc, portfolio.IsCached, portfolio.IsStale,
            portfolio.MissingConfiguration, portfolio.Error, default);
        var account = portfolio.Data.Accounts.FirstOrDefault(item => string.Equals(item.InstrumentSymbol, symbol, StringComparison.OrdinalIgnoreCase));
        return account is null
            ? new(portfolio.Provider, portfolio.Source, "NotFound", null, portfolio.RetrievedAtUtc, portfolio.LastSuccessfulAtUtc,
                portfolio.IsCached, portfolio.IsStale, [], "No configured OANDA Practice account matched that instrument.", default)
            : new(portfolio.Provider, portfolio.Source, account.Availability ?? portfolio.Availability, account.AccountCurrency,
                portfolio.RetrievedAtUtc, portfolio.LastSuccessfulAtUtc, portfolio.IsCached, portfolio.IsStale, [], account.SafeError, account);
    }

    private async Task<OandaPortfolio> FetchPortfolioAsync(OandaProviderOptions settings, OandaBusinessOptions businessSettings, string baseUrl, CancellationToken ct)
    {
        using var concurrency = new SemaphoreSlim(4, 4);
        var tasks = settings.IndexAccounts.Select(async mapping =>
        {
            await concurrency.WaitAsync(ct);
            try { return await FetchAccountAsync(mapping.Symbol, mapping.DisplayName, mapping.AccountId!, settings.ApiKey!, baseUrl, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            finally { concurrency.Release(); }
        });
        var accounts = (await Task.WhenAll(tasks)).OrderBy(account => account.InstrumentSymbol, StringComparer.Ordinal).ToArray();
        var available = accounts.Where(account => account.Availability == "Available").ToArray();
        var currency = available.Length == accounts.Length && available.All(account => account.AccountCurrency == "GBP");
        decimal? Sum(Func<OandaAccountSnapshot, decimal?> field)
        {
            var values = accounts.Select(field).ToArray();
            return currency && values.All(value => value.HasValue) ? values.Sum(value => value!.Value) : null;
        }
        return new(settings.IndexAccounts.Count, available.Length,
            businessSettings.OriginalDemoFundingPerAccount, businessSettings.InitialTradingAllocationPerAccount,
            businessSettings.OriginalDemoFundingPerAccount * settings.IndexAccounts.Count,
            businessSettings.InitialTradingAllocationPerAccount * settings.IndexAccounts.Count,
            Sum(account => account.Balance), Sum(account => account.Nav), Sum(account => account.RealizedPlLifetime),
            Sum(account => account.UnrealizedPl), Sum(account => account.MarginUsed), Sum(account => account.MarginAvailable),
            Sum(account => account.OpenPositionValue), Sum(account => account.FinancingLifetime), accounts);
    }

    private async Task<OandaAccountSnapshot> FetchAccountAsync(string symbol, string displayName, string accountId, string token, string baseUrl, CancellationToken ct)
    {
        try
        {
            var client = clients.CreateClient("OandaPractice");
            var summaryTask = SendAsync<OandaAccountEnvelope>(client, baseUrl, $"accounts/{Uri.EscapeDataString(accountId)}/summary", token, ct);
            var positionsTask = SendAsync<OandaPositions>(client, baseUrl, $"accounts/{Uri.EscapeDataString(accountId)}/openPositions", token, ct);
            await Task.WhenAll(summaryTask, positionsTask);
            var account = (await summaryTask).Account;
            var positions = (await positionsTask).Positions ?? [];
            var mapped = positions.Select(position => new OandaPositionSnapshot(
                position.Instrument ?? "Unknown",
                Decimal(position.Long?.Units), Decimal(position.Short?.Units),
                Decimal(position.Long?.AveragePrice), Decimal(position.Short?.AveragePrice),
                Decimal(position.UnrealizedPl), Decimal(position.Pl), Decimal(position.MarginUsed), Decimal(position.Financing))).ToArray();
            return new(symbol, displayName, account.Currency, "Available", Decimal(account.Balance), Decimal(account.Nav),
                Decimal(account.Pl), Decimal(account.ResettablePl), Decimal(account.UnrealizedPl), Decimal(account.MarginUsed),
                Decimal(account.MarginAvailable), Decimal(account.PositionValue), Decimal(account.Financing), null, mapped, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            var safe = exception is ProviderCallException { StatusCode: { } code } ? $"OANDA returned HTTP {code}." : "OANDA account data is unavailable.";
            return new(symbol, displayName, null, "Unavailable", null, null, null, null, null, null, null, null, null, null, [], safe);
        }
    }

    private static Task<T> SendAsync<T>(HttpClient client, string baseUrl, string path, string token, CancellationToken ct) =>
        ProviderHttp.GetJsonAsync<T>(client, () =>
        {
            var request = new HttpRequestMessage(HttpMethod.Get, new Uri(new Uri(baseUrl), path));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            return request;
        }, ct);

    private static decimal? Decimal(string? value) => decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var result) ? result : null;

    private sealed class OandaAccountEnvelope { public OandaSummary Account { get; set; } = new(); }
    private sealed class OandaSummary
    {
        public string? Currency { get; set; } public string? Balance { get; set; } public string? Nav { get; set; }
        [JsonPropertyName("pl")] public string? Pl { get; set; }
        public string? ResettablePl { get; set; } public string? UnrealizedPl { get; set; }
        public string? MarginUsed { get; set; } public string? MarginAvailable { get; set; }
        public string? PositionValue { get; set; } public string? Financing { get; set; }
    }
    private sealed class OandaPositions { public List<OandaPosition>? Positions { get; set; } }
    private sealed class OandaPosition
    {
        public string? Instrument { get; set; } public OandaSide? Long { get; set; } public OandaSide? Short { get; set; }
        public string? Pl { get; set; } public string? UnrealizedPl { get; set; } public string? MarginUsed { get; set; } public string? Financing { get; set; }
    }
    private sealed class OandaSide
    {
        public string? Units { get; set; } public string? AveragePrice { get; set; }
    }
}
