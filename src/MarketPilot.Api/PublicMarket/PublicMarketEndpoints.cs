namespace MarketPilot.Api.PublicMarket;

public static class PublicMarketEndpoints
{
    public static IEndpointRouteBuilder MapPublicMarketEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/public/market-overview", (PublicMarketOverviewService service) =>
                Results.Ok(service.GetOverview()))
            .AllowAnonymous()
            .WithName("GetPublicMarketOverview")
            .WithTags("Public market data")
            .WithSummary("Returns public-safe instrument metadata; provider data publication is disabled until licensed.");
        return endpoints;
    }
}
