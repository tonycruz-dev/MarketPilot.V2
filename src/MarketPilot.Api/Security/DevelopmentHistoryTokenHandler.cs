using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace MarketPilot.Api.Security;

public sealed class DevelopmentHistoryTokenHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IConfiguration configuration)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "LocalHistoryBearer";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var expected = configuration["History:DevelopmentAccessToken"];
        var header = Request.Headers.Authorization.ToString();
        if (!bool.TryParse(configuration["History:DevelopmentAccessTokenEnabled"], out var enabled) || !enabled)
            return Task.FromResult(AuthenticateResult.NoResult());
        if (string.IsNullOrWhiteSpace(expected) || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(AuthenticateResult.NoResult());

        var supplied = header[7..].Trim();
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var suppliedBytes = Encoding.UTF8.GetBytes(supplied);
        if (expectedBytes.Length != suppliedBytes.Length || !CryptographicOperations.FixedTimeEquals(expectedBytes, suppliedBytes))
            return Task.FromResult(AuthenticateResult.Fail("Invalid local history credential."));

        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, "local-history-viewer"),
            new Claim(ClaimTypes.Name, "Local history viewer"),
            new Claim(ClaimTypes.Role, "Viewer")
        };
        if (bool.TryParse(configuration["History:DevelopmentPrivateAccessEnabled"], out var privateAccess) && privateAccess)
            claims.Add(new Claim("marketpilot:permission", "PrivatePortfolio"));
        var identity = new ClaimsIdentity(claims, SchemeName);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}
