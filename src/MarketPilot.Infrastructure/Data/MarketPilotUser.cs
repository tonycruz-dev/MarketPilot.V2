using Microsoft.AspNetCore.Identity;

namespace MarketPilot.Infrastructure.Data;

public sealed class MarketPilotUser : IdentityUser
{
    public bool IsEnabled { get; set; } = true;
    public bool CanAccessPrivatePortfolio { get; set; }
    public bool CanUseCopilot { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DisabledAtUtc { get; set; }
}

public sealed class SecurityAuditRecord
{
    public long Id { get; set; }
    public required string ActorUserId { get; set; }
    public required string SubjectUserId { get; set; }
    public required string Action { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; } = DateTimeOffset.UtcNow;
}
