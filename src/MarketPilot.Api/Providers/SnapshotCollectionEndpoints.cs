using System.Net;
using MarketPilot.Infrastructure.Data.Snapshots;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MarketPilot.Api.Providers;

public static class SnapshotCollectionEndpoints
{
    public static IEndpointRouteBuilder MapSnapshotCollectionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v2/snapshots").RequireAuthorization("Administrator");
        group.MapGet("/health", async (IDbContextFactory<FinancialSnapshotDbContext> factory,
            IOptions<SnapshotCollectionOptions> options, SnapshotSchedulerState scheduler, CancellationToken ct) =>
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var providers = await db.BrokerProviders.AsNoTracking().OrderBy(x => x.Key).ToListAsync(ct);
            var runs = await db.CollectionRuns.AsNoTracking()
                .OrderByDescending(x => x.StartedAtUtc).Take(100).ToListAsync(ct);
            var runIds = runs.Select(x => x.Id).ToArray();
            var recentErrors = runIds.Length == 0 ? new List<KeyValuePair<long, string>>() : await db.CollectionErrors.AsNoTracking()
                .Where(x => runIds.Contains(x.CollectionRunId)).Select(x => new KeyValuePair<long, string>(x.CollectionRunId, x.Category)).ToListAsync(ct);
            var warningCategories = new HashSet<string>(["AccountUnavailable", "CurrencyMismatch", "DataQuality", "ZeroCostBasis", "DuplicateInstrument"]);
            var warningCounts = recentErrors.Where(x => warningCategories.Contains(x.Value))
                .GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.Count());
            var retryCounts = recentErrors.Where(x => x.Value == "RetryOutcome")
                .GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.Count());
            var health = providers.Select(provider =>
            {
                var run = runs.FirstOrDefault(x => x.BrokerProviderId == provider.Id);
                return new ProviderCollectionHealth(provider.Name, run?.Status, run?.CompletedAtUtc,
                    run?.AccountCount ?? 0, run?.PositionCount ?? 0,
                    run?.CompletedAtUtc is { } completed ? Math.Max(0, (long)(completed - run.StartedAtUtc).TotalMilliseconds) : 0,
                    run is not null && warningCounts.TryGetValue(run.Id, out var count) ? count : 0,
                    run is not null && retryCounts.TryGetValue(run.Id, out var retries) ? retries : 0,
                    run?.SafeSummary);
            }).ToArray();
            var lastSuccess = runs.FirstOrDefault(x => x.Status is "Success" or "Partial")?.CompletedAtUtc;
            var lastAttempt = runs.FirstOrDefault()?.StartedAtUtc;
            var failureCount = runs.Count(x => x.Status is "Failed" or "Interrupted");
            var warningCount = warningCounts.Values.Sum();
            return Results.Ok(new SnapshotCollectionHealth(options.Value.Enabled, scheduler.Operating,
                scheduler.NextScheduledAtUtc, lastAttempt ?? scheduler.LastAttemptAtUtc,
                lastSuccess, scheduler.LastOutcome, failureCount, warningCount,
                await db.AccountSnapshots.CountAsync(ct), await db.PositionSnapshots.CountAsync(ct), health));
        });

        group.MapPost("/collect", async (HttpContext context, SnapshotManualCollector collector, CancellationToken ct) =>
        {
            var remote = context.Connection.RemoteIpAddress;
            if (remote is not null && !IPAddress.IsLoopback(remote)) return Results.Forbid();
            try { return Results.Ok(await collector.CollectAsync(ct)); }
            catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
        });
        return endpoints;
    }
}
