namespace MarketPilot.Api.MarketData;

public static class MarketDataEndpoints
{
    public static IEndpointRouteBuilder MapMarketDataEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v2/market-data").RequireAuthorization("Analyst").WithTags("Market data");
        group.MapGet("/overview", async (bool? refresh, MarketDataService service, CancellationToken ct) =>
            Results.Ok(await service.GetOverviewAsync(refresh == true, ct)))
            .WithName("GetMarketOverview").WithSummary("Gets bounded read-only OANDA Practice and Alpaca crypto market data.");
        group.MapGet("/{symbol}/history", async (string symbol, int? days, string? resolution, MarketDataService service, CancellationToken ct) =>
        {
            var result = await service.GetHistoryAsync(symbol, days ?? 30, resolution ?? "daily", ct);
            return result is null ? Results.NotFound(new { message = "No supported market history is available for that symbol." }) : Results.Ok(result);
        }).WithName("GetMarketInstrumentHistory").WithSummary("Returns bounded provider market OHLC candles, not account performance history.");
        return endpoints;
    }
}
