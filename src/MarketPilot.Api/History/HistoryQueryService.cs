using System.Diagnostics;
using System.Data;
using MarketPilot.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MarketPilot.Api.History;

public sealed class HistoryQueryService(LegacyHistoryDbContext db)
{
    public const int MaximumPoints = 120_000;
    private const string TimestampSemantics = "SQL datetime2(7), timezone/offset not stored; displayed without UTC conversion.";
    private const string Metric = "Legacy TotalAmount: stored unrealised P/L snapshot, rounded to two decimals by the collector. Not NAV, balance, market value, realised P/L, or total return.";
    private static readonly DateTime Epoch = new(2000, 1, 3, 0, 0, 0, DateTimeKind.Unspecified); // Monday.
    private static readonly DateTime MislabelledAave = new(2025, 9, 16, 20, 0, 0, DateTimeKind.Unspecified);
    private static readonly string[] KnownCryptoSymbols = ["AAVEUSD", "BCHUSD", "BTCUSD", "DOTUSD", "ETHUSD", "LINKUSD", "LTCUSD", "SOLUSD", "USDTUSD"];

    public Task<HistorySummary> GetSummaryAsync(string provider, CancellationToken cancellationToken) =>
        provider == "indices" ? GetIndexSummaryAsync(cancellationToken) : GetCryptoSummaryAsync(cancellationToken);

    public async Task<HistorySeriesResponse> GetSeriesAsync(
        string provider,
        IReadOnlyCollection<string> symbols,
        DateOnly? start,
        DateOnly? end,
        string aggregation,
        int limit,
        CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        aggregation = ResolveAggregation(aggregation, start, end);
        if (provider == "indices")
        {
            var selected = await GetSelectedIndexSymbolsAsync(symbols, cancellationToken);
            var data = await GetSeriesDataAsync("indices", selected, start, end, aggregation, limit, cancellationToken);
            clock.Stop();
            return ToResponse("OANDA", "dbo.AccountDisplays joined to dbo.DailyFinancials", data, aggregation, start, end, clock.Elapsed.TotalMilliseconds,
                "Eight independent instruments. Historical currency is not stored in the snapshot; GBP is confirmed for current accounts only. Do not sum across accounts.");
        }

        var selectedCrypto = await GetSelectedCryptoSymbolsAsync(symbols, cancellationToken);
        var cryptoData = await GetSeriesDataAsync("crypto", selectedCrypto, start, end, aggregation, limit, cancellationToken);
        clock.Stop();
        return ToResponse("Alpaca Crypto Demo · Paper", "dbo.AccountDisplayCryptos", cryptoData, aggregation, start, end, clock.Elapsed.TotalMilliseconds,
            "Historical account attribution and row currency are not stored. USD describes the current Crypto Demo account; it is not asserted as verified for every historical observation. USDTUSD is historical only.");
    }

    private static string ResolveAggregation(string aggregation, DateOnly? start, DateOnly? end)
    {
        if (!string.Equals(aggregation, "auto", StringComparison.OrdinalIgnoreCase)) return aggregation;
        // Legacy timestamps have no verified timezone. Auto uses the explicit date span only;
        // all-time and one-sided ranges use daily observations rather than guessing an endpoint.
        return start is { } from && end is { } to && to.DayNumber - from.DayNumber <= 30 ? "hourly" : "daily";
    }

