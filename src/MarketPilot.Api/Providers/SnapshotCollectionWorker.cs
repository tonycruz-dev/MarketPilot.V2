using Microsoft.Extensions.Options;
using Microsoft.Data.SqlClient;

namespace MarketPilot.Api.Providers;

public sealed class SnapshotCollectionOptions
{
    public bool Enabled { get; set; }
    public bool ProductionEnablementConfirmed { get; set; }
    public int IntervalMinutes { get; set; } = 60;
    public static bool IsValidInterval(int minutes) => minutes == 60;
}

public static class SnapshotDestinationSafety
{
    // This is a destination guard, not an authentication-policy check. Either Windows
    // authentication or a restricted SQL principal is acceptable when the destination
    // is exactly the explicitly approved LocalDB database. Principal permissions are
    // provisioned and verified separately; never require db_owner to satisfy this guard.
    public static bool IsApprovedLocalDatabase(string? value, string? approvedDatabase, string? approvedLocalDbInstance)
    {
        if (string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(approvedDatabase)
            || string.IsNullOrWhiteSpace(approvedLocalDbInstance)
            || !System.Text.RegularExpressions.Regex.IsMatch(approvedLocalDbInstance, "^[A-Za-z0-9_.-]{1,128}$")) return false;
        try
        {
            var parsed = new SqlConnectionStringBuilder(value);
            return string.Equals(parsed.DataSource, $@"(localdb)\{approvedLocalDbInstance}", StringComparison.OrdinalIgnoreCase)
                && string.Equals(parsed.InitialCatalog, approvedDatabase, StringComparison.OrdinalIgnoreCase)
                && string.IsNullOrEmpty(parsed.AttachDBFilename);
        }
        catch { return false; }
    }

    public static bool IsApprovedProductionDatabase(string? value, string? approvedDataSource, string? approvedDatabase)
    {
        if (string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(approvedDataSource)
            || string.IsNullOrWhiteSpace(approvedDatabase)) return false;
        try
        {
            var parsed = new SqlConnectionStringBuilder(value);
            return string.Equals(parsed.DataSource.Trim(), approvedDataSource.Trim(), StringComparison.OrdinalIgnoreCase)
                && string.Equals(parsed.InitialCatalog, approvedDatabase, StringComparison.OrdinalIgnoreCase)
                && string.IsNullOrEmpty(parsed.AttachDBFilename)
                && parsed.Encrypt
                && !parsed.TrustServerCertificate
                && !parsed.IntegratedSecurity;
        }
        catch { return false; }
    }

    public static bool IsApprovedCollectionTarget(string environment, string? legacyConnection,
        string? snapshotConnection, string? identityConnection, bool productionEnablementConfirmed,
        string? approvedLocalDatabase, string? approvedLocalDbInstance,
        string? approvedProductionDataSource, string? approvedProductionDatabase)
    {
        if (environment.Equals("Development", StringComparison.OrdinalIgnoreCase))
            return IsApprovedLocalDatabase(legacyConnection, approvedLocalDatabase, approvedLocalDbInstance)
                && IsApprovedLocalDatabase(snapshotConnection, approvedLocalDatabase, approvedLocalDbInstance);

        if (!environment.Equals("Production", StringComparison.OrdinalIgnoreCase) || !productionEnablementConfirmed)
            return false;

        return IsApprovedProductionDatabase(legacyConnection, approvedProductionDataSource, approvedProductionDatabase)
            && IsApprovedProductionDatabase(snapshotConnection, approvedProductionDataSource, approvedProductionDatabase)
            && IsApprovedProductionDatabase(identityConnection, approvedProductionDataSource, approvedProductionDatabase);
    }
}

public static class ProviderCollectionSequence
{
    public static async Task RunIndependentlyAsync(Func<CancellationToken, Task> oanda,
        Func<CancellationToken, Task> alpaca, CancellationToken ct)
    {
        await RunOne(oanda, ct);
        await RunOne(alpaca, ct);
    }

    private static async Task RunOne(Func<CancellationToken, Task> action, CancellationToken ct)
    {
        try { await action(ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { /* retain provider isolation; each collector records its own sanitized failure */ }
    }
}

/// <summary>Runtime status is distinct from configuration: it becomes operating only after the loop starts.</summary>
public sealed class SnapshotSchedulerState
{
    private readonly object gate = new();
    public bool Operating { get; private set; }
    public DateTimeOffset? NextScheduledAtUtc { get; private set; }
    public DateTimeOffset? LastAttemptAtUtc { get; private set; }
    public DateTimeOffset? LastCompletedAtUtc { get; private set; }
    public string? LastOutcome { get; private set; }

    public void Started(DateTimeOffset next) { lock (gate) { Operating = true; NextScheduledAtUtc = next; } }
    public void Attempted(DateTimeOffset at) { lock (gate) { LastAttemptAtUtc = at; } }
    public void Completed(DateTimeOffset at, string outcome) { lock (gate) { LastCompletedAtUtc = at; LastOutcome = outcome; } }
    public void Stopped() { lock (gate) { Operating = false; NextScheduledAtUtc = null; } }
}

/// <summary>Runs only in the configured environment. One process loop plus SQL application locks
/// prevent overlap; database unique keys make a restart/repeated hour idempotent.</summary>
public sealed class SnapshotCollectionWorker(
    IServiceScopeFactory scopes,
    IOptions<SnapshotCollectionOptions> options,
    SnapshotSchedulerState state,
    TimeProvider clock,
    IHostApplicationLifetime lifetime,
    ILogger<SnapshotCollectionWorker> logger) : BackgroundService
{
    public static DateTimeOffset UtcHourContaining(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        return new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, 0, 0, TimeSpan.Zero);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            logger.LogInformation("Snapshot collection is disabled; no provider requests or persistence will occur.");
            return;
        }

        try
        {
            // Do not call providers until the HTTP server has bound successfully and the host is live.
            var applicationStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var startedRegistration = lifetime.ApplicationStarted.Register(applicationStarted.SetResult);
            await applicationStarted.Task.WaitAsync(stoppingToken);

            // A genuine startup observation is assigned to its actual UTC hour. Missed hours are never backfilled.
            while (!stoppingToken.IsCancellationRequested)
            {
                var now = clock.GetUtcNow();
                var scheduled = UtcHourContaining(now);
                var next = scheduled.AddHours(1);
                state.Started(next);
                state.Attempted(now);
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var collector = scope.ServiceProvider.GetRequiredService<SnapshotManualCollector>();
                    var result = await collector.CollectScheduledAsync(scheduled, stoppingToken);
                    var outcome = string.Join(";", result.Providers.Select(provider => $"{provider.Provider}:{provider.Status}"));
                    state.Completed(clock.GetUtcNow(), outcome);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    // Never write provider or database exception messages to logs.
                    logger.LogError("Scheduled snapshot collection failed; error type {ErrorType}.", ex.GetType().Name);
                    state.Completed(clock.GetUtcNow(), "WorkerFailure");
                }

                // After a long run, skip elapsed intervals and collect only for the current hour.
                now = clock.GetUtcNow();
                next = UtcHourContaining(now).AddHours(1);
                state.Started(next);
                await Task.Delay(next - now, clock, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        finally { state.Stopped(); }
    }
}
