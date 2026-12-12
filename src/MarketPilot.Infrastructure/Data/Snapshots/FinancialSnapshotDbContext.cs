using Microsoft.EntityFrameworkCore;

namespace MarketPilot.Infrastructure.Data.Snapshots;

/// <summary>V2 write model only. It has no legacy entities and uses its own migration history.</summary>
public sealed class FinancialSnapshotDbContext(DbContextOptions<FinancialSnapshotDbContext> options) : DbContext(options)
{
    public DbSet<BrokerProvider> BrokerProviders => Set<BrokerProvider>();
    public DbSet<BrokerAccount> BrokerAccounts => Set<BrokerAccount>();
    public DbSet<TradingInstrument> TradingInstruments => Set<TradingInstrument>();
    public DbSet<CollectionRun> CollectionRuns => Set<CollectionRun>();
    public DbSet<AccountSnapshot> AccountSnapshots => Set<AccountSnapshot>();
    public DbSet<PositionSnapshot> PositionSnapshots => Set<PositionSnapshot>();
    public DbSet<CollectionError> CollectionErrors => Set<CollectionError>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("dbo");
        model.Entity<BrokerProvider>(e =>
        {
            e.ToTable("V2BrokerProviders"); e.HasKey(x => x.Id);
            e.Property(x => x.Key).HasMaxLength(32).IsRequired(); e.HasIndex(x => x.Key).IsUnique();
            e.Property(x => x.Name).HasMaxLength(80).IsRequired();
        });
        model.Entity<BrokerAccount>(e =>
        {
            e.ToTable("V2BrokerAccounts"); e.HasKey(x => x.Id);
            e.Property(x => x.AccountKey).HasMaxLength(80).IsRequired(); e.Property(x => x.DisplayName).HasMaxLength(100).IsRequired();
            e.Property(x => x.Currency).HasColumnType("char(3)").IsRequired();
            e.HasIndex(x => new { x.BrokerProviderId, x.AccountKey }).IsUnique();
            e.HasOne(x => x.Provider).WithMany(x => x.Accounts).HasForeignKey(x => x.BrokerProviderId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<TradingInstrument>(e =>
        {
            e.ToTable("V2TradingInstruments"); e.HasKey(x => x.Id);
            e.Property(x => x.ProviderKey).HasMaxLength(32).IsRequired(); e.Property(x => x.Symbol).HasMaxLength(40).IsRequired();
            e.Property(x => x.DisplayName).HasMaxLength(100).IsRequired(); e.Property(x => x.AssetClass).HasMaxLength(32).IsRequired();
            e.Property(x => x.QuoteCurrency).HasColumnType("char(3)");
            e.HasIndex(x => new { x.ProviderKey, x.Symbol }).IsUnique();
        });
        model.Entity<CollectionRun>(e =>
        {
            e.ToTable("V2CollectionRuns"); e.HasKey(x => x.Id);
            e.Property(x => x.Status).HasMaxLength(24).IsRequired(); e.Property(x => x.SafeSummary).HasMaxLength(500);
            e.Property(x => x.StartedAtUtc).HasColumnType("datetimeoffset(7)"); e.Property(x => x.CompletedAtUtc).HasColumnType("datetimeoffset(7)");
            e.HasIndex(x => new { x.BrokerProviderId, x.StartedAtUtc });
            e.HasOne<BrokerProvider>().WithMany().HasForeignKey(x => x.BrokerProviderId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<AccountSnapshot>(e =>
        {
            e.ToTable("V2AccountSnapshots"); e.HasKey(x => x.Id);
            e.Property(x => x.CollectedAtUtc).HasColumnType("datetimeoffset(7)"); e.Property(x => x.BrokerObservedAtUtc).HasColumnType("datetimeoffset(7)");
            e.Property(x => x.CollectionHourUtc).HasColumnType("datetime2(0)"); e.Property(x => x.Currency).HasColumnType("char(3)").IsRequired();
            foreach (var property in new[] { nameof(AccountSnapshot.Balance), nameof(AccountSnapshot.Nav), nameof(AccountSnapshot.RealizedPlLifetime), nameof(AccountSnapshot.RealizedPlSinceReset), nameof(AccountSnapshot.UnrealizedPl), nameof(AccountSnapshot.MarginUsed), nameof(AccountSnapshot.MarginAvailable), nameof(AccountSnapshot.PositionValue), nameof(AccountSnapshot.FinancingLifetime), nameof(AccountSnapshot.Equity), nameof(AccountSnapshot.Cash), nameof(AccountSnapshot.BuyingPower), nameof(AccountSnapshot.CryptoBuyingPower), nameof(AccountSnapshot.DailyUnrealizedPl) })
                e.Property<decimal?>(property).HasColumnType("decimal(28,10)");
            e.HasIndex(x => new { x.BrokerAccountId, x.CollectionHourUtc }).IsUnique().HasDatabaseName("UX_V2AccountSnapshot_AccountHour");
            e.HasIndex(x => new { x.BrokerAccountId, x.CollectedAtUtc });
            e.HasOne(x => x.Account).WithMany(x => x.Snapshots).HasForeignKey(x => x.BrokerAccountId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<CollectionRun>().WithMany().HasForeignKey(x => x.CollectionRunId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Positions).WithOne().HasForeignKey(x => x.AccountSnapshotId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<PositionSnapshot>(e =>
        {
            e.ToTable("V2PositionSnapshots"); e.HasKey(x => x.Id);
            e.Property(x => x.Currency).HasColumnType("char(3)").IsRequired();
            foreach (var property in new[] { nameof(PositionSnapshot.LongQuantity), nameof(PositionSnapshot.ShortQuantity), nameof(PositionSnapshot.Quantity), nameof(PositionSnapshot.QuantityAvailable), nameof(PositionSnapshot.CurrentPrice), nameof(PositionSnapshot.LongAveragePrice), nameof(PositionSnapshot.ShortAveragePrice), nameof(PositionSnapshot.AverageEntryPrice), nameof(PositionSnapshot.MarketValue), nameof(PositionSnapshot.CostBasis), nameof(PositionSnapshot.UnrealizedPl), nameof(PositionSnapshot.RealizedPlLifetime), nameof(PositionSnapshot.UnrealizedPlPercent), nameof(PositionSnapshot.DailyUnrealizedPl), nameof(PositionSnapshot.MarginUsed), nameof(PositionSnapshot.Financing) })
                e.Property<decimal?>(property).HasColumnType("decimal(28,10)");
            e.HasIndex(x => new { x.AccountSnapshotId, x.TradingInstrumentId }).IsUnique().HasDatabaseName("UX_V2PositionSnapshot_AccountInstrument");
            e.HasOne<TradingInstrument>().WithMany().HasForeignKey(x => x.TradingInstrumentId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<CollectionError>(e =>
        {
            e.ToTable("V2CollectionErrors"); e.HasKey(x => x.Id);
            e.Property(x => x.OccurredAtUtc).HasColumnType("datetimeoffset(7)"); e.Property(x => x.Category).HasMaxLength(32).IsRequired();
            e.Property(x => x.SafeMessage).HasMaxLength(500).IsRequired(); e.HasIndex(x => new { x.CollectionRunId, x.OccurredAtUtc });
            e.HasOne<CollectionRun>().WithMany().HasForeignKey(x => x.CollectionRunId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<BrokerAccount>().WithMany().HasForeignKey(x => x.BrokerAccountId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
