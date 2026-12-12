using MarketPilot.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

namespace MarketPilot.Api.Security;

public sealed record UserPermissionRequirement(string Permission) : IAuthorizationRequirement;

public sealed class UserPermissionHandler(UserManager<MarketPilotUser> users) : AuthorizationHandler<UserPermissionRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, UserPermissionRequirement requirement)
    {
        if (requirement.Permission == "PrivatePortfolio" &&
            context.User.Identity?.AuthenticationType == DevelopmentHistoryTokenHandler.SchemeName &&
            context.User.HasClaim("marketpilot:permission", "PrivatePortfolio"))
        { context.Succeed(requirement); return; }
        var id = context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(id)) return;
        var user = await users.FindByIdAsync(id);
        if (user is not { IsEnabled: true }) return;
        if (requirement.Permission == "PrivatePortfolio" && user.CanAccessPrivatePortfolio)
            context.Succeed(requirement);
        if (requirement.Permission == "Copilot" && user.CanUseCopilot &&
            (context.User.IsInRole("Administrator") || context.User.IsInRole("Analyst")))
            context.Succeed(requirement);
    }
}

