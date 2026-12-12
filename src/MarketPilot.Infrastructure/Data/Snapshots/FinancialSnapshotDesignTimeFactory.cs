using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MarketPilot.Infrastructure.Data.Snapshots;

public sealed class FinancialSnapshotDesignTimeFactory : IDesignTimeDbContextFactory<FinancialSnapshotDbContext>
{
    public FinancialSnapshotDbContext CreateDbContext(string[] args)
    {
        // A design-time placeholder only. EF migration scaffolding does not open this connection.
        var options = new DbContextOptionsBuilder<FinancialSnapshotDbContext>()
            .UseSqlServer("Server=(localdb)\\projectModels;Database=MarketPilotV2_MigrationsDesignOnly;Integrated Security=True;TrustServerCertificate=True",
                sql => sql.MigrationsHistoryTable("__MarketPilotV2SnapshotMigrationsHistory", "dbo"))
            .Options;
        return new FinancialSnapshotDbContext(options);
    }
}
