namespace MarketPilot.Api.History;

public sealed record HistoryInstrument(
    string Symbol,
    string DisplayName,
    long RecordCount,
    DateTime? EarliestRecorded,
    DateTime? LatestRecorded,
    decimal? LatestValue,
    decimal? MinimumValue,
    decimal? MaximumValue);

public sealed record HistoryPoint(DateTime Timestamp, decimal Value, int SourceRowsInBucket);

public sealed record HistorySeries(
    string Symbol,
    string DisplayName,
    long SourceRecordCount,
    int ReturnedPointCount,
    long MissingCalendarBuckets,
    DateTime? EarliestRecorded,
    DateTime? LatestRecorded,
    decimal? LatestValue,
    decimal? MinimumValue,
    decimal? MaximumValue,
    IReadOnlyList<HistoryPoint> Points);

public sealed record HistorySummary(
    string Provider,
    string Source,
    string MetricDefinition,
    string? CurrencyCode,
    string TimestampSemantics,
    long RecordCount,
    DateTime? EarliestRecorded,
    DateTime? LatestRecorded,
    int InstrumentCount,
    IReadOnlyList<HistoryInstrument> Instruments,
    string DataQualityNote);

public sealed record HistorySeriesResponse(
    string Provider,
    string Source,
    string MetricDefinition,
    string? CurrencyCode,
    string TimestampSemantics,
    string Aggregation,
    DateTime? RequestedStart,
    DateTime? RequestedEnd,
    long SourceRecordCount,
    int ReturnedPointCount,
    int DuplicateBuckets,
    long MissingCalendarBuckets,
    double SqlQueryMilliseconds,
    IReadOnlyList<HistorySeries> Series,
    string DataQualityNote);

public sealed class HistoryRequestException(string message, string field) : Exception(message)
{
    public string Field { get; } = field;
}

