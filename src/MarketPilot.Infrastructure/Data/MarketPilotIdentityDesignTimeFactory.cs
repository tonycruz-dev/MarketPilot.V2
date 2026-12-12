using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MarketPilot.Infrastructure.Data;

/// <summary>Design-time-only provider metadata. EF migration generation never opens this database.</summary>
public sealed class MarketPilotIdentityDesignTimeFactory : IDesignTimeDbContextFactory<MarketPilotIdentityDbContext>
{
    public MarketPilotIdentityDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<MarketPilotIdentityDbContext>()
            .UseSqlServer("Server=(localdb)\\projectModels;Database=MarketPilotIdentityMigrationDesignOnly;Integrated Security=True;TrustServerCertificate=True", sql =>
                sql.MigrationsHistoryTable("__MarketPilotIdentityMigrationsHistory", "dbo"))
            .Options;
        return new MarketPilotIdentityDbContext(options);
    }
}
