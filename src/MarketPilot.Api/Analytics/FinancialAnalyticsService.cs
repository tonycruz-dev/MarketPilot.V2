using MarketPilot.Core.Financial;
using MarketPilot.Api.Providers;
using MarketPilot.Infrastructure.Data.Snapshots;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MarketPilot.Api.Analytics;

public sealed record AnalyticsProviderResponse<T>(
    string Provider, string Dataset, string Availability, DateTimeOffset? ObservedAtUtc,
    bool IsCached, bool IsStale, T? Data, string? SafeMessage);

public sealed record AnalyticsAccountResponse(
    string Provider, string Dataset, int AccountId, string AccountName, string AccountKey,
    string Currency, DateTimeOffset? ObservedAtUtc, bool IsStale, string CollectionStatus,
    IReadOnlyDictionary<string, decimal?> Values,
    decimal? MarginUtilizationPercent, decimal? EquityAllocationPercent,
    decimal? NavVersusOriginalFunding, decimal? NavReconciliationDifference,
    bool? NavReconciles, bool? EconomicReturnVerified, bool HasMissingFields,
    int PositionCount, int QualityFlagCount);

public sealed record AnalyticsAllocationResponse(
    string Provider, string Currency, string Basis, DateTimeOffset? ObservedAtUtc,
    bool IsStale, bool Complete, decimal? AccountEquity, decimal? Cash,
    decimal? CashAllocationPercent, decimal? BrokerPositionMarketValue,
    decimal? SummedPositionMarketValue, decimal? PositionValueReconciliationDifference,
    bool? PositionValueReconciles, decimal? EquityComponentReconciliationDifference,
    bool? EquityComponentsReconcile, IReadOnlyList<AlpacaPositionAnalytics> Positions);

public sealed record AnalyticsHistoryResponse(
    string Dataset, string Provider, string Metric, string Currency, string Source,
    string TimestampSemantics, bool DuplicateObservationsPreserved,
    FinancialHistoryAnalytics History, string Limitations);

