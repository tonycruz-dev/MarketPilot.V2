namespace MarketPilot.Api.Providers;

public sealed record ProviderEnvelope<T>(
    string Provider,
    string Source,
    string Availability,
    string? Currency,
    DateTimeOffset? RetrievedAtUtc,
    DateTimeOffset? LastSuccessfulAtUtc,
    bool IsCached,
    bool IsStale,
    IReadOnlyList<string> MissingConfiguration,
    string? Error,
    T? Data);

public sealed record OandaPortfolio(
    int ConfiguredAccountCount,
    int AvailableAccountCount,
    decimal OriginalFundingPerAccount,
    decimal InitialAllocationPerAccount,
    decimal? TotalOriginalFunding,
    decimal? TotalInitialAllocation,
    decimal? TotalBalance,
    decimal? TotalNav,
    decimal? TotalRealizedPl,
    decimal? TotalUnrealizedPl,
    decimal? TotalMarginUsed,
    decimal? TotalMarginAvailable,
    decimal? TotalOpenPositionValue,
    decimal? TotalFinancing,
    IReadOnlyList<OandaAccountSnapshot> Accounts);

public sealed record OandaAccountSnapshot(
    string InstrumentSymbol,
    string DisplayName,
    string? AccountCurrency,
    string? Availability,
    decimal? Balance,
    decimal? Nav,
    decimal? RealizedPlLifetime,
    decimal? RealizedPlSinceReset,
    decimal? UnrealizedPl,
    decimal? MarginUsed,
    decimal? MarginAvailable,
    decimal? OpenPositionValue,
    decimal? FinancingLifetime,
    DateTimeOffset? AccountCreatedAt,
    IReadOnlyList<OandaPositionSnapshot> Positions,
    string? SafeError);

public sealed record OandaPositionSnapshot(
    string Instrument,
    decimal? LongUnits,
    decimal? ShortUnits,
    decimal? LongAveragePrice,
    decimal? ShortAveragePrice,
    decimal? UnrealizedPl,
    decimal? RealizedPlLifetime,
    decimal? MarginUsed,
    decimal? Financing);

public sealed record AlpacaPortfolio(
    string AccountLabel,
    string? Currency,
    string? AccountStatus,
    decimal? Equity,
    decimal? Cash,
    decimal? BuyingPower,
    decimal? CryptoBuyingPower,
    decimal? PositionMarketValue,
    DateTimeOffset AccountResponseObservedAtUtc,
    DateTimeOffset PositionsResponseObservedAtUtc,
    decimal? PortfolioValue,
    decimal? LongMarketValue,
    decimal? ShortMarketValue,
    IReadOnlyList<AlpacaPositionSnapshot> Positions,
    IReadOnlyList<AlpacaBasisReview> BasisReviews);

public sealed record AlpacaPositionSnapshot(
    string Symbol,
    string AssetClass,
    decimal? Quantity,
    decimal? QuantityAvailable,
    decimal? AverageEntryPrice,
    decimal? CurrentPrice,
    decimal? MarketValue,
    decimal? CostBasis,
    decimal? UnrealizedPl,
    decimal? UnrealizedPlPercent,
    decimal? DailyUnrealizedPl,
    decimal? PortfolioAllocation);

public sealed record AlpacaBasisReview(
    string Symbol,
    bool AverageEntryPriceIsZero,
    bool CostBasisIsZero,
    int MatchingFillCount,
    decimal? NetFillQuantity,
    DateTimeOffset? EarliestFillAtUtc,
    DateTimeOffset? LatestFillAtUtc,
    bool ActivityHistoryComplete,
    string Finding);

public sealed record AlpacaFill(
    string Symbol,
    string Side,
    decimal? Quantity,
    decimal? Price,
    DateTimeOffset? TransactionTimeUtc);

public sealed record AlpacaActivityReview(
    int FillCount,
    bool Truncated,
    IReadOnlyList<AlpacaFill> Fills,
    string Finding);

public sealed record ProviderStatus(
    string Provider,
    string Availability,
    DateTimeOffset? LastSuccessfulAtUtc,
    bool IsStale,
    IReadOnlyList<string> MissingConfiguration,
    string? Error);

public sealed class ProviderCallException(string message, int? statusCode = null) : Exception(message)
{
    public int? StatusCode { get; } = statusCode;
}
