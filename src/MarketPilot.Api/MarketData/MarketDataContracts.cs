namespace MarketPilot.Api.MarketData;

public sealed record MarketInstrumentSummary(
    string Symbol, string Name, string Provider, string InstrumentType, string Currency,
    decimal? Price, decimal? PreviousSessionClose, decimal? SessionOpen, decimal? SessionHigh, decimal? SessionLow,
    decimal? Change, decimal? ChangePercent, decimal? SevenDayChangePercent, decimal? ThirtyDayChangePercent,
    bool? IsTradeable, string TradingStatus, DateTimeOffset? ObservedAtUtc, DateTimeOffset RetrievedAtUtc,
    bool IsStale, string Source, string SessionDefinition, string? Limitation);

public sealed record MarketCandle(
    DateTimeOffset TimeUtc, decimal Open, decimal High, decimal Low, decimal Close, decimal? Volume, bool IsComplete = true);

public sealed record MarketInstrumentHistory(
    string Symbol, string Name, string Currency, string Provider, string Source,
    string SessionDefinition, DateTimeOffset RetrievedAtUtc, string Resolution, IReadOnlyList<MarketCandle> Candles,
    string? Limitation);

public sealed record MarketOverviewResponse(
    DateTimeOffset RetrievedAtUtc, IReadOnlyList<MarketInstrumentSummary> Instruments,
    IReadOnlyList<string> Warnings);

public sealed class MarketDataOptions
{
    public int CacheSeconds { get; set; } = 60;
    public int HistoricalCacheSeconds { get; set; } = 300;
    public int MaximumHistoryDays { get; set; } = 365;
}
