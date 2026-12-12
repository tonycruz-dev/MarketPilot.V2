using MarketPilot.Api.MarketData;

namespace MarketPilot.Api.Research;

public static class FinancialResearchEndpoints
{
    public static IEndpointRouteBuilder MapFinancialResearchEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v2/research").RequireAuthorization("Viewer").WithTags("Financial research");
        group.MapGet("/news", async (string? query, int? limit, OfficialFinancialResearchService service, CancellationToken ct) =>
            Results.Ok(await service.GetNewsAsync(query, limit ?? 8, ct))).WithName("GetOfficialFinancialNews").AllowAnonymous();
        group.MapGet("/events", async (int? days, OfficialFinancialResearchService service, CancellationToken ct) =>
            Results.Ok(await service.GetUpcomingEventsAsync(days ?? 7, ct))).WithName("GetOfficialEconomicEvents").AllowAnonymous();
        group.MapGet("/briefing", async (OfficialFinancialResearchService service, CancellationToken ct) =>
            Results.Ok(await service.GetResearchBriefingAsync(ct))).WithName("GetOfficialResearchBriefing").AllowAnonymous();
        group.MapGet("/economic-data/cpi", async (BlsEconomicDataService service, CancellationToken ct) =>
        {
            var observation = await service.GetLatestCpiAsync(ct);
            return observation is null ? Results.Problem("The BLS CPI series is temporarily unavailable.", statusCode: 503) : Results.Ok(observation);
        }).WithName("GetLatestBlsCpiObservation").WithSummary("Returns a public monthly CPI time-series observation; it is not an announcement calendar.").AllowAnonymous();
        group.MapGet("/daily-briefing", async (OfficialFinancialResearchService research, MarketDataService market, CancellationToken ct) =>
        {
            var overviewTask = market.GetOverviewAsync(false, ct);
            var researchTask = research.GetResearchBriefingAsync(ct);
            await Task.WhenAll(overviewTask, researchTask);
            var overview = await overviewTask;
            var intelligence = await researchTask;
            return Results.Ok(new DailyMarketBriefingResponse(overview.RetrievedAtUtc, overview.Instruments.Where(item => item.Provider.Contains("OANDA", StringComparison.OrdinalIgnoreCase)).ToArray(),
                overview.Instruments.Where(item => item.Provider.Contains("Alpaca", StringComparison.OrdinalIgnoreCase)).ToArray(), intelligence.News,
                intelligence.UpcomingEvents, intelligence.Sources, overview.Warnings.Concat(intelligence.Limitations).Distinct().ToArray(), false, false));
        }).WithName("GetOnDemandDailyMarketBriefing").RequireAuthorization("Analyst");
        return endpoints;
    }
}
