using MarketPilot.Api.Providers;
using MarketPilot.Api.AI;

namespace MarketPilot.UnitTests;

public sealed class MarketAlertRulesTests
{
    [Fact]
    public void ClosedMarketWithValidLastSessionPriceIsNotMissingOrStale() =>
        Assert.False(MarketAlertRules.IsMissingOrStale(true, false));

    [Fact]
    public void MissingOrStaleObservationTriggersDataAlert() =>
        Assert.True(MarketAlertRules.IsMissingOrStale(false, false) || MarketAlertRules.IsMissingOrStale(true, true));

    [Theory]
    [InlineData(2.0, 2.0, true)]
    [InlineData(-2.4, 2.0, true)]
    [InlineData(1.99, 2.0, false)]
    public void MovementThresholdUsesAbsolutePercent(decimal movement, decimal threshold, bool expected) =>
        Assert.Equal(expected, MarketAlertRules.Crossed(movement, threshold));

    [Fact]
    public void MissingMovementDoesNotTrigger() => Assert.False(MarketAlertRules.Crossed(null, 2m));

    [Fact]
    public void MarginUtilisationRequiresPositiveNavAndNonnegativeMargin()
    {
        Assert.Equal(30m, MarketAlertRules.MarginUtilisationPercent(30m, 100m));
        Assert.Null(MarketAlertRules.MarginUtilisationPercent(10m, 0m));
        Assert.Null(MarketAlertRules.MarginUtilisationPercent(-1m, 100m));
    }

    [Fact]
    public void AccountValueChangeRequiresSameCurrencyAndPositiveReference()
    {
        Assert.Equal(5m, MarketAlertRules.PercentageChange(105m, 100m, "USD", "USD"));
        Assert.Null(MarketAlertRules.PercentageChange(105m, 100m, "GBP", "USD"));
        Assert.Null(MarketAlertRules.PercentageChange(105m, 0m, "USD", "USD"));
    }

    [Fact]
    public void ActiveConditionNeverCreatesRepeatedAlert()
    {
        var now=DateTimeOffset.UtcNow;
        Assert.False(MarketAlertRules.CanCreate(true,now.AddMinutes(-120),now,60));
    }

    [Fact]
    public void AlertCooldownSuppressesRepeatUntilExpired()
    {
        var now=DateTimeOffset.UtcNow;
        Assert.False(MarketAlertRules.CanCreate(false,now.AddMinutes(-30),now,60));
        Assert.True(MarketAlertRules.CanCreate(false,now.AddMinutes(-61),now,60));
        Assert.True(MarketAlertRules.CanCreate(false,null,now,60));
    }

    [Fact]
    public void CopilotUsageLedgerEnforcesConfiguredMinuteLimit()
    {
        var ledger = new CopilotUsageLedger();
        var now = DateTimeOffset.UtcNow;
        Assert.True(ledger.TryAcquire("user-a", now, 1));
        Assert.False(ledger.TryAcquire("user-a", now.AddSeconds(30), 1));
        Assert.True(ledger.TryAcquire("user-b", now.AddSeconds(30), 1));
        Assert.True(ledger.TryAcquire("user-a", now.AddMinutes(1), 1));
    }
}
