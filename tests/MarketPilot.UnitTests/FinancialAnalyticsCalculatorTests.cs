using MarketPilot.Core.Financial;

namespace MarketPilot.UnitTests;

public sealed class FinancialAnalyticsCalculatorTests
{
    [Fact]
    public void OandaAggregationReconcilesNavAndCalculatesMarginAndEquityAllocation()
    {
        var accounts = new[]
        {
            Oanda(1, "US30_USD", 1_000m, 1_050m, 50m, 100m, "GBP"),
            Oanda(2, "SPX500_USD", 2_000m, 2_100m, 100m, 200m, "GBP")
        };

        var result = FinancialAnalyticsCalculator.CalculateOanda(accounts, 2, 100_000m, 20_000m);

        Assert.True(result.Complete);
        Assert.Equal(3_150m, result.Metrics["nav"].Value);
        Assert.Equal(150m, result.Metrics["unrealizedPl"].Value);
        Assert.Equal(300m, result.Metrics["marginUsed"].Value);
        Assert.Equal(9.523809523809523809523809520m, result.Metrics["marginUtilizationPercent"].Value);
        Assert.True(result.Accounts.All(x => x.NavReconciles == true));
        var firstAccount = Assert.Single(result.Accounts, x => x.AccountKey == "US30_USD");
        Assert.Equal(1_050m / 3_150m * 100m, firstAccount.EquityAllocationPercent);
        Assert.Equal(-98_950m, firstAccount.NavVersusOriginalFunding);
        Assert.False(result.InvestmentReturnVerified);
        Assert.Equal(200_000m, result.TotalOriginalFunding);
        Assert.Equal(40_000m, result.TotalInitialAllocation);
    }

    [Fact]
    public void OandaMissingAndForeignCurrencyValuesRemainUnavailableWithCoverage()
    {
        var accounts = new[]
        {
            Oanda(1, "US30_USD", 1_000m, 1_050m, 50m, 100m, "GBP"),
            Oanda(2, "SPX500_USD", 2_000m, null, 100m, 200m, "GBP")
        };

        var missing = FinancialAnalyticsCalculator.CalculateOanda(accounts, 2, 100_000m, 20_000m);
        Assert.Null(missing.Metrics["nav"].Value);
        Assert.Equal(1, missing.Metrics["nav"].ObservedCount);
        Assert.Equal(2, missing.Metrics["nav"].ExpectedCount);
        Assert.False(missing.Metrics["nav"].Complete);
        Assert.Equal(1_050m, missing.Metrics["nav"].ObservedSubtotal);
        Assert.Null(Assert.Single(missing.Accounts, x => x.AccountKey == "SPX500_USD").NavReconciles);

        var foreign = FinancialAnalyticsCalculator.CalculateOanda(
            [Oanda(1, "US30_USD", 1m, 2m, 1m, 1m, "USD"), Oanda(2, "SPX500_USD", 1m, 2m, 1m, 1m, "GBP")],
            2, 100_000m, 20_000m);
        Assert.Null(foreign.Metrics["balance"].Value);
        Assert.False(foreign.Complete);
    }

    [Fact]
    public void AlpacaZeroBasisIsPreservedButNoEconomicReturnIsAsserted()
    {
        var flags = PositionDataQualityFlags.AverageEntryPriceZero | PositionDataQualityFlags.CostBasisZero |
            PositionDataQualityFlags.EconomicReturnUnverified;
        var result = FinancialAnalyticsCalculator.CalculateAlpaca("Crypto Demo", DateTimeOffset.UtcNow,
            100m, 40m, 200m, 200m, 60m,
            [new("BTCUSD", 0.1m, 600m, 0m, 60m, 0m, 5m, flags)]);

        var position = Assert.Single(result.Positions);
        Assert.Equal(0m, position.AverageEntryPrice);
        Assert.Equal(0m, position.CostBasis);
        Assert.Equal(5m, position.BrokerUnrealizedPl);
        Assert.Equal(5m, result.BrokerUnrealizedPl);
        Assert.Equal(60m, position.AllocationOfEquityPercent);
        Assert.False(position.EconomicReturnVerified);
        Assert.False(result.InvestmentReturnVerified);
        Assert.Equal(40m, result.CashAllocationPercent);
        Assert.True(result.PositionValueReconciles);
        Assert.Equal(0m, result.EquityComponentReconciliationDifference);
        Assert.True(result.EquityComponentsReconcile);
    }

