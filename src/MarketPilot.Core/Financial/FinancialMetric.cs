namespace MarketPilot.Core.Financial;

public enum FinancialMetricKind
{
    MarketValue,
    AccountBalance,
    NetAssetValue,
    RealisedProfitLoss,
    UnrealisedProfitLoss,
    TradingAllocation,
    OriginalFunding
}

public enum MetricAvailability
{
    Available,
    Unavailable,
    Unverified
}

/// <summary>A sourced measurement. An unavailable measurement has no numeric value.</summary>
public sealed record FinancialMetric(
    FinancialMetricKind Kind,
    decimal? Value,
    CurrencyCode Currency,
    DateTimeOffset? ObservedAt,
    string Source,
    MetricAvailability Availability)
{
    public static FinancialMetric Unavailable(FinancialMetricKind kind, CurrencyCode currency, string source) =>
        new(kind, null, currency, null, source, MetricAvailability.Unavailable);
}
