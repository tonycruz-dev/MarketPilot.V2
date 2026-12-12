using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace MarketPilot.Infrastructure.Data;

/// <summary>
/// Future application-owned Identity store. No migrations are applied automatically.
/// </summary>
public sealed class MarketPilotIdentityDbContext(DbContextOptions<MarketPilotIdentityDbContext> options)
    : IdentityDbContext<MarketPilotUser, IdentityRole, string>(options)
{
    public DbSet<SecurityAuditRecord> SecurityAuditRecords => Set<SecurityAuditRecord>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema("dbo");
        builder.Entity<SecurityAuditRecord>(entity =>
        {
            entity.ToTable("SecurityAuditRecords");
            entity.HasKey(item => item.Id);
            entity.Property(item => item.ActorUserId).HasMaxLength(450).IsRequired();
            entity.Property(item => item.SubjectUserId).HasMaxLength(450).IsRequired();
            entity.Property(item => item.Action).HasMaxLength(80).IsRequired();
            entity.HasIndex(item => item.OccurredAtUtc);
        });
    }
}
