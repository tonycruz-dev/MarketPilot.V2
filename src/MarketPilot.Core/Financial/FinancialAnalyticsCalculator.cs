namespace MarketPilot.Core.Financial;

/// <summary>Pure analytics calculations. It performs no database or provider I/O.</summary>
public static class FinancialAnalyticsCalculator
{
    public const decimal NavReconciliationTolerance = 0.00000001m;
    public const int EconomicReturnUnverifiedFlag = (int)PositionDataQualityFlags.EconomicReturnUnverified;

    public static IReadOnlyList<FinancialMetricDefinition> MetricDictionary { get; } =
    [
        new("oanda.balance", "Account balance", "Broker-reported realized account balance.", "V2 OANDA AccountSnapshot.Balance", "GBP", "Sum across included OANDA accounts only when complete.", "Do not add realized P/L or financing again; those may already be reflected in the balance."),
        new("oanda.nav", "Net asset value", "Broker-reported OANDA NAV at the account observation time.", "V2 OANDA AccountSnapshot.Nav", "GBP", "Sum across included OANDA accounts only when complete.", "Not the same as original funding or the initial trading allocation."),
        new("oanda.unrealizedPl", "Unrealised P/L", "Broker-reported open-position unrealised P/L.", "V2 OANDA AccountSnapshot.UnrealizedPl", "GBP", "Sum the same provider observation's account values.", "A separate P/L measure; do not add it to NAV or balance as a return."),
        new("oanda.realizedPlLifetime", "Lifetime realised P/L", "Broker-reported lifetime realised P/L.", "V2 OANDA AccountSnapshot.RealizedPlLifetime", "GBP", "Sum account fields for a complete same-run observation.", "Not added to balance or NAV."),
        new("oanda.marginUsed", "Margin used", "Broker-reported margin currently used.", "V2 OANDA AccountSnapshot.MarginUsed", "GBP", "Sum across complete same-run account observations.", "Not initial allocation and not notional exposure."),
        new("oanda.marginAvailable", "Margin available", "Broker-reported available margin.", "V2 OANDA AccountSnapshot.MarginAvailable", "GBP", "Sum across complete same-run account observations.", "Availability may be incomplete when broker fields are missing."),
        new("oanda.marginUtilization", "Margin utilisation", "Margin used as a share of NAV.", "V2 OANDA account snapshots", "GBP", "MarginUsed / NAV × 100, when both are present and NAV is positive.", "Coverage must be complete; not a measure of notional exposure."),
        new("oanda.financingLifetime", "Lifetime financing", "Broker-reported financing field.", "V2 OANDA AccountSnapshot.FinancingLifetime", "GBP", "Sum across complete same-run account observations.", "Not added again to balance, NAV, or P/L."),
        new("oanda.originalFunding", "Original demo funding", "Owner-confirmed original demo funding per configured OANDA account.", "OandaBusiness configuration × eight index accounts", "GBP", "£100,000 × 8 = £800,000.", "Reference funding amount; not an investment-return baseline until all deposits and withdrawals are known."),
        new("oanda.initialAllocation", "Initial trading allocation", "Owner-confirmed initial trading allocation per OANDA account.", "OandaBusiness configuration × eight index accounts", "GBP", "£20,000 × 8 = £160,000.", "Strategy reference only; not current margin, notional exposure, balance, or market value."),
        new("oanda.navVsOriginalFunding", "NAV difference versus original demo funding", "Observed NAV less owner-confirmed original demo funding.", "V2 OANDA NAV and OandaBusiness configuration", "GBP", "NAV − original demo funding.", "A nominal difference only; not a verified investment return because cash flows are not available."),
        new("alpaca.equity", "Account equity", "Broker-reported Crypto Demo account equity.", "V2 Alpaca AccountSnapshot.Equity", "USD", "Use the latest single account observation.", "No original funding or realized return is inferred."),
        new("alpaca.cash", "Cash balance", "Broker-reported account cash.", "V2 Alpaca AccountSnapshot.Cash", "USD", "Use the same observation as equity.", "Cash allocation is null when equity is null or zero."),
        new("alpaca.positionMarketValue", "Open position market value", "Broker-reported sum of open crypto position market values.", "V2 Alpaca AccountSnapshot.PositionValue and V2 positions", "USD", "Sum position market values only when all returned positions have a value.", "Keep broker account value and position-row sum separately available for reconciliation."),
        new("alpaca.equityComponents", "Equity component difference", "Difference between broker equity and cash plus reported open crypto position market values.", "V2 Alpaca AccountSnapshot.Equity, Cash and PositionSnapshot.MarketValue", "USD", "Equity − cash − summed position market value when every component is present.", "Diagnostic reconciliation only; it may be nonzero because provider equity can include other assets, timing differences, or valuation conventions."),
        new("alpaca.buyingPower", "Buying power", "Broker-reported buying power.", "V2 Alpaca AccountSnapshot.BuyingPower", "USD", "Use the latest single account observation.", "Not cash and not account equity."),
        new("alpaca.positionAllocation", "Position allocation of equity", "Position market value as a percentage of account equity.", "V2 Alpaca AccountSnapshot.Equity and PositionSnapshot.MarketValue", "USD", "MarketValue / Equity × 100 when equity is nonzero.", "An exposure allocation, not a return; may exceed 100% if leverage or data conditions allow."),
        new("alpaca.cashAllocation", "Cash allocation of equity", "Cash as a percentage of account equity.", "V2 Alpaca AccountSnapshot.Cash and Equity", "USD", "Cash / Equity × 100 when equity is nonzero.", "An allocation, not a return."),
        new("alpaca.unrealizedPl", "Broker unrealised P/L", "Broker-reported position unrealised P/L.", "V2 Alpaca PositionSnapshot.UnrealizedPl", "USD", "Display broker values without recomputing them.", "Economic return remains unverified when cost basis or average entry price is zero or flagged."),
        new("alpaca.quantity", "Position quantity", "Broker-reported quantity held for each crypto symbol.", "V2 Alpaca PositionSnapshot.Quantity", "Asset units", "Use the provider-reported signed quantity.", "Not a cash amount; quantity precision is retained."),
        new("alpaca.currentPrice", "Position current price", "Broker-reported current mark for an open crypto position.", "V2 Alpaca PositionSnapshot.CurrentPrice", "USD per asset unit", "Use the provider-reported price at observation time.", "Not a historical price series unless it was captured in V2 snapshots."),
        new("alpaca.averageEntryPrice", "Average entry price", "Broker-reported average entry price.", "V2 Alpaca PositionSnapshot.AverageEntryPrice", "USD per asset unit", "Preserve the raw decimal including zero.", "Zero or flagged values do not support an economic return calculation."),
        new("alpaca.costBasis", "Position cost basis", "Broker-reported position cost basis.", "V2 Alpaca PositionSnapshot.CostBasis", "USD", "Preserve the raw decimal including zero.", "Zero or flagged values do not support an economic return calculation."),
        new("history.legacy.totalAmount", "Legacy stored TotalAmount", "Historical broker-reported unrealised P/L observation.", "dbo.AccountDisplays / dbo.AccountDisplayCryptos", "Unverified", "Preserve source rows; any bucket aggregation selects the latest timestamp and highest ID.", "Never reinterpret as NAV, equity, account balance, market value, realized P/L, or total return."),
        new("history.v2.observedChange", "Observed value change", "Difference between adjacent stored financial observations.", "V2 financial snapshots", "Same as source metric", "Current observation − previous available observation.", "Not a time-weighted or money-weighted investment return."),
        new("history.v2.drawdown", "Observed drawdown", "Value below the prior observed peak.", "V2 equity or NAV snapshots", "Same as source metric", "Value − running peak; percentage = (value / positive running peak − 1) × 100.", "Requires at least two observations and a positive prior peak; short history is explicitly flagged."),
    ];

