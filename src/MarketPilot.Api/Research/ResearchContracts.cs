using MarketPilot.Api.MarketData;

namespace MarketPilot.Api.Research;

public sealed record ResearchSourceStatus(string Publisher, string Status, string SourceUrl, int ItemCount, string? Limitation);

public sealed record FinancialNewsItem(
    string Headline,
    string Publisher,
    string SourceUrl,
    DateTimeOffset? PublishedAtUtc,
    DateTimeOffset? EventAtUtc,
    string[] RelatedInstruments,
    string FactualSummary,
    string SourceId);

public sealed record EconomicCalendarEvent(
    string EventId,
    string Title,
    string Publisher,
    string SourceUrl,
    DateOnly EventDate,
    DateOnly? EndDate,
    DateTimeOffset? EventAtUtc,
    string EventTimeZone,
    string Status,
    string Certainty,
    string[] Categories);

public sealed record ResearchCitation(
    string Publisher,
    string Headline,
    string Url,
    DateTimeOffset? PublishedAtUtc,
    DateOnly? EventDate = null,
    string? EventTimeZone = null);

public sealed record OfficialNewsResponse(
    DateTimeOffset RetrievedAtUtc,
    string? Query,
    IReadOnlyList<FinancialNewsItem> Items,
    IReadOnlyList<ResearchSourceStatus> Sources,
    IReadOnlyList<string> Limitations);

public sealed record EconomicCalendarResponse(
    DateTimeOffset RetrievedAtUtc,
    int LookAheadDays,
    IReadOnlyList<EconomicCalendarEvent> Events,
    IReadOnlyList<ResearchSourceStatus> Sources,
    IReadOnlyList<string> Limitations);

public sealed record ResearchBriefingResponse(
    DateTimeOffset RetrievedAtUtc,
    string Coverage,
    IReadOnlyList<FinancialNewsItem> News,
    IReadOnlyList<EconomicCalendarEvent> UpcomingEvents,
    IReadOnlyList<ResearchSourceStatus> Sources,
    IReadOnlyList<string> Limitations);

public sealed record DailyMarketBriefingResponse(
    DateTimeOffset RetrievedAtUtc,
    IReadOnlyList<MarketInstrumentSummary> OandaCfds,
    IReadOnlyList<MarketInstrumentSummary> AlpacaCrypto,
    IReadOnlyList<FinancialNewsItem> News,
    IReadOnlyList<EconomicCalendarEvent> UpcomingEvents,
    IReadOnlyList<ResearchSourceStatus> Sources,
    IReadOnlyList<string> Limitations,
    bool PrivatePortfolioIncluded,
    bool ProviderPricesDisclosedToAi);

public sealed record OfficialNewsToolRequest(string? Query, int Limit = 8);
public sealed record EconomicEventsToolRequest(int Days = 7);
public sealed record HistoryComparisonToolRequest(IReadOnlyList<string> Symbols, int Days = 30);
public sealed record HistoricalMarketResearchResult(
    string Symbol,
    string Name,
    string Currency,
    string Provider,
    string Source,
    string ReferencePeriod,
    DateTimeOffset? FirstObservationAtUtc,
    DateTimeOffset? LastObservationAtUtc,
    DateTimeOffset RetrievedAtUtc,
    decimal? HistoricalHigh,
    decimal? HistoricalLow,
    decimal? PriceChangePercent,
    int ObservationCount,
    bool IsStale,
    string SessionDefinition,
    IReadOnlyList<MarketCandle> Candles,
    string? Limitation);
