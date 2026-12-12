using Microsoft.AspNetCore.Mvc;

namespace MarketPilot.Api.Providers;

public static class ProviderEndpoints
{
    public static IEndpointRouteBuilder MapProviderEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v2/providers").RequireAuthorization("PrivatePortfolio");
        group.MapGet("/status", async (OandaProviderService oanda, AlpacaProviderService alpaca, CancellationToken ct) =>
        {
            var oTask = oanda.GetPortfolioAsync(false, ct);
            var aTask = alpaca.GetPortfolioAsync(false, ct);
            await Task.WhenAll(oTask, aTask);
            var o = await oTask; var a = await aTask;
            return Results.Ok(new[]
            {
                new ProviderStatus(o.Provider, o.Availability, o.LastSuccessfulAtUtc, o.IsStale, o.MissingConfiguration, o.Error),
                new ProviderStatus(a.Provider, a.Availability, a.LastSuccessfulAtUtc, a.IsStale, a.MissingConfiguration, a.Error)
            });
        });
        group.MapGet("/oanda/portfolio", (bool? refresh, OandaProviderService service, CancellationToken ct) => service.GetPortfolioAsync(refresh == true, ct));
        group.MapGet("/oanda/accounts/{symbol}", (string symbol, bool? refresh, OandaProviderService service, CancellationToken ct) =>
            service.GetAccountAsync(symbol, refresh == true, ct));
        group.MapGet("/alpaca/portfolio", (bool? refresh, AlpacaProviderService service, CancellationToken ct) => service.GetPortfolioAsync(refresh == true, ct));
        group.MapGet("/alpaca/activities", (bool? refresh, AlpacaProviderService service, CancellationToken ct) => service.GetActivityReviewAsync(refresh == true, ct));
        return endpoints;
    }
}
