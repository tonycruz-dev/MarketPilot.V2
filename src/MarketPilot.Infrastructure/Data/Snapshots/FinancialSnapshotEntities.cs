using MarketPilot.Core.Financial;

namespace MarketPilot.Infrastructure.Data.Snapshots;

public sealed class BrokerProvider
{
    public int Id { get; set; }
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public ICollection<BrokerAccount> Accounts { get; set; } = [];
}

public sealed class BrokerAccount
{
    public int Id { get; set; }
    public int BrokerProviderId { get; set; }
    public string AccountKey { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Currency { get; set; } = "";
    public bool IncludedInPortfolio { get; set; } = true;
    public BrokerProvider Provider { get; set; } = null!;
    public ICollection<AccountSnapshot> Snapshots { get; set; } = [];
}

public sealed class TradingInstrument
{
    public int Id { get; set; }
    public string ProviderKey { get; set; } = "";
    public string Symbol { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string AssetClass { get; set; } = "";
    public string? QuoteCurrency { get; set; }
}

public sealed class CollectionRun
{
    public long Id { get; set; }
    public int BrokerProviderId { get; set; }
    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
    public string Status { get; set; } = "Running";
    public int AccountCount { get; set; }
    public int PositionCount { get; set; }
    public string? SafeSummary { get; set; }
}

public sealed class AccountSnapshot
{
    public long Id { get; set; }
    public int BrokerAccountId { get; set; }
    public long CollectionRunId { get; set; }
    public DateTimeOffset CollectedAtUtc { get; set; }
    public DateTimeOffset? BrokerObservedAtUtc { get; set; }
    public DateTime CollectionHourUtc { get; set; }
    public string Currency { get; set; } = "";
    public decimal? Balance { get; set; }
    public decimal? Nav { get; set; }
    public decimal? RealizedPlLifetime { get; set; }
    public decimal? RealizedPlSinceReset { get; set; }
    public decimal? UnrealizedPl { get; set; }
    public decimal? MarginUsed { get; set; }
    public decimal? MarginAvailable { get; set; }
    public decimal? PositionValue { get; set; }
    public decimal? FinancingLifetime { get; set; }
    public decimal? Equity { get; set; }
    public decimal? Cash { get; set; }
    public decimal? BuyingPower { get; set; }
    public decimal? CryptoBuyingPower { get; set; }
    public decimal? DailyUnrealizedPl { get; set; }
    public bool HasMissingFields { get; set; }
    public BrokerAccount Account { get; set; } = null!;
    public ICollection<PositionSnapshot> Positions { get; set; } = [];
}

public sealed class PositionSnapshot
{
    public long Id { get; set; }
    public long AccountSnapshotId { get; set; }
    public int TradingInstrumentId { get; set; }
    public string Currency { get; set; } = "";
    public decimal? LongQuantity { get; set; }
    public decimal? ShortQuantity { get; set; }
    public decimal? Quantity { get; set; }
    public decimal? QuantityAvailable { get; set; }
    public decimal? CurrentPrice { get; set; }
    public decimal? LongAveragePrice { get; set; }
    public decimal? ShortAveragePrice { get; set; }
    public decimal? AverageEntryPrice { get; set; }
    public decimal? MarketValue { get; set; }
    public decimal? CostBasis { get; set; }
    public decimal? UnrealizedPl { get; set; }
    public decimal? RealizedPlLifetime { get; set; }
    public decimal? UnrealizedPlPercent { get; set; }
    public decimal? DailyUnrealizedPl { get; set; }
    public decimal? MarginUsed { get; set; }
    public decimal? Financing { get; set; }
    public int DataQualityFlags { get; set; }
}

public sealed class CollectionError
{
    public long Id { get; set; }
    public long CollectionRunId { get; set; }
    public int? BrokerAccountId { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; }
    public string Category { get; set; } = "ProviderFailure";
    public string SafeMessage { get; set; } = "";
}
