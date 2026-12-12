using System.Globalization;
using MarketPilot.Core.Financial;

namespace MarketPilot.Api.Analytics;

public sealed record AnalyticsComparisonResponse(
    string Provider, string Metric, string Currency, bool ValuesAreSimultaneous,
    IReadOnlyList<AnalyticsComparisonValue> Accounts,
    string Limitation);

public sealed record AnalyticsComparisonValue(
    int AccountId, string AccountName, decimal? Value, DateTimeOffset? ObservedAtUtc, bool IsStale);

public static class FinancialAnalyticsEndpoints
{
    private static readonly HashSet<string> OandaAccountMetrics = new(StringComparer.OrdinalIgnoreCase)
    { "balance", "nav", "unrealizedPl", "realizedPlLifetime", "marginUsed", "marginAvailable", "financingLifetime" };
    private static readonly HashSet<string> AlpacaAccountMetrics = new(StringComparer.OrdinalIgnoreCase)
    { "equity", "cash", "buyingPower", "cryptoBuyingPower", "positionMarketValue" };

    public static IEndpointRouteBuilder MapFinancialAnalyticsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v2/analytics").RequireAuthorization("PrivatePortfolio").WithTags("Financial analytics");

        group.MapGet("/metrics", () => Results.Ok(FinancialAnalyticsCalculator.MetricDictionary))
            .WithName("GetFinancialMetricDictionary").WithSummary("Returns sources, formulas, currencies, and limitations for financial metrics.");
        group.MapGet("/providers/oanda/live", async (FinancialAnalyticsService service, CancellationToken ct) =>
            Results.Ok(await service.GetLiveOandaAsync(ct)))
            .WithName("GetLiveOandaAnalytics").WithSummary("Calculates read-only GBP analytics from the latest OANDA Practice response.");
        group.MapGet("/providers/alpaca/live", async (FinancialAnalyticsService service, CancellationToken ct) =>
            Results.Ok(await service.GetLiveAlpacaAsync(ct)))
            .WithName("GetLiveAlpacaAnalytics").WithSummary("Calculates read-only USD analytics from the latest Crypto Demo Paper response.");
        group.MapGet("/providers/oanda/snapshots", async (FinancialAnalyticsService service, CancellationToken ct) =>
            Results.Ok(await service.GetOandaSnapshotSummaryAsync(ct)))
            .WithName("GetOandaSnapshotAnalytics").WithSummary("Returns calculations from one persisted OANDA collection run.");
        group.MapGet("/providers/alpaca/snapshots", async (FinancialAnalyticsService service, CancellationToken ct) =>
            Results.Ok(await service.GetAlpacaSnapshotSummaryAsync(ct)))
            .WithName("GetAlpacaSnapshotAnalytics").WithSummary("Returns calculations from the latest persisted Crypto Demo Paper snapshot.");
        group.MapGet("/accounts", async (string? provider, FinancialAnalyticsService service, CancellationToken ct) =>
        {
            var key = NormalizeProvider(provider);
            return key is null ? Results.ValidationProblem(new Dictionary<string, string[]> { ["provider"] = ["Choose oanda or alpaca."] })
                : Results.Ok(await service.GetAccountsAsync(key, ct));
        }).WithName("GetFinancialAccounts").WithSummary("Lists latest V2 account summaries without combining currencies.");
        group.MapGet("/accounts/{accountId:int}", async (int accountId, FinancialAnalyticsService service, CancellationToken ct) =>
        {
            var row = await service.GetAccountAsync(accountId, ct);
            return row is null ? Results.NotFound() : Results.Ok(row);
        }).WithName("GetFinancialAccount").WithSummary("Returns a single account's latest V2 financial snapshot summary.");
        group.MapGet("/allocations/alpaca", async (FinancialAnalyticsService service, CancellationToken ct) =>
        {
            var data = await service.GetAlpacaAllocationAsync(ct);
            return data is null ? Results.NotFound(new { message = "No Alpaca snapshot is available." }) : Results.Ok(data);
        }).WithName("GetAlpacaPortfolioAllocation").WithSummary("Returns USD position and cash allocations based on account equity.");
        group.MapGet("/compare", async (string? provider, string? metric, FinancialAnalyticsService service, CancellationToken ct) =>
        {
            var key = NormalizeProvider(provider);
            if (key is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["provider"] = ["Choose oanda or alpaca."] });
            var validMetrics = key == "OANDA" ? OandaAccountMetrics : AlpacaAccountMetrics;
            if (string.IsNullOrWhiteSpace(metric) || !validMetrics.Contains(metric))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["metric"] = ["Choose a supported account metric."] });
            var accounts = await service.GetAccountsAsync(key, ct);
            var rows = accounts.Select(account => new AnalyticsComparisonValue(account.AccountId,
                account.AccountName, account.Values.FirstOrDefault(pair => pair.Key.Equals(metric, StringComparison.OrdinalIgnoreCase)).Value,
                account.ObservedAtUtc, account.IsStale)).ToArray();
            var currency = key == "OANDA" ? "GBP" : "USD";
            var simultaneous = rows.Select(x => x.ObservedAtUtc).Distinct().Count() <= 1;
            return Results.Ok(new AnalyticsComparisonResponse(key, metric, currency, simultaneous, rows,
                simultaneous ? "Values are from one observation time." : "Account observations were captured at different times; compare individually and do not treat as simultaneous."));
        }).WithName("CompareFinancialAccounts").WithSummary("Compares account-level metrics while identifying timestamp differences.");
        group.MapGet("/history/series", async (
            string? provider, string? metric, int? accountId, string? symbol,
            string? start, string? end, FinancialAnalyticsService service, CancellationToken ct) =>
        {
            var key = NormalizeProvider(provider);
            if (key is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["provider"] = ["Choose oanda or alpaca."] });
            if (string.IsNullOrWhiteSpace(metric)) return Results.ValidationProblem(new Dictionary<string, string[]> { ["metric"] = ["A metric is required."] });
            if (!TryDate(start, out var parsedStart) || !TryDate(end, out var parsedEnd) ||
                (parsedStart is { } from && parsedEnd is { } to && from > to))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["dateRange"] = ["Use ISO dates (yyyy-MM-dd) with start on or before end."] });
            try
            {
                return Results.Ok(await service.GetHistoryAsync(key, metric, accountId, symbol, parsedStart, parsedEnd, ct));
            }
            catch (AnalyticsRequestException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { [ex.Field] = [ex.Message] });
            }
        }).WithName("GetFinancialHistorySeries").WithSummary("Returns bounded V2 financial snapshots; this is separate from legacy unrealised P/L history.");

        return endpoints;
    }

    private static string? NormalizeProvider(string? provider) => provider?.Trim().ToLowerInvariant() switch
    {
        "oanda" => "OANDA", "alpaca" => "ALPACA", _ => null
    };

    private static bool TryDate(string? input, out DateOnly? date)
    {
        date = null;
        if (input is null) return true;
        if (!DateOnly.TryParseExact(input, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)) return false;
        date = parsed;
        return true;
    }
}
