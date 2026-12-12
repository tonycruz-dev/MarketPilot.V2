using System.Data;
using System.Diagnostics;
using MarketPilot.Core.Financial;
using MarketPilot.Infrastructure.Data.Snapshots;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MarketPilot.Api.Providers;

public sealed record ManualProviderCollection(
    string Provider, string Status, string Currency, int AccountCount, int PositionCount,
    int DuplicateAccountsSkipped, int DuplicatePositionsSkipped, int WarningCount,
    DateTimeOffset? CollectedAtUtc, long DurationMilliseconds, bool? ValuesReconciled, string Message)
{
    public int RetryCount { get; init; }
}

public sealed record ManualCollectionResponse(
    DateTimeOffset StartedAtUtc, DateTimeOffset CompletedAtUtc, long DurationMilliseconds,
    bool ScheduledCollectionEnabled, IReadOnlyList<ManualProviderCollection> Providers);

public sealed record SnapshotCollectionHealth(
    bool ScheduledCollectionEnabled, bool SchedulerOperating, DateTimeOffset? NextScheduledAtUtc,
    DateTimeOffset? LastAttemptedAtUtc, DateTimeOffset? LastSuccessfulCollectionAtUtc,
    string? LastSchedulerOutcome, int RecentFailureCount, int RecentWarningCount,
    int AccountSnapshotCount, int PositionSnapshotCount,
    IReadOnlyList<ProviderCollectionHealth> Providers);

public sealed record ProviderCollectionHealth(
    string Provider, string? Status, DateTimeOffset? CompletedAtUtc, int AccountCount,
    int PositionCount, long DurationMilliseconds, int WarningCount, int RetryCount, string? SafeSummary);

