namespace MarketPilot.Api.PublicMarket;

public sealed record PublicMarketInstrument(
    string Provider,
    string Symbol,
    string Name,
    string QuoteCurrency,
    decimal? LatestPrice,
    decimal? ChangePercent,
    string? MarketStatus,
    DateTimeOffset? ObservedAtUtc,
    string? DataSource,
    string Freshness);

public sealed record PublicMarketOverviewResponse(
    bool DataPublicationEnabled,
    string Status,
    string Explanation,
    DateTimeOffset GeneratedAtUtc,
    IReadOnlyList<PublicMarketInstrument> Instruments);