    [Fact]
    public void AlpacaReconciliationKeepsBrokerComponentsAndThePrecisionDifferenceVisible()
    {
        var accountTime = DateTimeOffset.Parse("2026-12-11T10:00:00Z");
        var positionsTime = accountTime.AddMilliseconds(120);
        var result = FinancialAnalyticsCalculator.CalculateAlpaca("Crypto Demo", positionsTime,
            599560.17m, 441536.29m, 0m, 0m, 158023.883654m,
            [new("BTCUSD", 1m, 1m, 0m, 158023.883654m, 0m, 0m,
                PositionDataQualityFlags.AverageEntryPriceZero | PositionDataQualityFlags.CostBasisZero | PositionDataQualityFlags.EconomicReturnUnverified)],
            accountTime, positionsTime, null, null, null);

        Assert.Equal(accountTime, result.AccountResponseObservedAtUtc);
        Assert.Equal(positionsTime, result.PositionsResponseObservedAtUtc);
        Assert.Equal(158023.883654m, result.SummedPositionMarketValue);
        Assert.Equal(0m, result.BrokerUnrealizedPl);
        Assert.Equal(-0.003654m, result.EquityComponentReconciliationDifference);
        Assert.False(result.EquityComponentsReconcile);
        Assert.NotNull(result.ReconciliationWarning);
        Assert.False(Assert.Single(result.Positions).EconomicReturnVerified);

        var missing = FinancialAnalyticsCalculator.CalculateAlpaca("Crypto Demo", positionsTime,
            100m, 40m, null, null, null, [new("BTCUSD", 1m, 1m, null, null, null, null, PositionDataQualityFlags.FinancialFieldMissing)]);
        Assert.Null(missing.EquityComponentReconciliationDifference);
        Assert.Null(missing.BrokerUnrealizedPl);
        Assert.NotNull(missing.ReconciliationWarning);
    }

    [Fact]
    public void AllocationAndDrawdownAvoidDivisionByZeroAndInsufficientHistory()
    {
        var zeroEquity = FinancialAnalyticsCalculator.CalculateAlpaca("Crypto Demo", DateTimeOffset.UtcNow,
            0m, 0m, 0m, 0m, 0m, [new("BTCUSD", 1m, 5m, 1m, 5m, 1m, 0m, PositionDataQualityFlags.None)]);
        Assert.Null(zeroEquity.CashAllocationPercent);
        Assert.Equal(-5m, zeroEquity.EquityComponentReconciliationDifference);
        Assert.False(zeroEquity.EquityComponentsReconcile);
        Assert.Null(Assert.Single(zeroEquity.Positions).AllocationOfEquityPercent);

        var onePoint = FinancialAnalyticsCalculator.BuildHistory("GBP", "equity",
            [new(DateTimeOffset.Parse("2026-01-01T00:00:00Z"), 100m, 1, 1)],
            DateTimeOffset.Parse("2026-01-01T01:00:00Z"), true);
        Assert.False(onePoint.DrawdownAvailable);
        Assert.Null(Assert.Single(onePoint.Points).DrawdownPercent);
        var sameTimeDuplicates = FinancialAnalyticsCalculator.BuildHistory("USD", "equity",
            [new(DateTimeOffset.Parse("2026-01-01T00:00:00Z"), 100m, 1, 1),
             new(DateTimeOffset.Parse("2026-01-01T00:00:00Z"), 90m, 1, 1)],
            DateTimeOffset.Parse("2026-01-01T01:00:00Z"), true);
        Assert.False(sameTimeDuplicates.DrawdownAvailable);
    }

    [Fact]
    public void HistoricalSeriesPreservesDuplicateObservationsAndComputesObservedChangeAndDrawdown()
    {
        var t0 = DateTimeOffset.Parse("2026-01-01T00:00:00Z");
        var result = FinancialAnalyticsCalculator.BuildHistory("USD", "equity",
            [new(t0, 100m, 1, 1), new(t0, 110m, 1, 1), new(t0.AddHours(3), 88m, 1, 1)],
            t0.AddHours(3), true);

        Assert.Equal(3, result.PointCount);
        Assert.Equal(2, result.MissingHourlyBuckets);
        Assert.Equal(-22m, result.Points[2].ObservedChange);
        Assert.Equal(-22m, result.Points[2].DrawdownAmount);
        Assert.Equal(-20m, result.Points[2].DrawdownPercent);
        Assert.True(result.DrawdownAvailable);

        var gap = FinancialAnalyticsCalculator.BuildHistory("USD", "equity",
            [new(t0, 100m, 1, 1), new(t0.AddHours(1), null, 0, 1), new(t0.AddHours(2), 110m, 1, 1)],
            t0.AddHours(2), true);
        Assert.Null(gap.Points[2].ObservedChange);
    }

    [Fact]
    public void MetricDictionaryDisclaimsCashFlowReturnsAndLegacyTotalAmountMeaning()
    {
        var legacy = Assert.Single(FinancialAnalyticsCalculator.MetricDictionary,
            metric => metric.Key == "history.legacy.totalAmount");
        Assert.Contains("unrealised P/L", legacy.Meaning, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Never reinterpret", legacy.Limitations, StringComparison.OrdinalIgnoreCase);
        var fundingDifference = Assert.Single(FinancialAnalyticsCalculator.MetricDictionary,
            metric => metric.Key == "oanda.navVsOriginalFunding");
        Assert.Contains("cash flows", fundingDifference.Limitations, StringComparison.OrdinalIgnoreCase);
    }

    private static OandaAccountInput Oanda(int id, string key, decimal? balance, decimal? nav,
        decimal? unrealized, decimal? margin, string currency) => new(id, key, key, currency,
        DateTimeOffset.Parse("2026-01-01T00:00:00Z"), balance, nav, unrealized, 0m, margin, 900m,
        0m, false);
}
