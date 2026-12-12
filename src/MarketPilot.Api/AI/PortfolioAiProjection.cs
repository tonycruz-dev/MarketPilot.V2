using MarketPilot.Api.Analytics;
using MarketPilot.Core.Financial;

namespace MarketPilot.Api.AI;

/// <summary>Minimises analytics DTOs before they can cross the Copilot tool boundary.</summary>
public static class PortfolioAiProjection
{
    public static OandaAccountAiView OandaAccount(OandaAccountAnalytics value, bool isStale, string collectionStatus) => new(
        "OANDA Practice", value.DisplayName, value.Currency, value.ObservedAtUtc, isStale, collectionStatus,
        value.Values, value.MarginUtilizationPercent, value.EquityAllocationPercent, value.NavVersusOriginalFunding,
        value.NavReconciliationDifference, value.NavReconciles, value.InvestmentReturnVerified,
        value.HasMissingFields, 0);

    public static OandaAccountAiView OandaAccount(AnalyticsAccountResponse value) => new(
        value.Provider, value.AccountName, value.Currency, value.ObservedAtUtc, value.IsStale,
        value.CollectionStatus, value.Values, value.MarginUtilizationPercent, value.EquityAllocationPercent,
        value.NavVersusOriginalFunding, value.NavReconciliationDifference, value.NavReconciles,
        value.EconomicReturnVerified, value.HasMissingFields, value.QualityFlagCount);

    public static AlpacaAllocationAiView AlpacaAllocation(AnalyticsAllocationResponse value) => new(
        value.Currency, value.Basis, value.ObservedAtUtc, value.IsStale, value.Complete,
        value.AccountEquity, value.Cash, value.CashAllocationPercent,
        value.BrokerPositionMarketValue, value.SummedPositionMarketValue,
        value.PositionValueReconciliationDifference, value.PositionValueReconciles,
        value.Positions.Select(position => new AlpacaPositionAiView(position.Symbol, value.Currency, position.Quantity,
            position.MarketValue, position.AllocationOfEquityPercent, position.EconomicReturnVerified,
            position.DataQualityFlags.ToString())).ToArray());
}

public sealed record OandaAccountAiView(string Provider, string AccountName, string Currency, DateTimeOffset? ObservedAtUtc,
    bool IsStale, string CollectionStatus, IReadOnlyDictionary<string, decimal?> Values, decimal? MarginUtilizationPercent,
    decimal? EquityAllocationPercent, decimal? NavVersusOriginalFunding, decimal? NavReconciliationDifference,
    bool? NavReconciles, bool? EconomicReturnVerified, bool HasMissingFields, int QualityFlagCount);

public sealed record AlpacaAllocationAiView(string Currency, string Basis, DateTimeOffset? ObservedAtUtc, bool IsStale,
    bool Complete, decimal? AccountEquity, decimal? Cash, decimal? CashAllocationPercent,
    decimal? BrokerPositionMarketValue, decimal? SummedPositionMarketValue,
    decimal? PositionValueReconciliationDifference, bool? PositionValueReconciles,
    IReadOnlyList<AlpacaPositionAiView> Positions);

public sealed record AlpacaPositionAiView(string Symbol, string Currency, decimal? Quantity, decimal? MarketValue,
    decimal? AllocationOfEquityPercent, bool EconomicReturnVerified, string DataQualityFlags);