    private async Task<HistorySummary> GetIndexSummaryAsync(CancellationToken ct)
    {
        const string sql = """
            WITH Aggregates AS (
                SELECT d.[Instruments] AS [Symbol], COUNT_BIG(*) AS [RecordCount],
                    MIN(a.[CurrentDate]) AS [Earliest], MAX(a.[CurrentDate]) AS [Latest],
                    MIN(a.[TotalAmount]) AS [Minimum], MAX(a.[TotalAmount]) AS [Maximum]
                FROM {TABLE} AS a INNER JOIN {SCHEMA}.[DailyFinancials] AS d ON a.[DailyFinancialId]=d.[Id]
                WHERE d.[Instruments] IS NOT NULL
                GROUP BY d.[Instruments]
            )
            SELECT aggregate.[Symbol],aggregate.[RecordCount],aggregate.[Earliest],aggregate.[Latest],
                latest.[Value],aggregate.[Minimum],aggregate.[Maximum]
            FROM Aggregates AS aggregate
            CROSS APPLY (
                SELECT TOP(1) a.[TotalAmount] AS [Value]
                FROM {TABLE} AS a INNER JOIN {SCHEMA}.[DailyFinancials] AS d ON a.[DailyFinancialId]=d.[Id]
                WHERE d.[Instruments]=aggregate.[Symbol]
                ORDER BY a.[CurrentDate] DESC,a.[Id] DESC
            ) AS latest
            ORDER BY aggregate.[Symbol];
            """;
        var rows = await ReadSummaryRowsAsync(sql, "AccountDisplays", ct);
        var instruments = rows.Select(row => new HistoryInstrument(row.Symbol, IndexName(row.Symbol), row.Count,
            row.Earliest, row.Latest, row.LatestValue, row.Minimum, row.Maximum)).ToArray();
        return new("OANDA", "dbo.AccountDisplays joined to dbo.DailyFinancials", Metric, null, TimestampSemantics,
            rows.Sum(row => row.Count), Min(rows.Select(row => row.Earliest)), Max(rows.Select(row => row.Latest)), instruments.Length,
            instruments, "Historical account currency is not stored. The current eight accounts are confirmed as GBP; historical values are reported as unqualified numeric amounts.");
    }

    private async Task<HistorySummary> GetCryptoSummaryAsync(CancellationToken ct)
    {
        var schema = QuoteIdentifier(db.Model.FindEntityType(typeof(AccountDisplayCryptoSnapshot))!.GetSchema() ?? "dbo");
        var sql = CryptoSummarySql(schema);
        var rows = await ReadSummaryRowsAsync(sql, "AccountDisplayCryptos", ct);
        var instruments = rows.Select(row => new HistoryInstrument(row.Symbol, CryptoName(row.Symbol), row.Count,
            row.Earliest, row.Latest, row.LatestValue, row.Minimum, row.Maximum)).ToArray();
        return new("Alpaca Crypto Demo · Paper", "dbo.AccountDisplayCryptos", Metric, null, TimestampSemantics,
            rows.Sum(row => row.Count), Min(rows.Select(row => row.Earliest)), Max(rows.Select(row => row.Latest)), instruments.Length,
            instruments, "Nine historical symbols are exposed, including USDTUSD. Legacy rows do not store currency or verified account attribution; no historical USD conversion is implied.");
    }

    private static string CryptoSummarySql(string schema) => $"""
        WITH Aggregates AS (
            SELECT {CryptoSymbolSql("[DisplayName]", "[CurrentDate]")} AS [Symbol], COUNT_BIG(*) AS [RecordCount],
                MIN([CurrentDate]) AS [Earliest], MAX([CurrentDate]) AS [Latest],
                MIN([TotalAmount]) AS [Minimum], MAX([TotalAmount]) AS [Maximum]
            FROM {schema}.[AccountDisplayCryptos]
            GROUP BY {CryptoSymbolSql("[DisplayName]", "[CurrentDate]")}
        )
        SELECT aggregate.[Symbol],aggregate.[RecordCount],aggregate.[Earliest],aggregate.[Latest],
            latest.[Value],aggregate.[Minimum],aggregate.[Maximum]
        FROM Aggregates AS aggregate
        CROSS APPLY (
            SELECT TOP(1) crypto.[TotalAmount] AS [Value]
            FROM {schema}.[AccountDisplayCryptos] AS crypto
            WHERE {CryptoSymbolSql("crypto.[DisplayName]", "crypto.[CurrentDate]")} = aggregate.[Symbol]
            ORDER BY crypto.[CurrentDate] DESC,crypto.[Id] DESC
        ) AS latest
        WHERE aggregate.[Symbol]<>N'UNKNOWN'
        ORDER BY aggregate.[Symbol];
        """;