/// <summary>Explicit, request-triggered collection path. It never enables the hosted hourly worker.</summary>
public sealed class SnapshotManualCollector(
    IServiceScopeFactory scopes,
    OandaProviderService oanda,
    AlpacaProviderService alpaca,
    IOptions<SnapshotCollectionOptions> options,
    ILogger<SnapshotManualCollector> logger)
{
    private static readonly string[] ExpectedCryptoSymbols = ["AAVEUSD", "BCHUSD", "BTCUSD", "DOTUSD", "ETHUSD", "LINKUSD", "LTCUSD", "SOLUSD"];

    public async Task<ManualCollectionResponse> CollectAsync(CancellationToken ct)
    {
        if (options.Value.Enabled) throw new InvalidOperationException("Manual collection is blocked while scheduled collection is enabled.");
        return await CollectAsyncCore(null, ct);
    }

    public Task<ManualCollectionResponse> CollectScheduledAsync(DateTimeOffset scheduledIntervalUtc, CancellationToken ct)
    {
        if (!options.Value.Enabled) throw new InvalidOperationException("Scheduled collection is not enabled.");
        if (scheduledIntervalUtc.Offset != TimeSpan.Zero || scheduledIntervalUtc.Minute != 0 || scheduledIntervalUtc.Second != 0)
            throw new ArgumentException("The scheduled interval must be an exact UTC hour.", nameof(scheduledIntervalUtc));
        return CollectAsyncCore(scheduledIntervalUtc, ct);
    }

    private async Task<ManualCollectionResponse> CollectAsyncCore(DateTimeOffset? scheduledIntervalUtc, CancellationToken ct)
    {
        var started = DateTimeOffset.UtcNow;
        var results = new List<ManualProviderCollection>(2);
        results.Add(await CollectOneAsync("OANDA", token => oanda.GetPortfolioAsync(true, token), MapOandaAsync, scheduledIntervalUtc, ct));
        results.Add(await CollectOneAsync("ALPACA", token => alpaca.GetPortfolioAsync(true, token), MapAlpacaAsync, scheduledIntervalUtc, ct));
        var completed = DateTimeOffset.UtcNow;
        return new(started, completed, (long)(completed - started).TotalMilliseconds, options.Value.Enabled, results);
    }

    private async Task<ManualProviderCollection> CollectOneAsync<T>(string key,
        Func<CancellationToken, Task<ProviderEnvelope<T>>> fetch,
        Func<FinancialSnapshotDbContext, long, DateTimeOffset, T, CancellationToken, Task<MapResult>> map,
        DateTimeOffset? scheduledIntervalUtc,
        CancellationToken ct)
    {
        var timer = Stopwatch.StartNew();
        var label = key == "OANDA" ? "OANDA Practice" : "Alpaca Paper";
        var lockTaken = false;
        FinancialSnapshotDbContext? db = null;
        CollectionRun? run = null;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<FinancialSnapshotDbContext>>();
            await using var context = await factory.CreateDbContextAsync(ct);
            db = context;
            await db.Database.OpenConnectionAsync(ct);
            lockTaken = await TryAcquireLockAsync(db, key, ct);
            if (!lockTaken) return Result(key, "Skipped", "", 0, 0, 0, 0, 0, null, timer, null, "An overlapping collection is already running.");

            var provider = await EnsureProviderAsync(db, key, ct);
            run = new CollectionRun { BrokerProviderId = provider.Id, StartedAtUtc = DateTimeOffset.UtcNow, Status = "Running",
                SafeSummary = scheduledIntervalUtc is { } bucket ? $"Scheduled collection in progress for {bucket:O}." : "Manual collection in progress." };
            db.CollectionRuns.Add(run);
            await db.SaveChangesAsync(ct);

            using var retryTelemetry = ProviderRetryTelemetry.BeginScope();
            ProviderEnvelope<T> response;
            try { response = await fetch(ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                return await FailRunAsync(db, run, key, "ProviderFailure", "Provider request failed before a usable response was returned.", timer, ex, scheduledIntervalUtc, retryTelemetry.RetryCount, ct);
            }

            if (response.Data is null || response.RetrievedAtUtc is null || response.IsCached || response.IsStale ||
                response.Availability is "Unavailable" or "ConfigurationMissing" or "Stale")
            {
                var category = response.Availability == "ConfigurationMissing" ? "Configuration" : "ProviderFailure";
                var message = response.IsStale || response.IsCached
                    ? "A fresh provider response was required; cached data was not persisted."
                    : "Provider response did not contain an available portfolio (details sanitized).";
                return await FailRunAsync(db, run, key, category, message, timer, null, scheduledIntervalUtc, retryTelemetry.RetryCount, ct);
            }

            var collectedAt = response.RetrievedAtUtc.Value.ToUniversalTime();
            var mapped = await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear();
                var activeRun = await db.CollectionRuns.SingleAsync(x => x.Id == run.Id, ct);
                await using var transaction = await db.Database.BeginTransactionAsync(ct);
                try
                {
                    var result = await map(db, activeRun.Id, collectedAt, response.Data, ct);
                    activeRun.AccountCount = result.Accounts;
                    activeRun.PositionCount = result.Positions;
                    activeRun.Status = result.Status;
                    activeRun.CompletedAtUtc = DateTimeOffset.UtcNow;
                    for (var attempt = 1; attempt <= retryTelemetry.RetryCount; attempt++)
                        db.CollectionErrors.Add(new CollectionError { CollectionRunId = activeRun.Id, OccurredAtUtc = DateTimeOffset.UtcNow,
                            Category = "RetryOutcome", SafeMessage = $"Provider request recovered after retry {attempt} of {retryTelemetry.RetryCount}." });
                    activeRun.SafeSummary = scheduledIntervalUtc is { } interval
                        ? $"Scheduled: {interval:O}; {result.Accounts} accounts, {result.Positions} positions, {result.DuplicateAccountsSkipped} duplicate hourly snapshots skipped, {result.WarningCount} warnings, {retryTelemetry.RetryCount} retries."
                        : $"Manual: {result.Accounts} account and {result.Positions} position snapshots; {result.DuplicateAccountsSkipped} hourly account snapshots skipped; {result.WarningCount} warnings; {retryTelemetry.RetryCount} retries.";
                    await db.SaveChangesAsync(ct);
                    if (result.Reconciled == false) throw new PersistenceReconciliationException();
                    await transaction.CommitAsync(ct);
                    return result;
                }
                catch
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                    db.ChangeTracker.Clear();
                    throw;
                }
            });
            timer.Stop();
            return new ManualProviderCollection(key, mapped.Status, mapped.Currency, mapped.Accounts, mapped.Positions,
                mapped.DuplicateAccountsSkipped, mapped.DuplicatePositionsSkipped, mapped.WarningCount,
                collectedAt, timer.ElapsedMilliseconds, mapped.Reconciled,
                mapped.DuplicateAccountsSkipped > 0 && mapped.Accounts == 0
                    ? "Existing snapshots for this UTC hour were preserved; no values were overwritten."
                    : mapped.Status == "Success" ? "Fresh provider response persisted and reconciled." : "Fresh available provider data persisted with recorded warnings.")
            { RetryCount = retryTelemetry.RetryCount };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            if (db is not null && run is not null)
            {
                try
                {
                    db.ChangeTracker.Clear();
                    var interrupted = await db.CollectionRuns.SingleAsync(x => x.Id == run.Id, CancellationToken.None);
                    db.CollectionErrors.Add(new CollectionError { CollectionRunId = interrupted.Id, OccurredAtUtc = DateTimeOffset.UtcNow,
                        Category = "Interrupted", SafeMessage = "Collection was cancelled during application shutdown; incomplete snapshot transaction was rolled back." });
                    interrupted.Status = "Interrupted"; interrupted.CompletedAtUtc = DateTimeOffset.UtcNow;
                    interrupted.SafeSummary = scheduledIntervalUtc is { } bucket ? $"Scheduled collection interrupted for {bucket:O}." : "Manual collection interrupted.";
                    await db.SaveChangesAsync(CancellationToken.None);
                }
                catch { /* shutdown must complete even if audit storage is unavailable */ }
            }
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError("Manual snapshot collection failed for {ProviderKey}; error type {ErrorType}.", key, ex.GetType().Name);
            if (db is not null && run is not null)
            {
                try
                {
                    db.ChangeTracker.Clear();
                    run = await db.CollectionRuns.SingleAsync(x => x.Id == run.Id, CancellationToken.None);
                    db.CollectionErrors.Add(new CollectionError { CollectionRunId = run.Id, OccurredAtUtc = DateTimeOffset.UtcNow,
                    Category = ex is PersistenceReconciliationException ? "PersistenceReconciliation" : "CollectionFailure",
                    SafeMessage = ex is PersistenceReconciliationException ? "Persisted financial fields did not match the response captured for this collection." : "Manual collection could not be completed." });
                    run.Status = "Failed"; run.CompletedAtUtc = DateTimeOffset.UtcNow; run.SafeSummary = ex is PersistenceReconciliationException
                        ? "Collection failed reconciliation; snapshot transaction rolled back."
                        : scheduledIntervalUtc is { } bucket ? $"Scheduled collection failed for {bucket:O}; see sanitized error." : "Manual collection failed; see sanitized error.";
                    await db.SaveChangesAsync(CancellationToken.None);
                }
                catch { /* database unavailability is reported without exposing provider or connection details */ }
            }
            timer.Stop();
            return Result(key, "Failed", "", 0, 0, 0, 0, 1, null, timer, null, "Collection could not be completed; inspect sanitized collection health details.");
        }
        finally
        {
            if (db is not null)
            {
                if (lockTaken)
                    try { await ReleaseLockAsync(db, key, CancellationToken.None); } catch { }
                try { await db.Database.CloseConnectionAsync(); } catch { }
            }
        }
    }

    private async Task<MapResult> MapOandaAsync(FinancialSnapshotDbContext db, long runId, DateTimeOffset collected,
        OandaPortfolio data, CancellationToken ct)
    {
        var hour = HourBucket(collected);
        var accounts = 0; var positions = 0; var duplicateAccounts = 0; var duplicatePositions = 0; var warnings = 0;
        var expected = new List<OandaAccountSnapshot>();
        foreach (var unavailable in data.Accounts.Where(a => a.Availability != "Available" || a.AccountCurrency is null))
        {
            warnings++;
            db.CollectionErrors.Add(new CollectionError { CollectionRunId = runId, OccurredAtUtc = DateTimeOffset.UtcNow,
                Category = "AccountUnavailable", SafeMessage = "An OANDA configured account did not return a usable snapshot." });
        }
        foreach (var source in data.Accounts.Where(a => a.Availability == "Available" && a.AccountCurrency is not null))
        {
            if (!string.Equals(source.AccountCurrency, "GBP", StringComparison.OrdinalIgnoreCase))
            {
                warnings++;
                db.CollectionErrors.Add(new CollectionError { CollectionRunId = runId, OccurredAtUtc = DateTimeOffset.UtcNow,
                    Category = "CurrencyMismatch", SafeMessage = "An OANDA index account did not report the expected GBP currency." });
            }
            var account = await EnsureAccountAsync(db, "OANDA", source.InstrumentSymbol, source.DisplayName, source.AccountCurrency!, ct);
            var existing = await db.AccountSnapshots.Include(x => x.Positions).SingleOrDefaultAsync(x => x.BrokerAccountId == account.Id && x.CollectionHourUtc == hour, ct);
            if (existing is not null) { duplicateAccounts++; duplicatePositions += existing.Positions.Count; continue; }
            var snapshot = new AccountSnapshot
            {
                BrokerAccountId = account.Id, CollectionRunId = runId, CollectedAtUtc = collected, CollectionHourUtc = hour,
                Currency = source.AccountCurrency!, Balance = source.Balance, Nav = source.Nav,
                RealizedPlLifetime = source.RealizedPlLifetime, RealizedPlSinceReset = source.RealizedPlSinceReset,
                UnrealizedPl = source.UnrealizedPl, MarginUsed = source.MarginUsed, MarginAvailable = source.MarginAvailable,
                PositionValue = source.OpenPositionValue, FinancingLifetime = source.FinancingLifetime,
                HasMissingFields = new[] { source.Balance, source.Nav, source.RealizedPlLifetime, source.RealizedPlSinceReset,
                    source.UnrealizedPl, source.MarginUsed, source.MarginAvailable, source.OpenPositionValue, source.FinancingLifetime }.Any(x => x is null)
            };
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var position in source.Positions)
            {
                if (!seen.Add(position.Instrument)) { warnings++; AddQualityError(db, runId, "DuplicateInstrument", "Provider returned a repeated position symbol."); continue; }
                var quote = position.Instrument.Contains('_') ? position.Instrument[(position.Instrument.LastIndexOf('_') + 1)..] : null;
                var instrument = await EnsureInstrumentAsync(db, "OANDA", position.Instrument, position.Instrument, "Index", quote, ct);
                snapshot.Positions.Add(SnapshotPositionMapper.FromOanda(position, instrument.Id, source.AccountCurrency!));
                if (((PositionDataQualityFlags)snapshot.Positions.Last().DataQualityFlags & PositionDataQualityFlags.FinancialFieldMissing) != 0)
                { warnings++; AddQualityError(db, runId, "DataQuality", "One or more OANDA position fields were unavailable."); }
            }
            db.AccountSnapshots.Add(snapshot); expected.Add(source); accounts++; positions += snapshot.Positions.Count;
        }
        await db.SaveChangesAsync(ct);
        var reconciled = await ReconcileOandaAsync(db, runId, expected, collected, ct);
        var status = data.AvailableAccountCount < data.ConfiguredAccountCount || warnings > 0 ? "Partial" : "Success";
        if (!reconciled) warnings++;
        return new(status, "GBP", accounts, positions, duplicateAccounts, duplicatePositions, warnings,
            expected.Count == 0 && duplicateAccounts > 0 ? null : reconciled);
    }

    private async Task<MapResult> MapAlpacaAsync(FinancialSnapshotDbContext db, long runId, DateTimeOffset collected,
        AlpacaPortfolio data, CancellationToken ct)
    {
        const string currency = "USD";
        var account = await EnsureAccountAsync(db, "ALPACA", "CryptoDemo", data.AccountLabel, currency, ct);
        var hour = HourBucket(collected);
        var existing = await db.AccountSnapshots.Include(x => x.Positions).SingleOrDefaultAsync(x => x.BrokerAccountId == account.Id && x.CollectionHourUtc == hour, ct);
        if (existing is not null) return new("Success", currency, 0, 0, 1, existing.Positions.Count, 0, null);

        var warnings = 0;
        var actual = data.Positions.Select(p => p.Symbol).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (ExpectedCryptoSymbols.Any(s => !actual.Contains(s)) || actual.Any(s => !ExpectedCryptoSymbols.Contains(s, StringComparer.OrdinalIgnoreCase)))
        {
            warnings++;
            AddQualityError(db, runId, "PositionSetMismatch", "Crypto Demo open positions differ from the eight verified symbols.");
        }
        var snapshot = new AccountSnapshot
        {
            BrokerAccountId = account.Id, CollectionRunId = runId, CollectedAtUtc = collected,
            BrokerObservedAtUtc = data.AccountResponseObservedAtUtc >= data.PositionsResponseObservedAtUtc
                ? data.AccountResponseObservedAtUtc : data.PositionsResponseObservedAtUtc,
            CollectionHourUtc = hour, Currency = currency,
            Equity = data.Equity, Cash = data.Cash, BuyingPower = data.BuyingPower,
            CryptoBuyingPower = data.CryptoBuyingPower, PositionValue = data.PositionMarketValue,
            HasMissingFields = data.Equity is null || data.Cash is null || data.BuyingPower is null || data.PositionMarketValue is null
        };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var position in data.Positions)
        {
            if (!seen.Add(position.Symbol)) { warnings++; AddQualityError(db, runId, "DuplicateInstrument", "Provider returned a repeated position symbol."); continue; }
            var instrument = await EnsureInstrumentAsync(db, "ALPACA", position.Symbol, position.Symbol, position.AssetClass, currency, ct);
            var mapped = SnapshotPositionMapper.FromAlpaca(position, instrument.Id, currency);
            snapshot.Positions.Add(mapped);
            var flags = (PositionDataQualityFlags)mapped.DataQualityFlags;
            if ((flags & PositionDataQualityFlags.AverageEntryPriceZero) != 0 || (flags & PositionDataQualityFlags.CostBasisZero) != 0)
            { warnings++; AddQualityError(db, runId, "ZeroCostBasis", "Broker reported a zero average entry price or cost basis; economic return is unverified."); }
            if ((flags & PositionDataQualityFlags.FinancialFieldMissing) != 0)
            { warnings++; AddQualityError(db, runId, "DataQuality", "One or more Alpaca position fields were unavailable."); }
        }
        db.AccountSnapshots.Add(snapshot);
        await db.SaveChangesAsync(ct);
        var reconciled = await ReconcileAlpacaAsync(db, runId, data, collected, ct);
        if (!reconciled) warnings++;
        var status = warnings > 0 ? "Partial" : "Success";
        return new(status, currency, 1, snapshot.Positions.Count, 0, 0, warnings, reconciled);
    }

    private static async Task<bool> ReconcileOandaAsync(FinancialSnapshotDbContext db, long runId,
        IReadOnlyList<OandaAccountSnapshot> expected, DateTimeOffset collected, CancellationToken ct)
    {
        var persisted = await db.AccountSnapshots.AsNoTracking().Include(x => x.Account).Include(x => x.Positions)
            .Where(x => x.CollectionRunId == runId).ToListAsync(ct);
        var symbols = await InstrumentSymbolsAsync(db, "OANDA", persisted.SelectMany(x => x.Positions).Select(x => x.TradingInstrumentId), ct);
        if (persisted.Count != expected.Count || persisted.Any(x => x.CollectedAtUtc != collected || x.Currency != x.Account.Currency)) return false;
        foreach (var account in persisted)
        {
            var source = expected.SingleOrDefault(x => x.InstrumentSymbol == account.Account.AccountKey);
            if (source is null || !Same(account.Balance, source.Balance) || !Same(account.Nav, source.Nav) ||
                !Same(account.RealizedPlLifetime, source.RealizedPlLifetime) || !Same(account.RealizedPlSinceReset, source.RealizedPlSinceReset) ||
                !Same(account.UnrealizedPl, source.UnrealizedPl) || !Same(account.MarginUsed, source.MarginUsed) ||
                !Same(account.MarginAvailable, source.MarginAvailable) || !Same(account.PositionValue, source.OpenPositionValue) ||
                !Same(account.FinancingLifetime, source.FinancingLifetime)) return false;
            var positions = account.Positions.ToDictionary(x => symbols.GetValueOrDefault(x.TradingInstrumentId) ?? "", StringComparer.OrdinalIgnoreCase);
            if (positions.Count != source.Positions.Count) return false;
            foreach (var sourcePosition in source.Positions)
            {
                if (!positions.TryGetValue(sourcePosition.Instrument, out var target) || target.Currency != account.Currency ||
                    !Same(target.LongQuantity, sourcePosition.LongUnits) || !Same(target.ShortQuantity, sourcePosition.ShortUnits) ||
                    !Same(target.LongAveragePrice, sourcePosition.LongAveragePrice) || !Same(target.ShortAveragePrice, sourcePosition.ShortAveragePrice) ||
                    !Same(target.UnrealizedPl, sourcePosition.UnrealizedPl) || !Same(target.RealizedPlLifetime, sourcePosition.RealizedPlLifetime) ||
                    !Same(target.MarginUsed, sourcePosition.MarginUsed) || !Same(target.Financing, sourcePosition.Financing)) return false;
            }
        }
        return true;
    }

    private static async Task<bool> ReconcileAlpacaAsync(FinancialSnapshotDbContext db, long runId,
        AlpacaPortfolio source, DateTimeOffset collected, CancellationToken ct)
    {
        var persisted = await db.AccountSnapshots.AsNoTracking().Include(x => x.Account).Include(x => x.Positions)
            .SingleOrDefaultAsync(x => x.CollectionRunId == runId, ct);
        if (persisted is null || persisted.CollectedAtUtc != collected || persisted.Currency != "USD" ||
            persisted.Account.AccountKey != "CryptoDemo" || !Same(persisted.Equity, source.Equity) || !Same(persisted.Cash, source.Cash) ||
            !Same(persisted.BuyingPower, source.BuyingPower) || !Same(persisted.CryptoBuyingPower, source.CryptoBuyingPower) ||
            !Same(persisted.PositionValue, source.PositionMarketValue)) return false;
        var symbols = await InstrumentSymbolsAsync(db, "ALPACA", persisted.Positions.Select(x => x.TradingInstrumentId), ct);
        var positions = persisted.Positions.ToDictionary(x => symbols.GetValueOrDefault(x.TradingInstrumentId) ?? "", StringComparer.OrdinalIgnoreCase);
        if (positions.Count != source.Positions.Count) return false;
        foreach (var p in source.Positions)
        {
            if (!positions.TryGetValue(p.Symbol, out var row) || row.Currency != "USD" || !Same(row.Quantity, p.Quantity) ||
                !Same(row.QuantityAvailable, p.QuantityAvailable) || !Same(row.CurrentPrice, p.CurrentPrice) ||
                !Same(row.AverageEntryPrice, p.AverageEntryPrice) || !Same(row.MarketValue, p.MarketValue) ||
                !Same(row.CostBasis, p.CostBasis) || !Same(row.UnrealizedPl, p.UnrealizedPl) ||
                !Same(row.UnrealizedPlPercent, p.UnrealizedPlPercent) || !Same(row.DailyUnrealizedPl, p.DailyUnrealizedPl)) return false;
        }
        return true;
    }

    private static Task<Dictionary<int, string>> InstrumentSymbolsAsync(FinancialSnapshotDbContext db, string provider,
        IEnumerable<int> ids, CancellationToken ct)
    {
        var wanted = ids.Distinct().ToArray();
        return db.TradingInstruments.AsNoTracking().Where(x => x.ProviderKey == provider && wanted.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Symbol, ct);
    }

    private static bool Same(decimal? left, decimal? right) => left == right;

    private static async Task<BrokerProvider> EnsureProviderAsync(FinancialSnapshotDbContext db, string key, CancellationToken ct)
    {
        var provider = await db.BrokerProviders.SingleOrDefaultAsync(x => x.Key == key, ct);
        if (provider is not null) return provider;
        provider = new BrokerProvider { Key = key, Name = key == "OANDA" ? "OANDA Practice" : "Alpaca Paper" };
        db.BrokerProviders.Add(provider); await db.SaveChangesAsync(ct); return provider;
    }

    private static async Task<BrokerAccount> EnsureAccountAsync(FinancialSnapshotDbContext db, string provider, string key,
        string displayName, string currency, CancellationToken ct)
    {
        var providerRow = await db.BrokerProviders.SingleAsync(x => x.Key == provider, ct);
        var row = await db.BrokerAccounts.SingleOrDefaultAsync(x => x.BrokerProviderId == providerRow.Id && x.AccountKey == key, ct);
        if (row is not null) return row;
        row = new BrokerAccount { BrokerProviderId = providerRow.Id, AccountKey = key, DisplayName = displayName, Currency = currency, IncludedInPortfolio = true };
        db.BrokerAccounts.Add(row); await db.SaveChangesAsync(ct); return row;
    }

    private static async Task<TradingInstrument> EnsureInstrumentAsync(FinancialSnapshotDbContext db, string provider, string symbol,
        string displayName, string assetClass, string? currency, CancellationToken ct)
    {
        var row = await db.TradingInstruments.SingleOrDefaultAsync(x => x.ProviderKey == provider && x.Symbol == symbol, ct);
        if (row is not null) return row;
        row = new TradingInstrument { ProviderKey = provider, Symbol = symbol, DisplayName = displayName, AssetClass = assetClass, QuoteCurrency = currency };
        db.TradingInstruments.Add(row); await db.SaveChangesAsync(ct); return row;
    }

    private static async Task<bool> TryAcquireLockAsync(FinancialSnapshotDbContext db, string key, CancellationToken ct)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "DECLARE @result int; EXEC @result = sys.sp_getapplock @Resource=@resource, @LockMode=N'Exclusive', @LockOwner=N'Session', @LockTimeout=0, @DbPrincipal=N'public'; SELECT @result;";
        var resource = command.CreateParameter(); resource.ParameterName = "@resource"; resource.DbType = DbType.String; resource.Value = $"MarketPilotV2:SnapshotCollection:{key}"; command.Parameters.Add(resource);
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture) >= 0;
    }

    private static async Task ReleaseLockAsync(FinancialSnapshotDbContext db, string key, CancellationToken ct)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "EXEC sys.sp_releaseapplock @Resource=@resource, @LockOwner=N'Session', @DbPrincipal=N'public';";
        var resource = command.CreateParameter(); resource.ParameterName = "@resource"; resource.DbType = DbType.String; resource.Value = $"MarketPilotV2:SnapshotCollection:{key}"; command.Parameters.Add(resource);
        await command.ExecuteNonQueryAsync(ct);
    }

    private async Task<ManualProviderCollection> FailRunAsync(FinancialSnapshotDbContext db, CollectionRun run, string key,
        string category, string message, Stopwatch timer, Exception? exception, DateTimeOffset? scheduledIntervalUtc, int retryCount, CancellationToken ct)
    {
        db.CollectionErrors.Add(new CollectionError { CollectionRunId = run.Id, OccurredAtUtc = DateTimeOffset.UtcNow, Category = category, SafeMessage = message });
        for (var attempt = 1; attempt <= retryCount; attempt++)
            db.CollectionErrors.Add(new CollectionError { CollectionRunId = run.Id, OccurredAtUtc = DateTimeOffset.UtcNow,
                Category = "RetryOutcome", SafeMessage = $"Provider request remained unavailable after retry {attempt} of {retryCount}." });
        run.Status = "Failed"; run.CompletedAtUtc = DateTimeOffset.UtcNow;
        run.SafeSummary = scheduledIntervalUtc is { } bucket ? $"Scheduled collection failed for {bucket:O}; see sanitized error." : "Manual collection failed; see sanitized error.";
        await db.SaveChangesAsync(ct); timer.Stop();
        if (exception is not null) logger.LogWarning("Manual collection failed for {ProviderKey}; error type {ErrorType}.", key, exception.GetType().Name);
        return Result(key, "Failed", "", 0, 0, 0, 0, 1, null, timer, null, message) with { RetryCount = retryCount };
    }

    private static void AddQualityError(FinancialSnapshotDbContext db, long runId, string category, string message) =>
        db.CollectionErrors.Add(new CollectionError { CollectionRunId = runId, OccurredAtUtc = DateTimeOffset.UtcNow, Category = category, SafeMessage = message });

    private static DateTime HourBucket(DateTimeOffset at) => DateTime.SpecifyKind(new DateTime(at.UtcDateTime.Year, at.UtcDateTime.Month, at.UtcDateTime.Day, at.UtcDateTime.Hour, 0, 0), DateTimeKind.Utc);
    private static ManualProviderCollection Result(string key, string status, string currency, int accounts, int positions,
        int duplicateAccounts, int duplicatePositions, int warnings, DateTimeOffset? collected, Stopwatch timer, bool? reconciled, string message) =>
        new(key, status, currency, accounts, positions, duplicateAccounts, duplicatePositions, warnings, collected, timer.ElapsedMilliseconds, reconciled, message);

    private sealed record MapResult(string Status, string Currency, int Accounts, int Positions,
        int DuplicateAccountsSkipped, int DuplicatePositionsSkipped, int WarningCount, bool? Reconciled);
    private sealed class PersistenceReconciliationException : Exception { }
}
