using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MarketPilot.Infrastructure.Data;

/// <summary>
/// Read-only query model for the restored legacy schema. This context is excluded from
/// all startup work and the application deliberately never applies migrations.
/// </summary>
public sealed class LegacyHistoryDbContext(
    DbContextOptions<LegacyHistoryDbContext> options,
    IOptions<LegacyHistoryOptions> legacyOptions) : DbContext(options)
{
    private readonly string _schema = legacyOptions.Value.Schema;

    public DbSet<AccountDisplaySnapshot> AccountDisplays => Set<AccountDisplaySnapshot>();
    public DbSet<AccountDisplayCryptoSnapshot> AccountDisplayCryptos => Set<AccountDisplayCryptoSnapshot>();
    public DbSet<DailyFinancialDefinition> DailyFinancials => Set<DailyFinancialDefinition>();
    public DbSet<CryptoSymbolDefinition> CryptoSymbols => Set<CryptoSymbolDefinition>();
    public DbSet<EnableServiceRecord> EnableServices => Set<EnableServiceRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(_schema);

        modelBuilder.Entity<AccountDisplaySnapshot>(entity =>
        {
            entity.ToTable("AccountDisplays", table => table.ExcludeFromMigrations());
            entity.HasKey(row => row.Id);
            entity.Property(row => row.CurrentDate).HasColumnType("datetime2(7)");
            entity.Property(row => row.TotalAmount).HasColumnType("decimal(18,2)");
            entity.HasOne(row => row.DailyFinancial)
                .WithMany(row => row.AccountDisplays)
                .HasForeignKey(row => row.DailyFinancialId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AccountDisplayCryptoSnapshot>(entity =>
        {
            entity.ToTable("AccountDisplayCryptos", table => table.ExcludeFromMigrations());
            entity.HasKey(row => row.Id);
            entity.Property(row => row.CurrentDate).HasColumnType("datetime2(7)");
            entity.Property(row => row.TotalAmount).HasColumnType("decimal(18,2)");
        });

        modelBuilder.Entity<DailyFinancialDefinition>(entity =>
        {
            entity.ToTable("DailyFinancials", table => table.ExcludeFromMigrations());
            entity.HasKey(row => row.Id);
        });

        modelBuilder.Entity<CryptoSymbolDefinition>(entity =>
        {
            entity.ToTable("CryptoSymbols", table => table.ExcludeFromMigrations());
            entity.HasKey(row => row.Id);
        });

        modelBuilder.Entity<EnableServiceRecord>(entity =>
        {
            entity.ToTable("EnableServices", table => table.ExcludeFromMigrations());
            entity.HasKey(row => row.Id);
        });
    }

    public override int SaveChanges() => throw new NotSupportedException("Legacy history is read-only in Phase 1.");
    public override int SaveChanges(bool acceptAllChangesOnSuccess) => throw new NotSupportedException("Legacy history is read-only in Phase 1.");
    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException("Legacy history is read-only in Phase 1.");
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default) => throw new NotSupportedException("Legacy history is read-only in Phase 1.");
}

public sealed class AccountDisplaySnapshot
{
    public int Id { get; set; }
    public string? AccountName { get; set; }
    public string? Image { get; set; }
    public string? KeyDateTime { get; set; }
    public string? AccountId { get; set; }
    public string? AccountNum { get; set; }
    public string? AccountTime { get; set; }
    public DateTime CurrentDate { get; set; }
    public decimal TotalAmount { get; set; }
    public int DailyFinancialId { get; set; }
    public DailyFinancialDefinition? DailyFinancial { get; set; }
}

public sealed class AccountDisplayCryptoSnapshot
{
    public int Id { get; set; }
    public string? AccountName { get; set; }
    public string? Image { get; set; }
    public string? KeyDateTime { get; set; }
    public string? AccountId { get; set; }
    public string? AccountNum { get; set; }
    public string? AccountTime { get; set; }
    public string? DisplayName { get; set; }
    public DateTime CurrentDate { get; set; }
    public decimal TotalAmount { get; set; }
}

public sealed class DailyFinancialDefinition
{
    public int Id { get; set; }
    public string? AccountId { get; set; }
    public string? AccountName { get; set; }
    public string? Instruments { get; set; }
    public string? Image { get; set; }
    public ICollection<AccountDisplaySnapshot> AccountDisplays { get; set; } = [];
}

public sealed class CryptoSymbolDefinition
{
    public int Id { get; set; }
    public string? Symbol { get; set; }
    public string? Name { get; set; }
    public string? Description { get; set; }
    public string? DisplayName { get; set; }
}

public sealed class EnableServiceRecord
{
    public int Id { get; set; }
    public bool IsServiceEnabled { get; set; }
}
