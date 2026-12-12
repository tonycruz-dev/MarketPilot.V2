using System.Security.Claims;
using MarketPilot.Api.Security;
using Microsoft.AspNetCore.Authorization;

namespace MarketPilot.UnitTests;

public sealed class IdentityAuthorizationTests
{
    [Fact]
    public async Task DevelopmentViewerGetsPrivateAccessOnlyWithExplicitPrivatePermissionAndNeverAdminOrCopilot()
    {
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, "local-history-viewer"),
            new Claim(ClaimTypes.Role, "Viewer"),
            new Claim("marketpilot:permission", "PrivatePortfolio")
        ], DevelopmentHistoryTokenHandler.SchemeName);
        var principal = new ClaimsPrincipal(identity);
        var privateRequirement = new UserPermissionRequirement("PrivatePortfolio");
        var privateContext = new AuthorizationHandlerContext([privateRequirement], principal, null);
        await new UserPermissionHandler(null!).HandleAsync(privateContext);
        Assert.True(privateContext.HasSucceeded);
        Assert.False(principal.IsInRole("Administrator"));
        Assert.False(principal.HasClaim("marketpilot:permission", "Copilot"));

        var noGrant = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.Role, "Viewer")
        ], DevelopmentHistoryTokenHandler.SchemeName));
        var deniedContext = new AuthorizationHandlerContext([privateRequirement], noGrant, null);
        await new UserPermissionHandler(null!).HandleAsync(deniedContext);
        Assert.False(deniedContext.HasSucceeded);
    }
}