    public static OandaPortfolioAnalytics CalculateOanda(
        IReadOnlyList<OandaAccountInput> input, int expectedAccounts,
        decimal originalFundingPerAccount, decimal initialAllocationPerAccount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(expectedAccounts);
        var accounts = input.GroupBy(x => x.AccountId).Select(group => group.OrderByDescending(x => x.ObservedAtUtc).First())
            .OrderBy(x => x.AccountKey, StringComparer.Ordinal).Take(expectedAccounts).ToArray();
        var validCurrency = accounts.All(x => string.Equals(x.Currency, "GBP", StringComparison.OrdinalIgnoreCase));
        var metrics = new Dictionary<string, MetricCoverage>(StringComparer.Ordinal)
        {
            ["balance"] = Aggregate(accounts.Select(x => x.Balance), expectedAccounts, "GBP", validCurrency),
            ["nav"] = Aggregate(accounts.Select(x => x.Nav), expectedAccounts, "GBP", validCurrency),
            ["unrealizedPl"] = Aggregate(accounts.Select(x => x.UnrealizedPl), expectedAccounts, "GBP", validCurrency),
            ["realizedPlLifetime"] = Aggregate(accounts.Select(x => x.RealizedPlLifetime), expectedAccounts, "GBP", validCurrency),
            ["marginUsed"] = Aggregate(accounts.Select(x => x.MarginUsed), expectedAccounts, "GBP", validCurrency),
            ["marginAvailable"] = Aggregate(accounts.Select(x => x.MarginAvailable), expectedAccounts, "GBP", validCurrency),
            ["financingLifetime"] = Aggregate(accounts.Select(x => x.FinancingLifetime), expectedAccounts, "GBP", validCurrency),
        };
        var completeNav = metrics["nav"].Value;
        var completeMargin = metrics["marginUsed"].Value;
        metrics["marginUtilizationPercent"] = Ratio(completeMargin, completeNav, "GBP", expectedAccounts);
        var originalFunding = originalFundingPerAccount * expectedAccounts;
        var initialAllocation = initialAllocationPerAccount * expectedAccounts;
        metrics["originalFunding"] = new(originalFunding, originalFunding, "GBP", expectedAccounts, expectedAccounts, true);
        metrics["initialAllocation"] = new(initialAllocation, initialAllocation, "GBP", expectedAccounts, expectedAccounts, true);
        metrics["navVersusOriginalFunding"] = completeNav is { } nav
            ? new(nav - originalFunding, nav - originalFunding, "GBP", expectedAccounts, expectedAccounts, true)
            : new(null, null, "GBP", metrics["nav"].ObservedCount, expectedAccounts, false);

        var allNavPresent = accounts.Length == expectedAccounts && validCurrency && accounts.All(x => x.Nav.HasValue);
        var navTotal = allNavPresent ? accounts.Sum(x => x.Nav!.Value) : (decimal?)null;
        var accountResults = accounts.Select(account =>
        {
            var values = new Dictionary<string, decimal?>(StringComparer.Ordinal)
            {
                ["balance"] = account.Balance, ["nav"] = account.Nav,
                ["unrealizedPl"] = account.UnrealizedPl, ["realizedPlLifetime"] = account.RealizedPlLifetime,
                ["marginUsed"] = account.MarginUsed, ["marginAvailable"] = account.MarginAvailable,
                ["financingLifetime"] = account.FinancingLifetime
            };
            decimal? navDifference = account.Balance is { } balance && account.UnrealizedPl is { } unrealized && account.Nav is { } reportedNav
                ? reportedNav - (balance + unrealized) : null;
            bool? navReconciles = navDifference is { } difference ? Math.Abs(difference) <= NavReconciliationTolerance : null;
            var marginUtilization = Percent(account.MarginUsed, account.Nav);
            decimal? allocation = navTotal is > 0 && account.Nav is { } accountNav ? accountNav / navTotal.Value * 100m : null;
            decimal? fundingDifference = account.Nav is { } navValue ? navValue - originalFundingPerAccount : null;
            return new OandaAccountAnalytics(account.AccountId, account.AccountKey, account.DisplayName,
                account.Currency, account.ObservedAtUtc, values, marginUtilization, allocation,
                fundingDifference, navDifference, navReconciles, account.HasMissingFields, false);
        }).ToArray();
        var observedAt = accounts.Length == 0 ? (DateTimeOffset?)null : accounts.Max(x => x.ObservedAtUtc);
        var complete = accounts.Length == expectedAccounts && validCurrency && accounts.All(x => !x.HasMissingFields);
        return new("GBP", observedAt, accounts.Length, expectedAccounts, complete,
            originalFundingPerAccount, initialAllocationPerAccount, originalFunding, initialAllocation,
            metrics, accountResults, false);
    }

