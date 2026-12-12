using System.Text.RegularExpressions;
using MarketPilot.Infrastructure.Data;
using MarketPilot.Infrastructure.Data.Snapshots;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MarketPilot.Infrastructure;

public static partial class DependencyInjection
{
    public static IServiceCollection AddMarketPilotInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("MarketPilot")
            ?? throw new InvalidOperationException("ConnectionStrings:MarketPilot must be configured on the server.");
        var identityConnectionString = configuration.GetConnectionString("MarketPilotIdentity")
            ?? throw new InvalidOperationException("ConnectionStrings:MarketPilotIdentity must be configured separately from the legacy financial history connection.");
        var legacySchema = configuration["Database:LegacySchema"] ?? "synthetic_legacy";
        if (!SchemaNamePattern().IsMatch(legacySchema))
        {
            throw new InvalidOperationException("Database:LegacySchema must be a valid SQL identifier.");
        }

        services.AddDbContext<MarketPilotIdentityDbContext>(options =>
            options.UseSqlServer(identityConnectionString, sql => sql
                .MigrationsHistoryTable("__MarketPilotIdentityMigrationsHistory", "dbo")
                .EnableRetryOnFailure()));
        services.AddDbContext<LegacyHistoryDbContext>(options =>
            options.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure())
                .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking));

        // The writable snapshot store is a distinct principal/connection. It is deliberately
        // not inferred from the legacy read-only connection string.
        var snapshotConnection = configuration.GetConnectionString("MarketPilotSnapshots");
        if (!string.IsNullOrWhiteSpace(snapshotConnection))
            services.AddDbContextFactory<FinancialSnapshotDbContext>(options => options.UseSqlServer(snapshotConnection, sql => sql
                .MigrationsHistoryTable("__MarketPilotV2SnapshotMigrationsHistory", "dbo")
                .EnableRetryOnFailure()));

        services.AddIdentityCore<MarketPilotUser>()
            .AddRoles<IdentityRole>()
            .AddSignInManager()
            .AddDefaultTokenProviders()
            .AddEntityFrameworkStores<MarketPilotIdentityDbContext>();

        services.Configure<LegacyHistoryOptions>(options => options.Schema = legacySchema);
        return services;
    }

    [GeneratedRegex("^[A-Za-z0-9_]{1,128}$", RegexOptions.CultureInvariant)]
    private static partial Regex SchemaNamePattern();
}

public sealed class LegacyHistoryOptions
{
    public string Schema { get; set; } = "synthetic_legacy";
}
