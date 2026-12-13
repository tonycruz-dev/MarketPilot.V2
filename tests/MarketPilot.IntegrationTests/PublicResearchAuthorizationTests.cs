using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace MarketPilot.IntegrationTests;

public sealed class PublicResearchAuthorizationTests
{
    [Fact]
    public void Public_research_sources_are_anonymous_but_provider_market_briefing_is_analyst_only()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:MarketPilot", "Server=(localdb)\\projectModels;Database=MarketPilot_CI_Synthetic;Integrated Security=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly");
            builder.UseSetting("ConnectionStrings:MarketPilotIdentity", "Server=(localdb)\\projectModels;Database=MarketPilot_CI_Synthetic;Integrated Security=True;TrustServerCertificate=True");
            builder.UseSetting("SnapshotCollection:Enabled", "false");
        });
        using var client = factory.CreateClient();
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToArray();

        foreach (var path in new[]
        {
            "/api/v2/research/news",
            "/api/v2/research/events",
            "/api/v2/research/briefing",
            "/api/v2/research/economic-data/cpi"
        })
        {
            var endpoint = Assert.Single(endpoints, candidate => candidate.RoutePattern.RawText == path);
            Assert.NotNull(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
        }

        var providerBriefing = Assert.Single(endpoints, candidate => candidate.RoutePattern.RawText == "/api/v2/research/daily-briefing");
        Assert.Null(providerBriefing.Metadata.GetMetadata<IAllowAnonymous>());
        Assert.Contains(providerBriefing.Metadata.GetOrderedMetadata<IAuthorizeData>(), item => item.Policy == "Analyst");

        var privateAnalytics = Assert.Single(endpoints, candidate => candidate.RoutePattern.RawText == "/api/v2/analytics/metrics");
        Assert.Null(privateAnalytics.Metadata.GetMetadata<IAllowAnonymous>());
    }
}