    public static AlpacaPortfolioAnalytics CalculateAlpaca(
        string accountName, DateTimeOffset observedAtUtc, decimal? equity, decimal? cash,
        decimal? buyingPower, decimal? cryptoBuyingPower, decimal? brokerPositionMarketValue,
        IReadOnlyList<AlpacaPositionInput> input,
        DateTimeOffset? accountResponseObservedAtUtc = null, DateTimeOffset? positionsResponseObservedAtUtc = null,
        decimal? portfolioValue = null, decimal? longMarketValue = null, decimal? shortMarketValue = null)
    {
        var positions = input.GroupBy(x => x.Symbol, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First()).OrderBy(x => x.Symbol, StringComparer.OrdinalIgnoreCase).ToArray();
        var positionValuesComplete = positions.All(x => x.MarketValue.HasValue);
        var summedPositionValue = positions.Length == 0 ? 0m : positionValuesComplete ? positions.Sum(x => x.MarketValue!.Value) : (decimal?)null;
        decimal? difference = brokerPositionMarketValue is { } brokerValue && summedPositionValue is { } summed
            ? brokerValue - summed : null;
        bool? reconciles = difference is { } delta ? Math.Abs(delta) <= NavReconciliationTolerance : null;
        decimal? equityDifference = equity is { } accountEquity && cash is { } cashValue && summedPositionValue is { } positionsValue
            ? accountEquity - cashValue - positionsValue : null;
        bool? equityReconciles = equityDifference is { } equityDelta
            ? Math.Abs(equityDelta) <= NavReconciliationTolerance : null;
        var results = positions.Select(position =>
        {
            var economicReturnVerified = position.DataQualityFlags.HasFlag(PositionDataQualityFlags.EconomicReturnUnverified)
                && position.AverageEntryPrice is not 0m && position.CostBasis is not 0m
                ? false
                : !position.DataQualityFlags.HasFlag(PositionDataQualityFlags.EconomicReturnUnverified)
                    && position.AverageEntryPrice is > 0m && position.CostBasis is > 0m;
            return new AlpacaPositionAnalytics(position.Symbol, position.Quantity, position.CurrentPrice,
                position.AverageEntryPrice, position.MarketValue, position.CostBasis, position.UnrealizedPl,
                Percent(position.MarketValue, equity), economicReturnVerified, position.DataQualityFlags);
        }).ToArray();
        return new(accountName, "USD", observedAtUtc,
            accountResponseObservedAtUtc ?? observedAtUtc, positionsResponseObservedAtUtc ?? observedAtUtc,
            portfolioValue, longMarketValue, shortMarketValue, equity, cash, buyingPower, cryptoBuyingPower,
            brokerPositionMarketValue, summedPositionValue, Percent(cash, equity), difference, reconciles,
            equityDifference, equityReconciles,
            positionValuesComplete, results, false,
            equityDifference is null ? "Equity reconciliation is unavailable because one or more components are missing." :
                equityDifference == 0m ? null : "Broker-reported equity does not exactly equal cash plus the complete position market-value sum; retain all reported components and review the precision/timing difference.");
    }