    private async Task<HistoryInstrumentRow[]> ReadSummaryRowsAsync(string sql, string table, CancellationToken ct)
    {
        var schema = QuoteIdentifier(db.Model.FindEntityType(typeof(AccountDisplaySnapshot))!.GetSchema() ?? "dbo");
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = sql.Replace("{TABLE}", schema + ".[" + table + "]", StringComparison.Ordinal)
                .Replace("{SCHEMA}", schema, StringComparison.Ordinal);
            command.CommandTimeout = 30;
            await using var reader = await command.ExecuteReaderAsync(ct);
            var rows = new List<HistoryInstrumentRow>(16);
            while (await reader.ReadAsync(ct))
                rows.Add(new(reader.GetString(0), reader.GetInt64(1), reader.GetDateTime(2), reader.GetDateTime(3),
                    reader.GetDecimal(4), reader.GetDecimal(5), reader.GetDecimal(6)));
            return rows.ToArray();
        }
        finally { await db.Database.CloseConnectionAsync(); }
    }

    private async Task<SeriesQueryData> GetSeriesDataAsync(
        string provider, string[] symbols, DateOnly? start, DateOnly? end, string aggregation, int limit, CancellationToken ct)
    {
        var schema = QuoteIdentifier(db.Model.FindEntityType(typeof(AccountDisplaySnapshot))!.GetSchema() ?? "dbo");
        var table = provider == "crypto" ? QuoteIdentifier(db.Model.FindEntityType(typeof(AccountDisplayCryptoSnapshot))!.GetSchema() ?? "dbo") + ".[AccountDisplayCryptos]" : schema + ".[AccountDisplays]";
        var symbolExpression = provider == "crypto" ? CryptoSymbolSql("[c].[DisplayName]", "[c].[CurrentDate]") : "[d].[Instruments]";
        var timestamp = provider == "crypto" ? "[c].[CurrentDate]" : "[a].[CurrentDate]";
        var value = provider == "crypto" ? "[c].[TotalAmount]" : "[a].[TotalAmount]";
        var from = provider == "crypto" ? $"FROM {table} AS c" : $"FROM {table} AS a INNER JOIN {schema}.[DailyFinancials] AS d ON a.[DailyFinancialId]=d.[Id]";
        var bucketTimestamp = "[Timestamp]";
        var bucket = aggregation switch
        {
            "hourly" => $"CONVERT(datetime2(7),DATEADD(hour,DATEDIFF(hour,0,{bucketTimestamp}),0))",
            "daily" => $"CONVERT(datetime2(7),CONVERT(date,{bucketTimestamp}))",
            "weekly" => $"CONVERT(datetime2(7),DATEADD(day,-(DATEDIFF(day,CONVERT(date,'19000101'),CONVERT(date,{bucketTimestamp}))%7),CONVERT(date,{bucketTimestamp})))",
            "monthly" => $"CONVERT(datetime2(7),DATEFROMPARTS(YEAR({bucketTimestamp}),MONTH({bucketTimestamp}),1))",
            "yearly" => $"CONVERT(datetime2(7),DATEFROMPARTS(YEAR({bucketTimestamp}),1,1))",
            _ => bucketTimestamp
        };
        var filters = new List<string>();
        if (start.HasValue) filters.Add($"{timestamp}>=@Start");
        if (end.HasValue) filters.Add($"{timestamp}<@EndExclusive");
        if (symbols.Length > 0) filters.Add($"{symbolExpression} IN (SELECT LTRIM(RTRIM([value])) FROM STRING_SPLIT(@Symbols,N','))");
        if (provider == "crypto") filters.Add($"{symbolExpression}<>N'UNKNOWN'");
        var filterSql = filters.Count == 0 ? "" : "WHERE " + string.Join(" AND ", filters);
        var sql = $@"WITH Filtered AS (
    SELECT {(provider == "crypto" ? "[c].[Id]" : "[a].[Id]")} AS [Id], {symbolExpression} AS [Symbol], {timestamp} AS [Timestamp], {value} AS [Value]
    {from}
    {filterSql}
), Ranked AS (
    SELECT [Id],[Symbol],[Timestamp],[Value],{bucket} AS [Bucket],
           COUNT(*) OVER(PARTITION BY [Symbol],{bucket}) AS [BucketRows],
           ROW_NUMBER() OVER(PARTITION BY [Symbol],{bucket} ORDER BY [Timestamp] DESC,[Id] DESC) AS [BucketRank]
    FROM Filtered
), Totals AS (
    SELECT [Symbol],COUNT_BIG(*) AS [SourceCount],MIN([Timestamp]) AS [Earliest],MAX([Timestamp]) AS [Latest],MIN([Value]) AS [Minimum],MAX([Value]) AS [Maximum]
    FROM Filtered GROUP BY [Symbol]
)
SELECT TOP (@Take) r.[Symbol],r.[Timestamp],r.[Value],r.[BucketRows],t.[SourceCount],t.[Earliest],t.[Latest],t.[Minimum],t.[Maximum]
FROM Ranked r INNER JOIN Totals t ON t.[Symbol]=r.[Symbol]
WHERE r.[BucketRank]=1
ORDER BY r.[Timestamp],r.[Symbol]";
        sql += " OPTION (RECOMPILE, MAX_GRANT_PERCENT = 5);";

        await db.Database.OpenConnectionAsync(ct);
        try
        {
            var connection = db.Database.GetDbConnection();
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = 30;
            if (start is { } first) AddParameter(command, "@Start", DbType.DateTime2, first.ToDateTime(TimeOnly.MinValue));
            if (end is { } last) AddParameter(command, "@EndExclusive", DbType.DateTime2, last.AddDays(1).ToDateTime(TimeOnly.MinValue));
            if (symbols.Length > 0) AddParameter(command, "@Symbols", DbType.String, string.Join(',', symbols));
            AddParameter(command, "@Take", DbType.Int32, limit + 1);
            await using var reader = await command.ExecuteReaderAsync(ct);
            var rows = new List<(string Symbol, HistoryPoint Point, long Count, DateTime Earliest, DateTime Latest, decimal Minimum, decimal Maximum)>(Math.Min(limit, 100_000));
            while (await reader.ReadAsync(ct))
                rows.Add((reader.GetString(0), new HistoryPoint(reader.GetDateTime(1), reader.GetDecimal(2), reader.GetInt32(3)),
                    reader.GetInt64(4), reader.GetDateTime(5), reader.GetDateTime(6), reader.GetDecimal(7), reader.GetDecimal(8)));
            if (rows.Count > limit)
                throw new HistoryRequestException($"The result exceeds the {limit:N0} point limit. Narrow the date range or select a coarser aggregation.", "limit");
            var series = rows.GroupBy(row => row.Symbol).OrderBy(group => group.Key).Select(group =>
            {
                var first = group.First();
                var points = group.Select(row => row.Point).ToArray();
                return new HistorySeries(group.Key, provider == "indices" ? IndexName(group.Key) : CryptoName(group.Key), first.Count, points.Length,
                    MissingCalendarBucketCount(first.Earliest, first.Latest, aggregation, points.Length),
                    first.Earliest, first.Latest, points[^1].Value, first.Minimum, first.Maximum, points);
            }).ToArray();
            return new(series, series.Sum(item => item.SourceRecordCount), rows.Count, rows.Sum(row => row.Point.SourceRowsInBucket - 1));
        }
        finally { await db.Database.CloseConnectionAsync(); }
    }

    private static void AddParameter(System.Data.Common.DbCommand command, string name, DbType type, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.DbType = type;
        parameter.Value = value;
        if (type == DbType.String) parameter.Size = 4000;
        command.Parameters.Add(parameter);
    }

    private static string QuoteIdentifier(string value) => "[" + value.Replace("]", "]]", StringComparison.Ordinal) + "]";

    private static long MissingCalendarBucketCount(DateTime first, DateTime last, string aggregation, int observed)
    {
        if (aggregation == "raw") return 0;
        var expected = aggregation switch
        {
            "hourly" => (long)(new DateTime(last.Year, last.Month, last.Day, last.Hour, 0, 0) - new DateTime(first.Year, first.Month, first.Day, first.Hour, 0, 0)).TotalHours + 1,
            "daily" => (last.Date - first.Date).Days + 1L,
            "weekly" => (long)((MondayOf(last) - MondayOf(first)).Days / 7) + 1,
            "monthly" => (last.Year - first.Year) * 12L + last.Month - first.Month + 1,
            "yearly" => last.Year - first.Year + 1L,
            _ => observed
        };
        return Math.Max(0, expected - observed);
    }

    private static DateTime MondayOf(DateTime date) => date.Date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    private static string CryptoSymbolSql(string displayName, string timestamp) => $@"CASE
        WHEN {displayName}=N'Aave' OR ({displayName}=N'Tether' AND {timestamp}=CONVERT(datetime2(7),'2025-09-16T20:00:00.0000000')) THEN N'AAVEUSD'
        WHEN {displayName}=N'Tether' THEN N'USDTUSD'
        WHEN {displayName}=N'Bit-Cash' THEN N'BCHUSD' WHEN {displayName}=N'Bitcoin' THEN N'BTCUSD'
        WHEN {displayName}=N'Polkadot' THEN N'DOTUSD' WHEN {displayName}=N'Ethereum' THEN N'ETHUSD'
        WHEN {displayName}=N'Chainlink' THEN N'LINKUSD' WHEN {displayName}=N'Litecoin' THEN N'LTCUSD'
        WHEN {displayName}=N'Solana' THEN N'SOLUSD' ELSE N'UNKNOWN' END";

    private IQueryable<BucketInput> IndexSource(DateOnly? start, DateOnly? end)
    {
        var query = db.AccountDisplays.AsNoTracking().Join(db.DailyFinancials.AsNoTracking(), row => row.DailyFinancialId, daily => daily.Id,
            (row, daily) => new BucketInput { Id = row.Id, Symbol = daily.Instruments!, Timestamp = row.CurrentDate, Value = row.TotalAmount });
        return Filter(query.Where(row => row.Symbol != null), row => row.Timestamp, start, end);
    }

    private IQueryable<BucketInput> CryptoSource(DateOnly? start, DateOnly? end)
    {
        var query = db.AccountDisplayCryptos.AsNoTracking().Select(row => new BucketInput
        {
            Id = row.Id,
            Symbol = row.DisplayName == "Aave" || (row.DisplayName == "Tether" && row.CurrentDate == MislabelledAave) ? "AAVEUSD" :
                row.DisplayName == "Tether" ? "USDTUSD" :
                row.DisplayName == "Bit-Cash" ? "BCHUSD" : row.DisplayName == "Bitcoin" ? "BTCUSD" :
                row.DisplayName == "Polkadot" ? "DOTUSD" : row.DisplayName == "Ethereum" ? "ETHUSD" :
                row.DisplayName == "Chainlink" ? "LINKUSD" : row.DisplayName == "Litecoin" ? "LTCUSD" :
                row.DisplayName == "Solana" ? "SOLUSD" : "UNKNOWN",
            Timestamp = row.CurrentDate,
            Value = row.TotalAmount
        });
        return Filter(query, row => row.Timestamp, start, end).Where(row => row.Symbol != "UNKNOWN");
    }

    private static IQueryable<T> Filter<T>(IQueryable<T> source, System.Linq.Expressions.Expression<Func<T, DateTime>> timestamp, DateOnly? start, DateOnly? end)
    {
        var p = timestamp.Parameters[0];
        var body = timestamp.Body;
        if (start is { } from)
            source = source.Where(System.Linq.Expressions.Expression.Lambda<Func<T, bool>>(
                System.Linq.Expressions.Expression.GreaterThanOrEqual(body, System.Linq.Expressions.Expression.Constant(from.ToDateTime(TimeOnly.MinValue))), p));
        if (end is { } to)
            source = source.Where(System.Linq.Expressions.Expression.Lambda<Func<T, bool>>(
                System.Linq.Expressions.Expression.LessThan(body, System.Linq.Expressions.Expression.Constant(to.AddDays(1).ToDateTime(TimeOnly.MinValue))), p));
        return source;
    }

    private async Task<string[]> GetSelectedIndexSymbolsAsync(IReadOnlyCollection<string> symbols, CancellationToken ct)
    {
        if (symbols.Count == 0) return [];
        var available = await db.DailyFinancials.AsNoTracking().Select(row => row.Instruments!).Distinct().ToArrayAsync(ct);
        return SelectSymbols(symbols, available);
    }

    private Task<string[]> GetSelectedCryptoSymbolsAsync(IReadOnlyCollection<string> symbols, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(symbols.Count == 0 ? Array.Empty<string>() : SelectSymbols(symbols, KnownCryptoSymbols));
    }

    private static string[] SelectSymbols(IReadOnlyCollection<string> requested, string[] available)
    {
        if (requested.Count == 0) return available;
        var unknown = requested.Except(available, StringComparer.OrdinalIgnoreCase).ToArray();
        if (unknown.Length > 0) throw new HistoryRequestException($"Unknown instrument symbol(s): {string.Join(", ", unknown)}.", "symbols");
        return requested.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static HistorySeriesResponse ToResponse(string provider, string source, SeriesQueryData data, string aggregation,
        DateOnly? start, DateOnly? end, double queryMs, string note) =>
        new(provider, source, Metric, null, TimestampSemantics, aggregation,
            start?.ToDateTime(TimeOnly.MinValue), end?.ToDateTime(TimeOnly.MaxValue), data.SourceRecordCount,
            data.ReturnedPointCount, data.DuplicateBuckets, data.Series.Sum(item => item.MissingCalendarBuckets), queryMs, data.Series, note + " Missing calendar buckets include expected closures and have no market-calendar adjustment.");

    private static DateTime? Min(IEnumerable<DateTime> values) => values.DefaultIfEmpty().Min() is var value && value != default ? value : null;
    private static DateTime? Max(IEnumerable<DateTime> values) => values.DefaultIfEmpty().Max() is var value && value != default ? value : null;
    public static string IndexName(string symbol) => symbol switch
    {
        "AU200_AUD" => "Australia 200", "CN50_USD" => "China 50", "EU50_EUR" => "Europe 50", "JP225_USD" => "Japan 225",
        "NAS100_USD" => "US Nasdaq 100", "SPX500_USD" => "US S&P 500", "UK100_GBP" => "UK 100", "US30_USD" => "US Wall Street 30", _ => symbol
    };
    public static string CryptoName(string symbol) => symbol switch
    {
        "AAVEUSD" => "Aave", "BCHUSD" => "Bitcoin Cash", "BTCUSD" => "Bitcoin", "DOTUSD" => "Polkadot", "ETHUSD" => "Ethereum",
        "LINKUSD" => "Chainlink", "LTCUSD" => "Litecoin", "SOLUSD" => "Solana", "USDTUSD" => "Tether", _ => symbol
    };

    private sealed class BucketInput { public int Id { get; set; } public string Symbol { get; set; } = ""; public DateTime Timestamp { get; set; } public decimal Value { get; set; } public int Bucket { get; set; } }
    private sealed class BucketGroup { public string Symbol { get; set; } = ""; public int Bucket { get; set; } public int LatestId { get; set; } public int SourceRows { get; set; } }
    private sealed class PickedBucket { public string Symbol { get; set; } = ""; public int Bucket { get; set; } public DateTime Timestamp { get; set; } public decimal Value { get; set; } public int SourceRows { get; set; } }
    private sealed record HistoryInstrumentRow(string Symbol, long Count, DateTime Earliest, DateTime Latest, decimal LatestValue, decimal Minimum, decimal Maximum);
    private sealed record SeriesQueryData(HistorySeries[] Series, long SourceRecordCount, int ReturnedPointCount, int DuplicateBuckets);
}
