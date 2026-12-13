using MarketPilot.Api.Providers;
using MarketPilot.Core.Financial;
using MarketPilot.Infrastructure.Data.Snapshots;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MarketPilot.IntegrationTests;

public sealed class FinancialSnapshotModelTests
{
    [Fact]
    public void CollectionDefaultsToDisabledAndHourly()
    {
        var options = new SnapshotCollectionOptions();
        Assert.False(options.Enabled);
        Assert.Equal(60, options.IntervalMinutes);
        Assert.True(SnapshotCollectionOptions.IsValidInterval(60));
        Assert.False(SnapshotCollectionOptions.IsValidInterval(1));
        Assert.False(SnapshotCollectionOptions.IsValidInterval(1440));
    }

    [Fact]
    public async Task OneProviderFailureDoesNotSuppressTheOtherProvider()
    {
        var alpacaCalled = false;
        await ProviderCollectionSequence.RunIndependentlyAsync(
            _ => Task.FromException(new InvalidOperationException("sanitized by worker")),
            _ => { alpacaCalled = true; return Task.CompletedTask; }, CancellationToken.None);
        Assert.True(alpacaCalled);
    }

    [Fact]
    public async Task CollectionCancellationStopsTheNextProvider()
    {
        using var cancellation = new CancellationTokenSource();
        var alpacaCalled = false;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ProviderCollectionSequence.RunIndependentlyAsync(
            _ => { cancellation.Cancel(); return Task.FromCanceled(cancellation.Token); },
            _ => { alpacaCalled = true; return Task.CompletedTask; }, cancellation.Token));
        Assert.False(alpacaCalled);
    }

    [Fact]
    public async Task ProviderHttpRetriesTemporaryFailuresButStopsAfterBoundedAttempts()
    {
        var attempts = 0;
        using var client = new HttpClient(new DelegateHandler(_ =>
        {
            attempts++;
            return Task.FromResult(attempts == 1
                ? new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable)
                : new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("{\"value\":\"ok\"}") });
        }));

        var result = await ProviderHttp.GetJsonAsync<RetryPayload>(client,
            () => new HttpRequestMessage(HttpMethod.Get, "https://unit.test/data"), CancellationToken.None);

        Assert.Equal("ok", result.Value);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task ProviderHttpDoesNotRetryAuthenticationFailures()
    {
        var attempts = 0;
        using var client = new HttpClient(new DelegateHandler(_ =>
        {
            attempts++;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.Unauthorized));
        }));

        await Assert.ThrowsAsync<ProviderCallException>(() => ProviderHttp.GetJsonAsync<RetryPayload>(client,
            () => new HttpRequestMessage(HttpMethod.Get, "https://unit.test/data"), CancellationToken.None));
        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task ProviderHttpStopsAfterTheConfiguredMaximumAttempts()
    {
        var attempts = 0;
        using var client = new HttpClient(new DelegateHandler(_ =>
        {
            attempts++;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable));
        }));

        await Assert.ThrowsAsync<ProviderCallException>(() => ProviderHttp.GetJsonAsync<RetryPayload>(client,
            () => new HttpRequestMessage(HttpMethod.Get, "https://unit.test/data"), CancellationToken.None));
        Assert.Equal(3, attempts);
    }

    [Fact]
    public async Task DisabledWorkerCompletesWithoutProviderOrDatabaseDependencies()
    {
        var worker = new SnapshotCollectionWorker(null!, Options.Create(new SnapshotCollectionOptions()), new SnapshotSchedulerState(), TimeProvider.System, null!,
            NullLogger<SnapshotCollectionWorker>.Instance);
        await worker.StartAsync(CancellationToken.None);
        await worker.ExecuteTask!;
        Assert.True(worker.ExecuteTask!.IsCompletedSuccessfully);
        await worker.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task EnabledWorkerWaitsForHostStartAndHonoursShutdownCancellation()
    {
        var lifetime = new TestHostLifetime();
        var state = new SnapshotSchedulerState();
        var worker = new SnapshotCollectionWorker(null!, Options.Create(new SnapshotCollectionOptions { Enabled = true }), state,
            TimeProvider.System, lifetime, NullLogger<SnapshotCollectionWorker>.Instance);

        await worker.StartAsync(CancellationToken.None);
        Assert.False(state.Operating);
        await worker.StopAsync(CancellationToken.None);
        Assert.False(state.Operating);
    }

    [Fact]
    public void SchedulerUsesUtcHourBoundariesRegardlessOfLocalOffset()
    {
        var value = new DateTimeOffset(2026, 12, 10, 10, 42, 13, TimeSpan.FromHours(2));
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero), SnapshotCollectionWorker.UtcHourContaining(value));
    }

    [Fact]
    public void DatabaseDestinationGuardAllowsEitherAuthModeOnlyForApprovedLocalDatabase()
    {
        Assert.True(SnapshotDestinationSafety.IsApprovedLocalDatabase(
            "Server=(localdb)\\projectModels;Database=MarketPilot_Development;Integrated Security=True;TrustServerCertificate=True", "MarketPilot_Development", "projectModels"));
        Assert.True(SnapshotDestinationSafety.IsApprovedLocalDatabase(
            "Server=(localdb)\\projectModels;Database=MarketPilot_Development;User ID=restricted_reader;Password=placeholder", "MarketPilot_Development", "projectModels"));
        Assert.False(SnapshotDestinationSafety.IsApprovedLocalDatabase(
            "Server=production.example;Database=MarketPilot_Development;Integrated Security=True", "MarketPilot_Development", "projectModels"));
        Assert.False(SnapshotDestinationSafety.IsApprovedLocalDatabase(
            "Server=(localdb)\\projectModels;Database=other;Integrated Security=True", "MarketPilot_Development", "projectModels"));
        Assert.False(SnapshotDestinationSafety.IsApprovedLocalDatabase(
            "Server=(localdb)\\projectModels;Database=MarketPilot_Development;AttachDbFilename=C:\\private.mdf;Integrated Security=True", "MarketPilot_Development", "projectModels"));
    }

    [Fact]
    public void ProductionCollectionRequiresExplicitApprovalAndAllThreeConnectionsOnEncryptedApprovedTarget()
    {
        const string target = "sql.example.invalid";
        const string database = "MarketPilotProduction";
        const string connection = "Server=sql.example.invalid;Database=MarketPilotProduction;User ID=runtime;Password=not-a-real-secret;Encrypt=True;TrustServerCertificate=False";

        Assert.False(SnapshotDestinationSafety.IsApprovedCollectionTarget("Production", connection, connection, connection,
            productionEnablementConfirmed: false, null, null, target, database));
        Assert.True(SnapshotDestinationSafety.IsApprovedCollectionTarget("Production", connection, connection, connection,
            productionEnablementConfirmed: true, null, null, target, database));
        Assert.False(SnapshotDestinationSafety.IsApprovedCollectionTarget("Production", connection, connection,
            connection.Replace(database, "OtherDatabase", StringComparison.Ordinal), productionEnablementConfirmed: true,
            null, null, target, database));
        Assert.False(SnapshotDestinationSafety.IsApprovedProductionDatabase(
            connection.Replace("TrustServerCertificate=False", "TrustServerCertificate=True", StringComparison.Ordinal), target, database));
        Assert.False(SnapshotDestinationSafety.IsApprovedProductionDatabase(
            connection.Replace("Encrypt=True", "Encrypt=False", StringComparison.Ordinal), target, database));
        Assert.False(SnapshotDestinationSafety.IsApprovedCollectionTarget("Staging", connection, connection, connection,
            productionEnablementConfirmed: true, null, null, target, database));
    }

    [Fact]
    public void V2SnapshotModelContainsOnlyNewTablesAndEnforcesHourlyUniqueness()
    {
        using var db = CreateContext();
        var tables = db.Model.GetEntityTypes().Select(entity => entity.GetTableName()).ToHashSet(StringComparer.Ordinal);
        Assert.DoesNotContain("AccountDisplays", tables);
        Assert.DoesNotContain("AccountDisplayCryptos", tables);
        Assert.DoesNotContain("__EFMigrationsHistory", tables);
        Assert.Contains("V2AccountSnapshots", tables);

        var accountIndexes = db.Model.FindEntityType(typeof(AccountSnapshot))!.GetIndexes();
        Assert.Contains(accountIndexes, index => index.IsUnique &&
            index.Properties.Select(property => property.Name).SequenceEqual(["BrokerAccountId", "CollectionHourUtc"]));
        var positionIndexes = db.Model.FindEntityType(typeof(PositionSnapshot))!.GetIndexes();
        Assert.Contains(positionIndexes, index => index.IsUnique &&
            index.Properties.Select(property => property.Name).SequenceEqual(["AccountSnapshotId", "TradingInstrumentId"]));
    }

    [Fact]
    public void FinancialPrecisionAndUtcColumnTypesAreExplicit()
    {
        using var db = CreateContext();
        var account = db.Model.FindEntityType(typeof(AccountSnapshot))!;
        Assert.Equal("decimal(28,10)", account.FindProperty(nameof(AccountSnapshot.UnrealizedPl))!.GetColumnType());
        Assert.Equal("datetimeoffset(7)", account.FindProperty(nameof(AccountSnapshot.CollectedAtUtc))!.GetColumnType());
        Assert.Equal("datetime2(0)", account.FindProperty(nameof(AccountSnapshot.CollectionHourUtc))!.GetColumnType());
        Assert.Equal("char(3)", account.FindProperty(nameof(AccountSnapshot.Currency))!.GetColumnType());
    }

    [Fact]
    public void AlpacaMapperPreservesZeroBasisAndMarksEconomicReturnUnverified()
    {
        var source = new AlpacaPositionSnapshot("BTCUSD", "crypto", 0.25m, 0.25m, 0m,
            42000.123456789m, 10500.03086419725m, 0m, 10500.03086419725m, 0.5m, 200m, 1m);
        var mapped = SnapshotPositionMapper.FromAlpaca(source, 7, "USD");

        Assert.Equal("USD", mapped.Currency);
        Assert.Equal(0m, mapped.AverageEntryPrice);
        Assert.Equal(0m, mapped.CostBasis);
        Assert.Equal(source.CurrentPrice, mapped.CurrentPrice);
        Assert.Equal(source.UnrealizedPlPercent, mapped.UnrealizedPlPercent);
        Assert.True(((PositionDataQualityFlags)mapped.DataQualityFlags).HasFlag(PositionDataQualityFlags.AverageEntryPriceZero));
        Assert.True(((PositionDataQualityFlags)mapped.DataQualityFlags).HasFlag(PositionDataQualityFlags.CostBasisZero));
        Assert.True(((PositionDataQualityFlags)mapped.DataQualityFlags).HasFlag(PositionDataQualityFlags.EconomicReturnUnverified));
    }

    [Fact]
    public void OandaMapperPreservesAccountCurrencyAndBrokerSideMetricsSeparately()
    {
        var mapped = SnapshotPositionMapper.FromOanda(
            new OandaPositionSnapshot("US30_USD", 2m, -1m, 42000.123456789m, 42001m, -12.34m, 8.90m, 4m, -0.12m),
            3, "GBP");

        Assert.Equal("GBP", mapped.Currency);
        Assert.Equal(2m, mapped.LongQuantity);
        Assert.Equal(-1m, mapped.ShortQuantity);
        Assert.Equal(42000.123456789m, mapped.LongAveragePrice);
        Assert.Equal(-12.34m, mapped.UnrealizedPl);
        Assert.Equal(8.90m, mapped.RealizedPlLifetime);
        Assert.Equal(-0.12m, mapped.Financing);
    }

    [Fact]
    public void MissingBrokerFieldsRemainNullAndAreFlagged()
    {
        var mapped = SnapshotPositionMapper.FromAlpaca(
            new AlpacaPositionSnapshot("ETHUSD", "crypto", null, null, null, null, null, null, null, null, null, null),
            8, "USD");
        Assert.Null(mapped.Quantity);
        Assert.Null(mapped.CostBasis);
        Assert.True(((PositionDataQualityFlags)mapped.DataQualityFlags).HasFlag(PositionDataQualityFlags.FinancialFieldMissing));
    }

    private static FinancialSnapshotDbContext CreateContext() => new(
        new DbContextOptionsBuilder<FinancialSnapshotDbContext>()
            .UseSqlServer("Server=(localdb)\\projectModels;Database=NeverConnect_DesignTests;Integrated Security=True")
            .Options);

    private sealed record RetryPayload(string Value);

    private sealed class DelegateHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request);
    }

    private sealed class TestHostLifetime : IHostApplicationLifetime
    {
        private readonly CancellationTokenSource started = new();
        private readonly CancellationTokenSource stopping = new();
        private readonly CancellationTokenSource stopped = new();
        public CancellationToken ApplicationStarted => started.Token;
        public CancellationToken ApplicationStopping => stopping.Token;
        public CancellationToken ApplicationStopped => stopped.Token;
        public void StopApplication() => stopping.Cancel();
    }
}
