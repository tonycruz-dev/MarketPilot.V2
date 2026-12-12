using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using MarketPilot.Infrastructure.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MarketPilot.Api.Security;

public static class AuthenticationEndpoints
{
    public static IEndpointRouteBuilder MapAuthenticationEndpoints(this IEndpointRouteBuilder endpoints, IWebHostEnvironment environment)
    {
        var group = endpoints.MapGroup("/api/v2/auth").WithTags("Authentication");
        group.MapGet("/csrf", (HttpContext context, IAntiforgery antiforgery) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(context);
            return Results.Ok(new { requestToken = tokens.RequestToken });
        }).AllowAnonymous();
        group.MapGet("/me", async (ClaimsPrincipal principal, UserManager<MarketPilotUser> users) =>
        {
            var id = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            if (id is null) return Results.Ok(new { authenticated = false });
            if (environment.IsDevelopment() && principal.Identity?.AuthenticationType == DevelopmentHistoryTokenHandler.SchemeName && id == "local-history-viewer")
                return Results.Ok(new { authenticated = true, user = new { Id = id, Email = (string?)null }, roles = new[] { "Viewer" }, emailConfirmed = false, twoFactorEnabled = false, canAccessPrivatePortfolio = principal.HasClaim("marketpilot:permission", "PrivatePortfolio"), canUseCopilot = false, temporaryDevelopmentAccess = true });
            var user = await users.FindByIdAsync(id);
            return user is not { IsEnabled: true }
                ? Results.Ok(new { authenticated = false })
                : Results.Ok(new { authenticated = true, user.Id, user.Email, roles = await users.GetRolesAsync(user), user.EmailConfirmed, user.TwoFactorEnabled, user.CanAccessPrivatePortfolio, user.CanUseCopilot });
        }).AllowAnonymous();
        group.MapPost("/login", async (LoginRequest input, SignInManager<MarketPilotUser> signIn, UserManager<MarketPilotUser> users, HttpContext context) =>
        {
            var address = input.Email?.Trim();
            if (string.IsNullOrWhiteSpace(address) || string.IsNullOrEmpty(input.Password)) return Results.Unauthorized();
            var user = await users.FindByEmailAsync(address);
            if (user is not { IsEnabled: true }) return Results.Unauthorized();
            if (!environment.IsDevelopment() && await users.IsInRoleAsync(user, "Administrator") && !user.TwoFactorEnabled)
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            var result = await signIn.PasswordSignInAsync(user, input.Password, input.RememberMe, lockoutOnFailure: true);
            if (result.RequiresTwoFactor)
            {
                if (string.IsNullOrWhiteSpace(input.TwoFactorCode))
                {
                    context.Response.Headers.CacheControl = "no-store";
                    return Results.Ok(new { authenticated = false, requiresTwoFactor = true });
                }
                var code = input.TwoFactorCode.Replace(" ", "").Replace("-", "");
                result = input.UseRecoveryCode
                    ? await signIn.TwoFactorRecoveryCodeSignInAsync(code)
                    : await signIn.TwoFactorAuthenticatorSignInAsync(code, input.RememberMe, input.RememberMachine);
            }
            if (!result.Succeeded) return Results.Unauthorized();
            await users.ResetAccessFailedCountAsync(user);
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { authenticated = true });
        }).AllowAnonymous().RequireRateLimiting("auth-attempts");
        group.MapPost("/logout", async (SignInManager<MarketPilotUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.NoContent();
        }).RequireAuthorization();
        group.MapPost("/change-password", async (ChangePasswordRequest input, ClaimsPrincipal principal, UserManager<MarketPilotUser> users) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null) return Results.Unauthorized();
            var result = await users.ChangePasswordAsync(user, input.CurrentPassword, input.NewPassword);
            if (result.Succeeded) await users.UpdateSecurityStampAsync(user);
            return result.Succeeded ? Results.NoContent() : Results.ValidationProblem(result.Errors.ToDictionary(e => e.Code, e => new[] { e.Description }));
        }).RequireAuthorization().RequireRateLimiting("auth-attempts");
        group.MapPost("/forgot-password", async (ResetRequest input, UserManager<MarketPilotUser> users, IMarketPilotEmailSender emailSender) =>
        {
            // Always return the same response; account existence is not disclosed.
            var user = string.IsNullOrWhiteSpace(input.Email) ? null : await users.FindByEmailAsync(input.Email.Trim());
            if (user is { IsEnabled: true })
            {
                var token = await users.GeneratePasswordResetTokenAsync(user);
                _ = await emailSender.SendAsync(new MarketPilotEmail(user.Email!, "PasswordReset", token, DateTimeOffset.UtcNow));
            }
            return Results.Accepted(value: new { message = "If the account is eligible, password reset instructions will be sent." });
        }).AllowAnonymous().RequireRateLimiting("auth-attempts");
        group.MapPost("/reset-password", async (CompleteResetRequest input, UserManager<MarketPilotUser> users) =>
        {
            var user = string.IsNullOrWhiteSpace(input.Email) ? null : await users.FindByEmailAsync(input.Email.Trim());
            if (user is null) return Results.BadRequest(new { message = "The reset request is invalid or expired." });
            var result = await users.ResetPasswordAsync(user, input.Token, input.NewPassword);
            if (result.Succeeded) await users.UpdateSecurityStampAsync(user);
            return result.Succeeded ? Results.NoContent() : Results.BadRequest(new { message = "The reset request is invalid or expired." });
        }).AllowAnonymous().RequireRateLimiting("auth-attempts");
        group.MapPost("/confirm-email", async (ConfirmEmailRequest input, UserManager<MarketPilotUser> users) =>
        {
            var user = string.IsNullOrWhiteSpace(input.Email) ? null : await users.FindByEmailAsync(input.Email.Trim());
            if (user is null) return Results.BadRequest(new { message = "The confirmation request is invalid or expired." });
            var result = await users.ConfirmEmailAsync(user, input.Token);
            return result.Succeeded ? Results.NoContent() : Results.BadRequest(new { message = "The confirmation request is invalid or expired." });
        }).AllowAnonymous().RequireRateLimiting("auth-attempts");
        group.MapPost("/2fa/setup", async (ClaimsPrincipal principal, UserManager<MarketPilotUser> users, SignInManager<MarketPilotUser> signIn) =>
        {
            var user = await users.GetUserAsync(principal); if (user is null) return Results.Unauthorized();
            if (user.TwoFactorEnabled) return Results.Conflict(new { message = "Two-factor authentication is already enabled." });
            var key = await users.GetAuthenticatorKeyAsync(user);
            if (key is null) { await users.ResetAuthenticatorKeyAsync(user); key = await users.GetAuthenticatorKeyAsync(user); }
            await signIn.RefreshSignInAsync(user);
            return Results.Ok(new { sharedKey = key, issuer = "MarketPilot", account = user.Email });
        }).RequireAuthorization();
        group.MapPost("/2fa/enable", async (EnableTwoFactorRequest input, ClaimsPrincipal principal, UserManager<MarketPilotUser> users, SignInManager<MarketPilotUser> signIn, MarketPilotIdentityDbContext db) =>
        {
            var user = await users.GetUserAsync(principal); if (user is null) return Results.Unauthorized();
            var code = input.Code.Replace(" ", "").Replace("-", "");
            if (!await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, code)) return Results.BadRequest(new { message = "Authenticator code is invalid." });
            await users.SetTwoFactorEnabledAsync(user, true);
            var codes = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
            await signIn.RefreshSignInAsync(user);
            await Audit(db, principal, user.Id, "TwoFactorEnabled");
            return Results.Ok(new { recoveryCodes = codes });
        }).RequireAuthorization();
        group.MapPost("/2fa/disable", async (DisableTwoFactorRequest input, ClaimsPrincipal principal, UserManager<MarketPilotUser> users, MarketPilotIdentityDbContext db) =>
        {
            var user = await users.GetUserAsync(principal); if (user is null) return Results.Unauthorized();
            var code = input.Code.Replace(" ", "").Replace("-", "");
            if (!await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, code)) return Results.BadRequest(new { message = "Authenticator code is invalid." });
            await users.SetTwoFactorEnabledAsync(user, false); await Audit(db, principal, user.Id, "TwoFactorDisabled"); return Results.NoContent();
        }).RequireAuthorization();

        var admin = group.MapGroup("/users").RequireAuthorization("Administrator");
        admin.MapGet("/", async (UserManager<MarketPilotUser> users) =>
        {
            var rows = await users.Users.OrderBy(x => x.Email).ToListAsync();
            var result = new List<object>(rows.Count);
            foreach (var user in rows)
                result.Add(new { user.Id, user.Email, user.IsEnabled, user.EmailConfirmed, user.TwoFactorEnabled, user.CanAccessPrivatePortfolio, user.CanUseCopilot, user.CreatedAtUtc, Roles = await users.GetRolesAsync(user) });
            return Results.Ok(result);
        }).WithName("ListAuthorizedUsers");
        admin.MapPost("/", async (CreateUserRequest input, ClaimsPrincipal actor, UserManager<MarketPilotUser> users, RoleManager<IdentityRole> roles, MarketPilotIdentityDbContext db, IMarketPilotEmailSender emailSender) =>
        {
            var allowed = new[] { "Administrator", "Analyst", "Viewer" };
            if (string.IsNullOrWhiteSpace(input.Email) || input.Roles is null || input.Roles.Length == 0 || input.Roles.Any(r => !allowed.Contains(r, StringComparer.Ordinal))) return Results.BadRequest(new { message = "A valid email and permitted role are required." });
            var user = new MarketPilotUser { UserName = input.Email.Trim(), Email = input.Email.Trim(), IsEnabled = true };
            var create = await users.CreateAsync(user);
            if (!create.Succeeded) return Results.ValidationProblem(create.Errors.ToDictionary(e => e.Code, e => new[] { e.Description }));
            foreach (var roleName in input.Roles.Distinct(StringComparer.Ordinal))
            {
                var role = await roles.FindByNameAsync(roleName); if (role is null) await roles.CreateAsync(new IdentityRole(roleName));
            }
            var roleResult = await users.AddToRolesAsync(user, input.Roles.Distinct(StringComparer.Ordinal));
            if (!roleResult.Succeeded) return Results.Problem("The user was created but permitted role assignment failed.", statusCode: 500);
            user.CanAccessPrivatePortfolio = input.CanAccessPrivatePortfolio;
            user.CanUseCopilot = input.CanUseCopilot;
            await users.UpdateAsync(user);
            var inviteToken = await users.GeneratePasswordResetTokenAsync(user);
            _ = await emailSender.SendAsync(new MarketPilotEmail(user.Email!, "AccountInvitationPasswordSetup", inviteToken, DateTimeOffset.UtcNow));
            var confirmationToken = await users.GenerateEmailConfirmationTokenAsync(user);
            _ = await emailSender.SendAsync(new MarketPilotEmail(user.Email!, "EmailConfirmation", confirmationToken, DateTimeOffset.UtcNow));
            await Audit(db, actor, user.Id, "UserCreated");
            return Results.Created($"/api/v2/auth/users/{user.Id}", new { user.Id, user.Email, user.IsEnabled });
        }).RequireRateLimiting("auth-attempts");
        admin.MapPatch("/{id}", async (string id, UpdateUserRequest input, ClaimsPrincipal actor, UserManager<MarketPilotUser> users, MarketPilotIdentityDbContext db) =>
        {
            var user = await users.FindByIdAsync(id); if (user is null) return Results.NotFound();
            var allowed = new[] { "Administrator", "Analyst", "Viewer" };
            if (input.Roles is not null && (input.Roles.Length == 0 || input.Roles.Any(role => !allowed.Contains(role, StringComparer.Ordinal)))) return Results.BadRequest(new { message = "At least one permitted role is required." });
            var actorId = actor.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var isTargetAdmin = await users.IsInRoleAsync(user, "Administrator");
            if (isTargetAdmin && (!input.IsEnabled || input.Roles is not null && !input.Roles.Contains("Administrator", StringComparer.Ordinal)))
            {
                var activeAdmins = await users.GetUsersInRoleAsync("Administrator");
                if (activeAdmins.Count(u => u.IsEnabled && u.Id != user.Id) == 0) return Results.Conflict(new { message = "The last enabled administrator cannot be disabled or demoted." });
            }
            user.IsEnabled = input.IsEnabled; user.DisabledAtUtc = input.IsEnabled ? null : DateTimeOffset.UtcNow;
            user.CanAccessPrivatePortfolio = input.CanAccessPrivatePortfolio; user.CanUseCopilot = input.CanUseCopilot;
            await users.UpdateAsync(user);
            if (input.Roles is not null)
            {
                var current = await users.GetRolesAsync(user); await users.RemoveFromRolesAsync(user, current); await users.AddToRolesAsync(user, input.Roles.Distinct(StringComparer.Ordinal));
            }
            await users.UpdateSecurityStampAsync(user);
            await Audit(db, actor, user.Id, input.IsEnabled ? "UserUpdated" : "UserDisabled");
            return Results.NoContent();
        });
        admin.MapPost("/{id}/revoke-sessions", async (string id, ClaimsPrincipal actor, UserManager<MarketPilotUser> users, MarketPilotIdentityDbContext db) =>
        {
            var user = await users.FindByIdAsync(id); if (user is null) return Results.NotFound(); await users.UpdateSecurityStampAsync(user); await Audit(db, actor, user.Id, "SessionsRevoked"); return Results.NoContent();
        });
        admin.MapPost("/{id}/invite", async (string id, UserManager<MarketPilotUser> users, IMarketPilotEmailSender emailSender, ClaimsPrincipal actor, MarketPilotIdentityDbContext db) =>
        {
            var user = await users.FindByIdAsync(id); if (user is null || !user.IsEnabled) return Results.NotFound();
            var inviteToken = await users.GeneratePasswordResetTokenAsync(user);
            var sent = await emailSender.SendAsync(new MarketPilotEmail(user.Email!, "AccountInvitationPasswordSetup", inviteToken, DateTimeOffset.UtcNow));
            var confirmationToken = await users.GenerateEmailConfirmationTokenAsync(user);
            sent &= await emailSender.SendAsync(new MarketPilotEmail(user.Email!, "EmailConfirmation", confirmationToken, DateTimeOffset.UtcNow));
            await Audit(db, actor, user.Id, "InvitationRequested");
            return sent ? Results.Accepted() : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }).RequireRateLimiting("auth-attempts");
        if (environment.IsDevelopment())
            admin.MapGet("/dev/email-outbox", (DevelopmentEmailOutbox outbox) => Results.Ok(outbox.Recent()))
                .WithSummary("Local Development test messages only; never available outside Development.");
        return endpoints;
    }

    private static async Task Audit(MarketPilotIdentityDbContext db, ClaimsPrincipal actor, string subjectId, string action)
    {
        var actorId = actor.FindFirstValue(ClaimTypes.NameIdentifier);
        if (actorId is null) return;
        db.SecurityAuditRecords.Add(new SecurityAuditRecord { ActorUserId = actorId, SubjectUserId = subjectId, Action = action });
        await db.SaveChangesAsync();
    }
}

public sealed record LoginRequest(string? Email, string Password, bool RememberMe, string? TwoFactorCode = null, bool RememberMachine = false, bool UseRecoveryCode = false);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record ResetRequest(string? Email);
public sealed record CompleteResetRequest(string? Email, string Token, string NewPassword);
public sealed record EnableTwoFactorRequest(string Code);
public sealed record DisableTwoFactorRequest(string Code);
public sealed record ConfirmEmailRequest(string? Email, string Token);
public sealed record CreateUserRequest(string Email, string[] Roles, bool CanAccessPrivatePortfolio, bool CanUseCopilot);
public sealed record UpdateUserRequest(bool IsEnabled, string[]? Roles, bool CanAccessPrivatePortfolio, bool CanUseCopilot);
