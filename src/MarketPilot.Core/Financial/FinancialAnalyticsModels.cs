namespace MarketPilot.Core.Financial;

[Flags]
public enum PositionDataQualityFlags
{
    None = 0,
    AverageEntryPriceZero = 1,
    CostBasisZero = 2,
    FinancialFieldMissing = 4,
    EconomicReturnUnverified = 8
}

public sealed record FinancialMetricDefinition(
    string Key, string Name, string Meaning, string Source, string Currency,
    string Calculation, string Limitations);

public sealed record MetricCoverage(
    decimal? Value, decimal? ObservedSubtotal, string Currency,
    int ObservedCount, int ExpectedCount, bool Complete);

public sealed record OandaAccountInput(
    int AccountId, string AccountKey, string DisplayName, string Currency, DateTimeOffset ObservedAtUtc,
    decimal? Balance, decimal? Nav, decimal? UnrealizedPl, decimal? RealizedPlLifetime,
    decimal? MarginUsed, decimal? MarginAvailable, decimal? FinancingLifetime, bool HasMissingFields);

public sealed record OandaAccountAnalytics(
    int AccountId, string AccountKey, string DisplayName, string Currency, DateTimeOffset ObservedAtUtc,
    IReadOnlyDictionary<string, decimal?> Values,
    decimal? MarginUtilizationPercent,
    decimal? EquityAllocationPercent,
    decimal? NavVersusOriginalFunding,
    decimal? NavReconciliationDifference,
    bool? NavReconciles,
    bool HasMissingFields,
    bool InvestmentReturnVerified);

public sealed record OandaPortfolioAnalytics(
    string Currency, DateTimeOffset? ObservedAtUtc, int ReportedAccounts, int ExpectedAccounts,
    bool Complete, decimal OriginalFundingPerAccount, decimal InitialAllocationPerAccount,
    decimal TotalOriginalFunding, decimal TotalInitialAllocation,
    IReadOnlyDictionary<string, MetricCoverage> Metrics,
    IReadOnlyList<OandaAccountAnalytics> Accounts,
    bool InvestmentReturnVerified);

public sealed record AlpacaPositionInput(
    string Symbol, decimal? Quantity, decimal? CurrentPrice, decimal? AverageEntryPrice,
    decimal? MarketValue, decimal? CostBasis, decimal? UnrealizedPl, PositionDataQualityFlags DataQualityFlags);

public sealed record AlpacaPositionAnalytics(
    string Symbol, decimal? Quantity, decimal? CurrentPrice, decimal? AverageEntryPrice,
    decimal? MarketValue, decimal? CostBasis, decimal? BrokerUnrealizedPl,
    decimal? AllocationOfEquityPercent, bool EconomicReturnVerified, PositionDataQualityFlags DataQualityFlags);

public sealed record AlpacaPortfolioAnalytics(
    string AccountName, string Currency, DateTimeOffset ObservedAtUtc,
    DateTimeOffset AccountResponseObservedAtUtc, DateTimeOffset PositionsResponseObservedAtUtc,
    decimal? PortfolioValue, decimal? LongMarketValue, decimal? ShortMarketValue,
    decimal? Equity, decimal? Cash, decimal? BuyingPower, decimal? CryptoBuyingPower,
    decimal? BrokerPositionMarketValue, decimal? SummedPositionMarketValue,
    decimal? CashAllocationPercent, decimal? PositionValueReconciliationDifference,
    bool? PositionValueReconciles, decimal? EquityComponentReconciliationDifference,
    bool? EquityComponentsReconcile, bool PositionValuesComplete,
    IReadOnlyList<AlpacaPositionAnalytics> Positions,
    bool InvestmentReturnVerified, string? ReconciliationWarning)
{
    /// <summary>Sum of broker-reported unrealised P/L only when every returned position has the metric.</summary>
    public decimal? BrokerUnrealizedPl => Positions.Count > 0 && Positions.All(position => position.BrokerUnrealizedPl.HasValue)
        ? Positions.Sum(position => position.BrokerUnrealizedPl!.Value)
        : null;
}

public sealed record ObservedFinancialPoint(DateTimeOffset ObservedAtUtc, decimal? Value, int ObservedAccounts, int ExpectedAccounts);

public sealed record FinancialHistoryPoint(
    DateTimeOffset ObservedAtUtc, decimal? Value, decimal? ObservedChange,
    decimal? DrawdownAmount, decimal? DrawdownPercent,
    int ObservedAccounts, int ExpectedAccounts, bool Complete);

public sealed record FinancialHistoryAnalytics(
    string Currency, string Metric, DateTimeOffset? EarliestAtUtc, DateTimeOffset? LatestAtUtc,
    int PointCount, long MissingHourlyBuckets, bool LatestObservationStale,
    bool DrawdownAvailable, IReadOnlyList<FinancialHistoryPoint> Points);