    public static FinancialHistoryAnalytics BuildHistory(
        string currency, string metric, IReadOnlyList<ObservedFinancialPoint> observations,
        DateTimeOffset nowUtc, bool drawdownEligible)
    {
        var sorted = observations.OrderBy(x => x.ObservedAtUtc.ToUniversalTime()).ToArray();
        var points = new List<FinancialHistoryPoint>(sorted.Length);
        decimal? runningPeak = null;
        decimal? previous = null;
        var drawdownAvailable = drawdownEligible && sorted.Where(x => x.Value.HasValue)
            .Select(x => x.ObservedAtUtc.ToUniversalTime()).Distinct().Count() >= 2;
        foreach (var item in sorted)
        {
            var value = item.Value;
            decimal? change = value is { } current && previous is { } prior ? current - prior : null;
            decimal? drawdownAmount = null;
            decimal? drawdownPercent = null;
            if (value is { } observed)
            {
                if (drawdownAvailable)
                {
                    if (runningPeak is null || observed > runningPeak) runningPeak = observed;
                    if (runningPeak is > 0m)
                    {
                        drawdownAmount = observed - runningPeak.Value;
                        drawdownPercent = drawdownAmount.Value / runningPeak.Value * 100m;
                    }
                }
                previous = observed;
            }
            else
            {
                previous = null;
            }
            points.Add(new(item.ObservedAtUtc.ToUniversalTime(), value, change,
                drawdownAvailable ? drawdownAmount : null,
                drawdownAvailable ? drawdownPercent : null,
                item.ObservedAccounts, item.ExpectedAccounts,
                item.ExpectedAccounts > 0 && item.ObservedAccounts == item.ExpectedAccounts));
        }

        var first = sorted.FirstOrDefault();
        var last = sorted.LastOrDefault();
        var distinctHourlyBuckets = sorted.Select(x => new DateTime(x.ObservedAtUtc.UtcDateTime.Year,
            x.ObservedAtUtc.UtcDateTime.Month, x.ObservedAtUtc.UtcDateTime.Day, x.ObservedAtUtc.UtcDateTime.Hour, 0, 0))
            .Distinct().Count();
        var missingHours = sorted.Length < 2 ? 0L : Math.Max(0L,
            (long)Math.Floor((sorted[^1].ObservedAtUtc.ToUniversalTime() - sorted[0].ObservedAtUtc.ToUniversalTime()).TotalHours)
            - (distinctHourlyBuckets - 1L));
        var stale = last is not null && nowUtc.ToUniversalTime() - last.ObservedAtUtc.ToUniversalTime() > TimeSpan.FromHours(2);
        return new(currency, metric, first is null ? null : first.ObservedAtUtc.ToUniversalTime(),
            last is null ? null : last.ObservedAtUtc.ToUniversalTime(), sorted.Length,
            missingHours, stale, drawdownAvailable, points);
    }

    private static MetricCoverage Aggregate(IEnumerable<decimal?> source, int expected, string currency, bool currencyValid)
    {
        var values = source.ToArray();
        var reported = values.Where(x => x.HasValue).Select(x => x!.Value).ToArray();
        var complete = currencyValid && values.Length == expected && reported.Length == expected;
        var subtotal = reported.Length == 0 ? (decimal?)null : reported.Sum();
        return new(complete ? subtotal : null, subtotal, currency, reported.Length, expected, complete);
    }

    private static MetricCoverage Ratio(decimal? numerator, decimal? denominator, string currency, int expected) =>
        new(Percent(numerator, denominator), Percent(numerator, denominator), currency,
            numerator.HasValue && denominator.HasValue ? expected : 0, expected,
            numerator.HasValue && denominator.HasValue && denominator.Value > 0m);

    private static decimal? Percent(decimal? numerator, decimal? denominator) =>
        numerator.HasValue && denominator is { } divisor && divisor != 0m
            ? numerator.Value / divisor * 100m : null;
}