/// <summary>Maps provider and V2 snapshot data to the pure Core analytics calculations.</summary>
public sealed class FinancialAnalyticsService(
    IDbContextFactory<FinancialSnapshotDbContext> snapshotFactory,
    OandaProviderService oanda,
    AlpacaProviderService alpaca,
    IOptionsMonitor<OandaProviderOptions> oandaOptions,
    IOptionsMonitor<OandaBusinessOptions> oandaBusiness,
    TimeProvider clock)
{
    private const string OandaKey = "OANDA";
    private const string AlpacaKey = "ALPACA";
    private static readonly TimeSpan StaleAfter = TimeSpan.FromHours(2);

    public IReadOnlyList<FinancialMetricDefinition> GetMetricDictionary() => FinancialAnalyticsCalculator.MetricDictionary;

    public async Task<AnalyticsProviderResponse<OandaPortfolioAnalytics>> GetLiveOandaAsync(CancellationToken ct)
    {
        var envelope = await oanda.GetPortfolioAsync(false, ct);
        if (envelope.Data is null)
            return new("OANDA Practice", "Live broker response", envelope.Availability, envelope.RetrievedAtUtc,
                envelope.IsCached, envelope.IsStale, null, envelope.Error ?? "No usable provider data was returned.");
        var input = envelope.Data.Accounts.Select((account, index) => new OandaAccountInput(
            index + 1, account.InstrumentSymbol, account.DisplayName, account.AccountCurrency ?? "",
            envelope.RetrievedAtUtc ?? clock.GetUtcNow(), account.Balance, account.Nav, account.UnrealizedPl,
            account.RealizedPlLifetime, account.MarginUsed, account.MarginAvailable, account.FinancingLifetime,
            account.Balance is null || account.Nav is null || account.UnrealizedPl is null || account.RealizedPlLifetime is null ||
            account.MarginUsed is null || account.MarginAvailable is null || account.FinancingLifetime is null))
            .Where(x => x.Currency.Length > 0).ToArray();
        var summary = FinancialAnalyticsCalculator.CalculateOanda(input, ExpectedOandaAccounts,
            oandaBusiness.CurrentValue.OriginalDemoFundingPerAccount,
            oandaBusiness.CurrentValue.InitialTradingAllocationPerAccount);
        return new("OANDA Practice", "Live broker response", envelope.Availability, envelope.RetrievedAtUtc,
            envelope.IsCached, envelope.IsStale, summary, envelope.Error);
    }

    public async Task<AnalyticsProviderResponse<AlpacaPortfolioAnalytics>> GetLiveAlpacaAsync(CancellationToken ct)
    {
        var envelope = await alpaca.GetPortfolioAsync(false, ct);
        if (envelope.Data is null)
            return new("Alpaca Crypto Demo · Paper", "Live broker response", envelope.Availability, envelope.RetrievedAtUtc,
                envelope.IsCached, envelope.IsStale, null, envelope.Error ?? "No usable provider data was returned.");
        var positions = envelope.Data.Positions.Select(position => new AlpacaPositionInput(
            position.Symbol, position.Quantity, position.CurrentPrice, position.AverageEntryPrice,
            position.MarketValue, position.CostBasis, position.UnrealizedPl,
            GetAlpacaFlags(position.AverageEntryPrice, position.CostBasis, position.Quantity,
                position.CurrentPrice, position.MarketValue, position.UnrealizedPl))).ToArray();
        var summary = FinancialAnalyticsCalculator.CalculateAlpaca(envelope.Data.AccountLabel,
            envelope.RetrievedAtUtc ?? clock.GetUtcNow(), envelope.Data.Equity, envelope.Data.Cash,
            envelope.Data.BuyingPower, envelope.Data.CryptoBuyingPower, envelope.Data.PositionMarketValue, positions,
            envelope.Data.AccountResponseObservedAtUtc, envelope.Data.PositionsResponseObservedAtUtc,
            envelope.Data.PortfolioValue, envelope.Data.LongMarketValue, envelope.Data.ShortMarketValue);
        return new("Alpaca Crypto Demo · Paper", "Live broker response", envelope.Availability, envelope.RetrievedAtUtc,
            envelope.IsCached, envelope.IsStale, summary, envelope.Error);
    }

    public async Task<AnalyticsProviderResponse<OandaPortfolioAnalytics>> GetOandaSnapshotSummaryAsync(CancellationToken ct)
    {
        await using var db = await snapshotFactory.CreateDbContextAsync(ct);
        var provider = await db.BrokerProviders.AsNoTracking().SingleOrDefaultAsync(x => x.Key == OandaKey, ct);
        if (provider is null) return EmptyOanda("No V2 OANDA snapshots have been collected.");
        var runId = await db.CollectionRuns.AsNoTracking().Where(x => x.BrokerProviderId == provider.Id &&
                (x.Status == "Success" || x.Status == "Partial") && x.AccountCount > 0)
            .OrderByDescending(x => x.CompletedAtUtc).Select(x => (long?)x.Id).FirstOrDefaultAsync(ct);
        if (runId is null) return EmptyOanda("No successfully persisted OANDA snapshot run exists.");
        var rows = await db.AccountSnapshots.AsNoTracking().Include(x => x.Account)
            .Where(x => x.CollectionRunId == runId).OrderBy(x => x.Account.AccountKey).ToListAsync(ct);
        var inputs = rows.Select(row => ToOandaInput(row)).ToArray();
        var summary = FinancialAnalyticsCalculator.CalculateOanda(inputs, ExpectedOandaAccounts,
            oandaBusiness.CurrentValue.OriginalDemoFundingPerAccount, oandaBusiness.CurrentValue.InitialTradingAllocationPerAccount);
        var latest = rows.Count == 0 ? (DateTimeOffset?)null : rows.Max(x => x.CollectedAtUtc);
        return new("OANDA Practice", "V2 financial snapshots", latest is null ? "Unavailable" : summary.Complete ? "Available" : "Partial",
            latest, false, IsStale(latest), summary, summary.Complete ? null : "The latest persisted run has incomplete account or metric coverage.");
    }

    public async Task<AnalyticsProviderResponse<AlpacaPortfolioAnalytics>> GetAlpacaSnapshotSummaryAsync(CancellationToken ct)
    {
        await using var db = await snapshotFactory.CreateDbContextAsync(ct);
        var latest = await GetLatestAccountSnapshotAsync(db, AlpacaKey, null, ct);
        if (latest is null) return EmptyAlpaca("No V2 Alpaca snapshots have been collected.");
        var inputs = await ToAlpacaInputsAsync(db, latest, ct);
        var summary = FinancialAnalyticsCalculator.CalculateAlpaca(latest.Account.DisplayName, latest.CollectedAtUtc,
            latest.Equity, latest.Cash, latest.BuyingPower, latest.CryptoBuyingPower, latest.PositionValue, inputs);
        var complete = !latest.HasMissingFields && summary.PositionValuesComplete;
        return new("Alpaca Crypto Demo · Paper", "V2 financial snapshots", complete ? "Available" : "Partial",
            latest.CollectedAtUtc, false, IsStale(latest.CollectedAtUtc), summary,
            complete ? null : "Some optional account or position fields are unavailable.");
    }

    public async Task<IReadOnlyList<AnalyticsAccountResponse>> GetAccountsAsync(string providerKey, CancellationToken ct)
    {
        await using var db = await snapshotFactory.CreateDbContextAsync(ct);
        var provider = await db.BrokerProviders.AsNoTracking().SingleOrDefaultAsync(x => x.Key == providerKey, ct);
        if (provider is null) return [];
        var accountIds = await db.BrokerAccounts.AsNoTracking().Where(x => x.BrokerProviderId == provider.Id)
            .Select(x => x.Id).ToListAsync(ct);
        var results = new List<AnalyticsAccountResponse>(accountIds.Count);
        foreach (var accountId in accountIds)
        {
            var row = await db.AccountSnapshots.AsNoTracking().Include(x => x.Account).Include(x => x.Positions)
                .Where(x => x.BrokerAccountId == accountId).OrderByDescending(x => x.CollectedAtUtc).FirstOrDefaultAsync(ct);
            if (row is null) continue;
            results.Add(await ToAccountResponseAsync(db, row, providerKey, ct));
        }
        return results.OrderBy(x => x.AccountName, StringComparer.Ordinal).ToArray();
    }

    public async Task<AnalyticsAccountResponse?> GetAccountAsync(int accountId, CancellationToken ct)
    {
        await using var db = await snapshotFactory.CreateDbContextAsync(ct);
        var row = await db.AccountSnapshots.AsNoTracking().Include(x => x.Account).Include(x => x.Positions)
            .Where(x => x.BrokerAccountId == accountId).OrderByDescending(x => x.CollectedAtUtc).FirstOrDefaultAsync(ct);
        if (row is null) return null;
        var providerKey = await db.BrokerProviders.AsNoTracking().Where(p => p.Id == row.Account.BrokerProviderId)
            .Select(p => p.Key).SingleAsync(ct);
        return await ToAccountResponseAsync(db, row, providerKey, ct);
    }

    public async Task<AnalyticsAllocationResponse?> GetAlpacaAllocationAsync(CancellationToken ct)
    {
        var response = await GetAlpacaSnapshotSummaryAsync(ct);
        if (response.Data is null) return null;
        var summary = response.Data;
        return new("Alpaca Crypto Demo · Paper", "USD", "Position and cash market values as a share of account equity",
            response.ObservedAtUtc ?? summary.ObservedAtUtc, response.IsStale, summary.PositionValuesComplete,
            summary.Equity, summary.Cash, summary.CashAllocationPercent, summary.BrokerPositionMarketValue,
            summary.SummedPositionMarketValue, summary.PositionValueReconciliationDifference,
            summary.PositionValueReconciles, summary.EquityComponentReconciliationDifference,
            summary.EquityComponentsReconcile, summary.Positions);
    }

    public async Task<AnalyticsHistoryResponse> GetHistoryAsync(
        string providerKey, string metric, int? accountId, string? symbol,
        DateOnly? start, DateOnly? end, CancellationToken ct)
    {
        var validAccountMetrics = providerKey == OandaKey
            ? new HashSet<string>(["balance", "nav", "unrealizedPl", "realizedPlLifetime", "marginUsed", "marginAvailable", "financingLifetime"], StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(["equity", "cash", "buyingPower", "cryptoBuyingPower", "positionMarketValue"], StringComparer.OrdinalIgnoreCase);
        var validPositionMetrics = new HashSet<string>(["marketValue", "unrealizedPl", "quantity", "currentPrice", "realizedPlLifetime"], StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(symbol) && !validAccountMetrics.Contains(metric) ||
            !string.IsNullOrWhiteSpace(symbol) && !validPositionMetrics.Contains(metric))
            throw new AnalyticsRequestException("Choose a metric appropriate for the selected provider and series.", "metric");

        await using var db = await snapshotFactory.CreateDbContextAsync(ct);
        var provider = await db.BrokerProviders.AsNoTracking().SingleOrDefaultAsync(x => x.Key == providerKey, ct);
        var currency = providerKey == OandaKey ? "GBP" : "USD";
        var expectedAccounts = providerKey == OandaKey ? ExpectedOandaAccounts : 1;
        if (provider is null)
            return EmptyHistory(providerKey, metric, currency, expectedAccounts);

        var query = db.AccountSnapshots.AsNoTracking().Include(x => x.Account)
            .Where(x => x.Account.BrokerProviderId == provider.Id);
        if (accountId is { } id) query = query.Where(x => x.BrokerAccountId == id);
        if (start is { } first) query = query.Where(x => x.CollectionHourUtc >= first.ToDateTime(TimeOnly.MinValue));
        if (end is { } last) query = query.Where(x => x.CollectionHourUtc < last.AddDays(1).ToDateTime(TimeOnly.MinValue));
        var snapshots = await query.OrderBy(x => x.CollectionHourUtc).ThenBy(x => x.CollectedAtUtc).ToListAsync(ct);
        if (!string.IsNullOrWhiteSpace(symbol))
        {
            var instruments = await db.TradingInstruments.AsNoTracking().Where(x => x.ProviderKey == providerKey && x.Symbol == symbol)
                .Select(x => x.Id).ToListAsync(ct);
            var positions = await db.PositionSnapshots.AsNoTracking().Where(x => instruments.Contains(x.TradingInstrumentId))
                .Join(db.AccountSnapshots.AsNoTracking().Where(x => x.Account.BrokerProviderId == provider.Id),
                    position => position.AccountSnapshotId, account => account.Id,
                    (position, account) => new { position, account })
                .Where(x => (accountId == null || x.account.BrokerAccountId == accountId) &&
                    (start == null || x.account.CollectionHourUtc >= start.Value.ToDateTime(TimeOnly.MinValue)) &&
                    (end == null || x.account.CollectionHourUtc < end.Value.AddDays(1).ToDateTime(TimeOnly.MinValue)))
                .OrderBy(x => x.account.CollectionHourUtc).Select(x => new { x.position, x.account }).ToListAsync(ct);
            var positionPoints = positions.Select(x => new ObservedFinancialPoint(
                new DateTimeOffset(DateTime.SpecifyKind(x.account.CollectionHourUtc, DateTimeKind.Utc)),
                SelectPositionMetric(x.position, metric), 1, 1)).ToArray();
            var positionHistory = FinancialAnalyticsCalculator.BuildHistory(currency, metric, positionPoints,
                clock.GetUtcNow(), false);
            return new("V2 financial snapshots", provider.Name, metric, "USD", "dbo.V2PositionSnapshots joined to dbo.V2AccountSnapshots",
                "CollectionHourUtc is UTC; CollectedAtUtc is the actual provider response time.", false, positionHistory,
                "Position rows are broker observations. Unrealised P/L is not an economic return when cost basis or average entry price is unverified.");
        }

        var observations = new List<ObservedFinancialPoint>();
        if (providerKey == OandaKey && accountId is null)
        {
            var snapshotsByBucket = snapshots.GroupBy(x => x.CollectionHourUtc);
            foreach (var bucket in snapshotsByBucket)
            {
                // Keep one provider run per interval. Never join partial account values from different collection times.
                var runGroup = bucket.GroupBy(x => x.CollectionRunId).OrderByDescending(x => x.Max(row => row.CollectedAtUtc)).First();
                var runRows = runGroup.ToArray();
                var timesAligned = runRows.Select(x => x.CollectedAtUtc).Distinct().Count() == 1;
                var values = runRows.Select(x => SelectAccountMetric(x, metric)).Where(x => x.HasValue).Select(x => x!.Value).ToArray();
                var complete = timesAligned && runRows.Length == expectedAccounts && values.Length == expectedAccounts && runRows.All(x => x.Currency == "GBP");
                observations.Add(new(runRows.Max(x => x.CollectedAtUtc), complete ? values.Sum() : null,
                    values.Length, expectedAccounts));
            }
        }
        else
        {
            observations.AddRange(snapshots.Select(row => new ObservedFinancialPoint(row.CollectedAtUtc,
                SelectAccountMetric(row, metric), 1, 1)));
        }
        var drawdownEligible = metric.Equals("equity", StringComparison.OrdinalIgnoreCase) || metric.Equals("nav", StringComparison.OrdinalIgnoreCase);
        var history = FinancialAnalyticsCalculator.BuildHistory(currency, metric, observations, clock.GetUtcNow(), drawdownEligible);
        return new("V2 financial snapshots", provider.Name, metric, currency, "dbo.V2AccountSnapshots",
            "CollectionHourUtc is UTC; CollectedAtUtc is the actual provider response time.", false, history,
            "No V2 observation exists before snapshot collection began. OANDA provider aggregates require complete same-run coverage. Historical currency does not exist in the separate legacy dataset.");
    }

    private async Task<AnalyticsAccountResponse> ToAccountResponseAsync(FinancialSnapshotDbContext db,
        AccountSnapshot row, string providerKey, CancellationToken ct)
    {
        var isOanda = providerKey == OandaKey;
        var values = isOanda
            ? new Dictionary<string, decimal?> { ["balance"] = row.Balance, ["nav"] = row.Nav,
                ["unrealizedPl"] = row.UnrealizedPl, ["realizedPlLifetime"] = row.RealizedPlLifetime,
                ["marginUsed"] = row.MarginUsed, ["marginAvailable"] = row.MarginAvailable, ["financingLifetime"] = row.FinancingLifetime }
            : new Dictionary<string, decimal?> { ["equity"] = row.Equity, ["cash"] = row.Cash,
                ["buyingPower"] = row.BuyingPower, ["cryptoBuyingPower"] = row.CryptoBuyingPower, ["positionMarketValue"] = row.PositionValue };
        decimal? marginUtilization = isOanda && row.Nav is > 0m && row.MarginUsed.HasValue ? row.MarginUsed / row.Nav * 100m : null;
        decimal? navFundingDifference = isOanda && row.Nav is { } nav ? nav - oandaBusiness.CurrentValue.OriginalDemoFundingPerAccount : null;
        decimal? difference = isOanda && row.Balance is { } balance && row.UnrealizedPl is { } pl && row.Nav is { } accountNav
            ? accountNav - (balance + pl) : null;
        bool? reconciles = difference is { } delta ? Math.Abs(delta) <= FinancialAnalyticsCalculator.NavReconciliationTolerance : null;
        decimal? equityAllocation = null;
        if (isOanda && row.Nav.HasValue)
        {
            var sameRun = await db.AccountSnapshots.AsNoTracking().Where(x => x.CollectionRunId == row.CollectionRunId && x.Currency == "GBP")
                .Select(x => x.Nav).ToListAsync(ct);
            if (sameRun.Count == ExpectedOandaAccounts && sameRun.All(x => x.HasValue))
            {
                var denominator = sameRun.Sum(x => x!.Value);
                if (denominator > 0m) equityAllocation = row.Nav.Value / denominator * 100m;
            }
        }
        var run = await db.CollectionRuns.AsNoTracking().Where(x => x.Id == row.CollectionRunId)
            .Select(x => new { x.Status }).SingleAsync(ct);
        var flags = await db.PositionSnapshots.AsNoTracking().Where(x => x.AccountSnapshotId == row.Id)
            .Select(x => x.DataQualityFlags).ToListAsync(ct);
        var quality = flags.Select(x => (PositionDataQualityFlags)x).ToArray();
        var economicVerified = !isOanda && quality.Length > 0 && quality.All(x => !x.HasFlag(PositionDataQualityFlags.EconomicReturnUnverified));
        return new(providerKey == OandaKey ? "OANDA Practice" : "Alpaca Crypto Demo · Paper", "V2 financial snapshots",
            row.Account.Id, row.Account.DisplayName, row.Account.AccountKey, row.Currency, row.CollectedAtUtc,
            IsStale(row.CollectedAtUtc), run.Status, values, marginUtilization, equityAllocation,
            navFundingDifference, difference, reconciles, isOanda ? false : economicVerified,
            row.HasMissingFields || quality.Any(x => x.HasFlag(PositionDataQualityFlags.FinancialFieldMissing)),
            row.Positions.Count, quality.Count(x => x != PositionDataQualityFlags.None));
    }

    private async Task<AccountSnapshot?> GetLatestAccountSnapshotAsync(FinancialSnapshotDbContext db, string providerKey,
        int? accountId, CancellationToken ct)
    {
        var query = db.AccountSnapshots.AsNoTracking().Include(x => x.Account).Include(x => x.Positions)
            .Where(x => x.Account.Provider.Key == providerKey);
        if (accountId is { } id) query = query.Where(x => x.BrokerAccountId == id);
        return await query.OrderByDescending(x => x.CollectedAtUtc).FirstOrDefaultAsync(ct);
    }

    private async Task<AlpacaPositionInput[]> ToAlpacaInputsAsync(FinancialSnapshotDbContext db, AccountSnapshot account, CancellationToken ct)
    {
        var ids = account.Positions.Select(x => x.TradingInstrumentId).Distinct().ToArray();
        var symbols = await db.TradingInstruments.AsNoTracking().Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Symbol, ct);
        return account.Positions.Select(position => new AlpacaPositionInput(
            symbols.GetValueOrDefault(position.TradingInstrumentId) ?? "UNKNOWN", position.Quantity, position.CurrentPrice,
            position.AverageEntryPrice, position.MarketValue, position.CostBasis, position.UnrealizedPl,
            (PositionDataQualityFlags)position.DataQualityFlags)).ToArray();
    }

    private OandaAccountInput ToOandaInput(AccountSnapshot row) => new(row.Account.Id, row.Account.AccountKey,
        row.Account.DisplayName, row.Currency, row.CollectedAtUtc, row.Balance, row.Nav, row.UnrealizedPl,
        row.RealizedPlLifetime, row.MarginUsed, row.MarginAvailable, row.FinancingLifetime, row.HasMissingFields);

    private static PositionDataQualityFlags GetAlpacaFlags(decimal? averageEntry, decimal? costBasis,
        decimal? quantity, decimal? currentPrice, decimal? marketValue, decimal? unrealizedPl)
    {
        var flags = PositionDataQualityFlags.None;
        if (averageEntry == 0m) flags |= PositionDataQualityFlags.AverageEntryPriceZero | PositionDataQualityFlags.EconomicReturnUnverified;
        if (costBasis == 0m) flags |= PositionDataQualityFlags.CostBasisZero | PositionDataQualityFlags.EconomicReturnUnverified;
        if (quantity is null || currentPrice is null || marketValue is null || unrealizedPl is null)
            flags |= PositionDataQualityFlags.FinancialFieldMissing;
        return flags;
    }

    private static decimal? SelectAccountMetric(AccountSnapshot row, string metric) => metric.ToLowerInvariant() switch
    {
        "balance" => row.Balance, "nav" => row.Nav, "unrealizedpl" => row.UnrealizedPl,
        "realizedpllifetime" => row.RealizedPlLifetime, "marginused" => row.MarginUsed,
        "marginavailable" => row.MarginAvailable, "financinglifetime" => row.FinancingLifetime,
        "equity" => row.Equity, "cash" => row.Cash, "buyingpower" => row.BuyingPower,
        "cryptobuyingpower" => row.CryptoBuyingPower, "positionmarketvalue" => row.PositionValue,
        _ => throw new AnalyticsRequestException("Choose a metric appropriate for the selected provider.", "metric")
    };

    private static decimal? SelectPositionMetric(PositionSnapshot row, string metric) => metric.ToLowerInvariant() switch
    {
        "marketvalue" => row.MarketValue, "unrealizedpl" => row.UnrealizedPl,
        "quantity" => row.Quantity, "currentprice" => row.CurrentPrice,
        "realizedpllifetime" => row.RealizedPlLifetime,
        _ => throw new AnalyticsRequestException("Choose marketValue, unrealizedPl, quantity, currentPrice, or realizedPlLifetime for a position series.", "metric")
    };

    private static AnalyticsProviderResponse<OandaPortfolioAnalytics> EmptyOanda(string message) =>
        new("OANDA Practice", "V2 financial snapshots", "Unavailable", null, false, true, null, message);
    private static AnalyticsProviderResponse<AlpacaPortfolioAnalytics> EmptyAlpaca(string message) =>
        new("Alpaca Crypto Demo · Paper", "V2 financial snapshots", "Unavailable", null, false, true, null, message);
    private static AnalyticsHistoryResponse EmptyHistory(string key, string metric, string currency, int expected) =>
        new("V2 financial snapshots", key, metric, currency, "dbo.V2AccountSnapshots", "UTC", false,
            FinancialAnalyticsCalculator.BuildHistory(currency, metric, [], DateTimeOffset.UtcNow, false),
            $"No V2 snapshots exist. Expected account coverage is {expected}; no historical values are fabricated.");

    private bool IsStale(DateTimeOffset? observedAtUtc) => observedAtUtc is null || clock.GetUtcNow() - observedAtUtc.Value > StaleAfter;
    private int ExpectedOandaAccounts => oandaOptions.CurrentValue.IndexAccounts.Count;
}

public sealed class AnalyticsRequestException(string message, string field) : Exception(message)
{
    public string Field { get; } = field;
}
