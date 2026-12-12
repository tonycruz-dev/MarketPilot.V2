using MarketPilot.Api.AI;
using MarketPilot.Api.Analytics;
using MarketPilot.Core.Financial;
using System.Text.Json;

namespace MarketPilot.IntegrationTests;

public sealed class PortfolioDisclosurePolicyTests
{
    [Fact]
    public void OfficialResearchHasItsOwnIndependentServerGate()
    {
        Assert.True(OfficialResearchDisclosurePolicy.IsEnabled(new CopilotOptions()));
        Assert.False(OfficialResearchDisclosurePolicy.IsEnabled(new CopilotOptions { AllowOfficialPublicResearch = false }));
    }

    [Fact]
    public void PortfolioDisclosureIsDisabledByDefault()
    {
        Assert.False(PortfolioDisclosurePolicy.IsEnabled(new CopilotOptions()));
    }

    [Fact]
    public void ProviderMarketDataDisclosureRequiresBothServerConfirmations()
    {
        Assert.False(MarketDataDisclosurePolicy.IsEnabled(new CopilotOptions { AllowMarketDataDisclosure = true }));
        Assert.False(MarketDataDisclosurePolicy.IsEnabled(new CopilotOptions { MarketDataDisclosureApprovalConfirmed = true }));
        Assert.True(MarketDataDisclosurePolicy.IsEnabled(new CopilotOptions
        {
            AllowMarketDataDisclosure = true,
            MarketDataDisclosureApprovalConfirmed = true
        }));
    }

    [Fact]
    public void EnablingOnlyTheFeatureFlagDoesNotRegisterPrivateTools()
    {
        Assert.False(PortfolioDisclosurePolicy.IsEnabled(new CopilotOptions { AllowPortfolioDataDisclosure = true }));
    }

    [Fact]
    public void ExplicitOwnerConfirmationAndFeatureFlagAreBothRequired()
    {
        Assert.False(PortfolioDisclosurePolicy.IsEnabled(new CopilotOptions { PortfolioDisclosureApprovalConfirmed = true }));
        var options = new CopilotOptions
        {
            AllowPortfolioDataDisclosure = true,
            PortfolioDisclosureApprovalConfirmed = true
        };
        Assert.False(PortfolioDisclosurePolicy.IsEnabled(options));
        Assert.True(PortfolioDisclosurePolicy.IsEnabled(options, administratorAuthorized: true));
    }

    [Fact]
    public void SyntheticOandaProjectionPreservesMetricStatusButDropsInternalIdentifiers()
    {
        var observed = DateTimeOffset.Parse("2026-12-10T10:00:00Z");
        var synthetic = new AnalyticsAccountResponse("OANDA", "V2 snapshots", 987654, "NASDAQ 100", "SECRET-ACCOUNT-KEY",
            "GBP", observed, false, "Success", new Dictionary<string, decimal?> { ["nav"] = 12345m, ["unrealizedPl"] = null },
            4.5m, 12m, 345m, 0m, true, false, true, 0, 1);

        var view = PortfolioAiProjection.OandaAccount(synthetic);
        var json = JsonSerializer.Serialize(view);

        Assert.Equal("GBP", view.Currency);
        Assert.Equal(observed, view.ObservedAtUtc);
        Assert.Equal(12345m, view.Values["nav"]);
        Assert.Null(view.Values["unrealizedPl"]);
        Assert.Contains("GBP", json);
        Assert.DoesNotContain("987654", json);
        Assert.DoesNotContain("SECRET-ACCOUNT-KEY", json);
    }

    [Fact]
    public void SyntheticAlpacaProjectionKeepsUsdAndDoesNotLabelUnverifiedReturn()
    {
        var observed = DateTimeOffset.Parse("2026-12-10T10:00:00Z");
        var position = new AlpacaPositionAnalytics("BTCUSD", 0.25m, 50000m, null, 12500m, null, 50m, 25m, false,
            PositionDataQualityFlags.EconomicReturnUnverified);
        var source = new AnalyticsAllocationResponse("Alpaca Paper", "USD", "Market value / equity", observed,
            false, true, 50000m, 10000m, 20m, 40000m, 40000m, 0m, true, 0m, true, [position]);

        var view = PortfolioAiProjection.AlpacaAllocation(source);

        Assert.Equal("USD", view.Currency);
        Assert.Equal(12500m, view.Positions[0].MarketValue);
        Assert.False(view.Positions[0].EconomicReturnVerified);
        Assert.Equal("EconomicReturnUnverified", view.Positions[0].DataQualityFlags);
    }

    [Fact]
    public void ConversationKeysAreIsolatedByUserAndPortfolioAuthorization()
    {
        var owner = CopilotConversationIdentity.CreateKey("user:one", "conversation-1", true);
        Assert.NotEqual(owner, CopilotConversationIdentity.CreateKey("user:two", "conversation-1", true));
        Assert.NotEqual(owner, CopilotConversationIdentity.CreateKey("user:one", "conversation-1", false));
    }

    [Theory]
    [InlineData("nav")]
    [InlineData("balance")]
    [InlineData("unrealizedPl")]
    [InlineData("realizedPlLifetime")]
    [InlineData("marginUtilizationPercent")]
    [InlineData("financingLifetime")]
    public void OandaComparisonAcceptsOnlyNamedMetrics(string metric) =>
        Assert.Equal(metric, PortfolioToolRequestValidator.OandaMetric(metric));

    [Fact]
    public void PortfolioToolArgumentsAreBoundedAndProviderMetricsMustMatch()
    {
        Assert.Equal(90, PortfolioToolRequestValidator.HistoryDays(90));
        Assert.Throws<ArgumentOutOfRangeException>(() => PortfolioToolRequestValidator.HistoryDays(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => PortfolioToolRequestValidator.HistoryDays(91));
        Assert.Throws<ArgumentException>(() => PortfolioToolRequestValidator.HistoryMetric("OANDA", "equity"));
        Assert.Throws<ArgumentException>(() => PortfolioToolRequestValidator.HistoryMetric("ALPACA", "nav"));
        Assert.Throws<ArgumentException>(() => PortfolioToolRequestValidator.AccountLabel("../../secret"));
    }
}
