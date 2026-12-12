using System.Net;
using System.Net.Http.Json;
using MarketPilot.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MarketPilot.IntegrationTests;

public sealed class AuthenticationSecurityTests
{
    [Fact]
    public async Task DevelopmentBearerTokenIsNotAcceptedOutsideDevelopment()
    {
        var temp = Path.Combine(Path.GetTempPath(), "MarketPilotProductionAuthTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        var certificatePath = Path.Combine(temp, "dataprotection.pfx");
        var certificatePassword = Guid.NewGuid().ToString("N") + "!A";
        using (var rsa = System.Security.Cryptography.RSA.Create(2048))
        {
            var request = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=MarketPilot test key", rsa, System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1);
            using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));
            await File.WriteAllBytesAsync(certificatePath, certificate.Export(System.Security.Cryptography.X509Certificates.X509ContentType.Pfx, certificatePassword), TestContext.Current.CancellationToken);
        }
        try
        {
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Production");
                builder.UseSetting("ConnectionStrings:MarketPilot", "Server=(localdb)\\projectModels;Database=MarketPilotAuthProdTest;Integrated Security=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly");
                builder.UseSetting("ConnectionStrings:MarketPilotIdentity", "Server=(localdb)\\projectModels;Database=MarketPilotAuthProdTest;Integrated Security=True;TrustServerCertificate=True");
                builder.UseSetting("Database:LegacySchema", "dbo");
                builder.UseSetting("SnapshotCollection:Enabled", "false");
                builder.UseSetting("DataProtection:KeyPath", Path.Combine(temp, "keys"));
                builder.UseSetting("DataProtection:CertificatePath", certificatePath);
                builder.UseSetting("DataProtection:CertificatePassword", certificatePassword);
            });
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "development-only-test-value");
            using var response = await client.GetAsync("/api/v2/analytics/metrics", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
        finally { try { Directory.Delete(temp, recursive: true); } catch (IOException) { } }
    }

    [Fact]
    public async Task CookieSignInCsrfPermissionIsolationAndDisablementWorkAgainstDisposableLocalDb()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var databaseName = "MarketPilotAuthTest_" + Guid.NewGuid().ToString("N");
        var connection = $"Server=(localdb)\\projectModels;Database={databaseName};Integrated Security=True;TrustServerCertificate=True";
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:MarketPilot", connection);
            builder.UseSetting("ConnectionStrings:MarketPilotIdentity", connection);
            builder.UseSetting("Database:LegacySchema", "dbo");
            builder.UseSetting("SnapshotCollection:Enabled", "false");
            builder.UseSetting("Authentication:MaxAttemptsPerFiveMinutes", "50");
            builder.UseSetting("DataProtection:KeyPath", Path.Combine(Path.GetTempPath(), databaseName, "keys"));
            builder.UseSetting("History:DevelopmentAccessToken", "test-only-development-history-token");
            builder.UseSetting("Copilot:GitHubToken", string.Empty);
            builder.UseSetting("Copilot:Enabled", "true");
        });
        try
        {
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<MarketPilotIdentityDbContext>();
                await db.Database.MigrateAsync(cancellationToken);
                var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
                await roles.CreateAsync(new IdentityRole("Administrator"));
                await roles.CreateAsync(new IdentityRole("Analyst"));
                await roles.CreateAsync(new IdentityRole("Viewer"));
                var users = scope.ServiceProvider.GetRequiredService<UserManager<MarketPilotUser>>();
                var weakPasswordUser = new MarketPilotUser { UserName = "weak@example.test", Email = "weak@example.test" };
                Assert.False((await users.CreateAsync(weakPasswordUser, "short")).Succeeded);
                var account = new MarketPilotUser { UserName = "viewer@example.test", Email = "viewer@example.test", EmailConfirmed = true };
                Assert.True((await users.CreateAsync(account, "GoodPassword!2026A")).Succeeded);
                Assert.True((await users.AddToRoleAsync(account, "Viewer")).Succeeded);
                var admin = new MarketPilotUser { UserName = "admin@example.test", Email = "admin@example.test", EmailConfirmed = true };
                Assert.True((await users.CreateAsync(admin, "AdminPassword!2026A")).Succeeded);
                Assert.True((await users.AddToRoleAsync(admin, "Administrator")).Succeeded);
                var lockoutUser = new MarketPilotUser { UserName = "lockout@example.test", Email = "lockout@example.test", EmailConfirmed = true };
                Assert.True((await users.CreateAsync(lockoutUser, "LockoutPassword!2026A")).Succeeded);
                Assert.True((await users.AddToRoleAsync(lockoutUser, "Viewer")).Succeeded);
            }

            using (var anonymousPrivate = await client.GetAsync("/api/v2/analytics/metrics", cancellationToken))
                Assert.Equal(HttpStatusCode.Unauthorized, anonymousPrivate.StatusCode);
            using (var devTokenClient = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false }))
            {
                devTokenClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "test-only-development-history-token");
                using var devTokenPostWithoutCsrf = await devTokenClient.PostAsync("/api/v2/auth/forgot-password", JsonContent.Create(new { email = "unknown@example.test" }), cancellationToken);
                Assert.Equal(HttpStatusCode.BadRequest, devTokenPostWithoutCsrf.StatusCode);
                var devTokenCsrf = await GetCsrfToken(devTokenClient, cancellationToken);
                using var devTokenPostWithCsrf = await PostWithCsrf(devTokenClient, "/api/v2/auth/forgot-password", devTokenCsrf, new { email = "unknown@example.test" }, cancellationToken);
                Assert.Equal(HttpStatusCode.Accepted, devTokenPostWithCsrf.StatusCode);
            }
            string anonymousCsrfToken;
            using (var csrf = await client.GetAsync("/api/v2/auth/csrf", cancellationToken))
            {
                Assert.Equal(HttpStatusCode.OK, csrf.StatusCode);
                Assert.Contains("no-store", csrf.Headers.CacheControl?.ToString(), StringComparison.OrdinalIgnoreCase);
                var csrfBody = await csrf.Content.ReadFromJsonAsync<CsrfBody>(cancellationToken);
                Assert.False(string.IsNullOrWhiteSpace(csrfBody?.RequestToken));
                anonymousCsrfToken = csrfBody!.RequestToken!;
                using var invalidCsrf = await client.PostAsJsonAsync("/api/v2/auth/login", new { email = "viewer@example.test", password = "wrong", rememberMe = false }, cancellationToken);
                Assert.Equal(HttpStatusCode.BadRequest, invalidCsrf.StatusCode);
                using var malformedCsrf = await PostWithCsrf(client, "/api/v2/auth/login", "malformed-token", new { email = "viewer@example.test", password = "wrong", rememberMe = false }, cancellationToken);
                Assert.Equal(HttpStatusCode.BadRequest, malformedCsrf.StatusCode);
                using var invalidLogin = await Login(client, csrfBody.RequestToken!, "wrong", cancellationToken);
                Assert.Equal(HttpStatusCode.Unauthorized, invalidLogin.StatusCode);
                using var login = await Login(client, "viewer@example.test", "GoodPassword!2026A", csrfBody.RequestToken!, cancellationToken, rememberMe: true);
                Assert.Equal(HttpStatusCode.OK, login.StatusCode);
                Assert.Contains(login.Headers.GetValues("Set-Cookie"), value => value.StartsWith("MarketPilot.Auth=", StringComparison.Ordinal) && value.Contains("expires=", StringComparison.OrdinalIgnoreCase));
            }
            using (var authenticatedState = await client.GetAsync("/api/v2/auth/me", cancellationToken))
                Assert.True((await authenticatedState.Content.ReadFromJsonAsync<MeBody>(cancellationToken))?.Authenticated);

            using (var noPrivateGrant = await client.GetAsync("/api/v2/analytics/metrics", cancellationToken))
                Assert.Equal(HttpStatusCode.Forbidden, noPrivateGrant.StatusCode);
            using (var noCopilotGrant = await client.GetAsync("/api/v2/ai/models", cancellationToken))
                Assert.Equal(HttpStatusCode.Forbidden, noCopilotGrant.StatusCode);
            using (var noAdminRole = await client.GetAsync("/api/v2/auth/users/", cancellationToken))
                Assert.Equal(HttpStatusCode.Forbidden, noAdminRole.StatusCode);

            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<MarketPilotUser>>();
                var account = await users.FindByEmailAsync("viewer@example.test");
                Assert.NotNull(account);
                account.CanAccessPrivatePortfolio = true;
                Assert.True((await users.UpdateAsync(account)).Succeeded);
            }
            using (var privateGranted = await client.GetAsync("/api/v2/analytics/metrics", cancellationToken))
                Assert.Equal(HttpStatusCode.OK, privateGranted.StatusCode);

            // A request token minted for the anonymous identity must not be
            // accepted after sign-in; the client must acquire a fresh pair.
            using (var staleIdentityToken = await PostWithCsrf(client, "/api/v2/auth/logout", anonymousCsrfToken, new { }, cancellationToken))
                Assert.Equal(HttpStatusCode.BadRequest, staleIdentityToken.StatusCode);
            var logoutToken = await GetCsrfToken(client, cancellationToken);
            using (var blockedLogout = await client.PostAsync("/api/v2/auth/logout", JsonContent.Create(new { }), cancellationToken))
                Assert.Equal(HttpStatusCode.BadRequest, blockedLogout.StatusCode);
            using (var logout = await PostWithCsrf(client, "/api/v2/auth/logout", logoutToken, new { }, cancellationToken))
                Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
            using (var signedOut = await client.GetAsync("/api/v2/auth/me", cancellationToken))
            {
                var state = await signedOut.Content.ReadFromJsonAsync<MeBody>(cancellationToken);
                Assert.False(state?.Authenticated);
            }
            using (var expiredIdentityLoginToken = await Login(client, "viewer@example.test", "GoodPassword!2026A", logoutToken, cancellationToken))
                Assert.Equal(HttpStatusCode.BadRequest, expiredIdentityLoginToken.StatusCode);
            using (var csrf = await client.GetAsync("/api/v2/auth/csrf", cancellationToken))
            {
                var body = await csrf.Content.ReadFromJsonAsync<CsrfBody>(cancellationToken);
                using var relogin = await Login(client, "viewer@example.test", "GoodPassword!2026A", body!.RequestToken!, cancellationToken);
                Assert.Equal(HttpStatusCode.OK, relogin.StatusCode);
            }
            for (var cycle = 0; cycle < 2; cycle++)
            {
                var cycleLogoutToken = await GetCsrfToken(client, cancellationToken);
                using (var cycleLogout = await PostWithCsrf(client, "/api/v2/auth/logout", cycleLogoutToken, new { }, cancellationToken))
                    Assert.Equal(HttpStatusCode.NoContent, cycleLogout.StatusCode);
                using (var cycleSignedOut = await client.GetAsync("/api/v2/auth/me", cancellationToken))
                    Assert.False((await cycleSignedOut.Content.ReadFromJsonAsync<MeBody>(cancellationToken))?.Authenticated);
                var cycleLoginToken = await GetCsrfToken(client, cancellationToken);
                using (var cycleLogin = await Login(client, "viewer@example.test", "GoodPassword!2026A", cycleLoginToken, cancellationToken))
                    Assert.Equal(HttpStatusCode.OK, cycleLogin.StatusCode);
                using var cycleSignedIn = await client.GetAsync("/api/v2/auth/me", cancellationToken);
                Assert.True((await cycleSignedIn.Content.ReadFromJsonAsync<MeBody>(cancellationToken))?.Authenticated);
            }

            using var adminClient = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            var adminCsrf = await GetCsrfToken(adminClient, cancellationToken);
            using (var adminLogin = await Login(adminClient, "admin@example.test", "AdminPassword!2026A", adminCsrf, cancellationToken))
                Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<MarketPilotUser>>();
                var authenticatedAdministrator = await users.FindByEmailAsync("admin@example.test");
                Assert.NotNull(authenticatedAdministrator);
                authenticatedAdministrator.CanUseCopilot = true;
                Assert.True((await users.UpdateAsync(authenticatedAdministrator)).Succeeded);
            }
            Assert.True(string.IsNullOrEmpty(factory.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["Copilot:GitHubToken"]));
            var aiRequest = new { conversationId = "csrf-regression", message = "Explain market price versus unrealised P/L.", modelId = "gpt-6-luna" };
            using (var aiWithoutCsrf = await adminClient.PostAsJsonAsync("/api/v2/ai/chat", aiRequest, cancellationToken))
                Assert.Equal(HttpStatusCode.BadRequest, aiWithoutCsrf.StatusCode);
            var aiCsrf = await GetCsrfToken(adminClient, cancellationToken);
            using (var aiWithCsrf = await PostWithCsrf(adminClient, "/api/v2/ai/chat", aiCsrf, aiRequest, cancellationToken))
            {
                Assert.Equal(HttpStatusCode.OK, aiWithCsrf.StatusCode);
                Assert.Equal("text/event-stream", aiWithCsrf.Content.Headers.ContentType?.MediaType);
                var streamError = await aiWithCsrf.Content.ReadAsStringAsync(cancellationToken);
                Assert.Contains("MarketPilot Copilot authentication is not configured.", streamError);
                Assert.DoesNotContain("Exception", streamError, StringComparison.OrdinalIgnoreCase);
            }
            using (var noImplicitPortfolio = await adminClient.GetAsync("/api/v2/analytics/metrics", cancellationToken))
                Assert.Equal(HttpStatusCode.Forbidden, noImplicitPortfolio.StatusCode);
            using (var adminUsers = await adminClient.GetAsync("/api/v2/auth/users/", cancellationToken))
                Assert.Equal(HttpStatusCode.OK, adminUsers.StatusCode);
            var createUserCsrf = await GetCsrfToken(adminClient, cancellationToken);
            using (var createUser = await PostWithCsrf(adminClient, "/api/v2/auth/users/", createUserCsrf,
                new { email = "invitee@example.test", roles = new[] { "Analyst" }, canAccessPrivatePortfolio = false, canUseCopilot = false }, cancellationToken))
                Assert.Equal(HttpStatusCode.Created, createUser.StatusCode);
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<MarketPilotUser>>();
                var invitee = await users.FindByEmailAsync("invitee@example.test");
                Assert.NotNull(invitee);
                Assert.False(invitee.EmailConfirmed);
                Assert.False(invitee.CanAccessPrivatePortfolio);
                Assert.False(invitee.CanUseCopilot);
                Assert.Equal(new[] { "Analyst" }, await users.GetRolesAsync(invitee));
            }

            var setupCsrf = await GetCsrfToken(adminClient, cancellationToken);
            string authenticatorKey;
            using (var setup = await PostWithCsrf(adminClient, "/api/v2/auth/2fa/setup", setupCsrf, new { }, cancellationToken))
            {
                Assert.Equal(HttpStatusCode.OK, setup.StatusCode);
                authenticatorKey = (await setup.Content.ReadFromJsonAsync<AuthenticatorSetupBody>(cancellationToken))!.SharedKey;
            }
            var enableCsrf = await GetCsrfToken(adminClient, cancellationToken);
            string authenticatorCode;
            string adminId;
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<MarketPilotUser>>();
                var admin = await users.FindByEmailAsync("admin@example.test");
                Assert.NotNull(admin);
                adminId = admin.Id;
                authenticatorCode = CreateAuthenticatorCode(authenticatorKey);
                Assert.True(await users.VerifyTwoFactorTokenAsync(admin, users.Options.Tokens.AuthenticatorTokenProvider, authenticatorCode));
            }
            using (var enable = await PostWithCsrf(adminClient, "/api/v2/auth/2fa/enable", enableCsrf, new { code = authenticatorCode }, cancellationToken))
            {
                var enableBody = enable.StatusCode == HttpStatusCode.OK ? null : await enable.Content.ReadAsStringAsync(cancellationToken);
                Assert.True(enable.StatusCode == HttpStatusCode.OK, $"Two-factor activation failed: {enable.StatusCode} {enableBody}");
                var result = await enable.Content.ReadFromJsonAsync<RecoveryBody>(cancellationToken);
                Assert.Equal(10, result?.RecoveryCodes.Length);
                Assert.All(result!.RecoveryCodes, code => Assert.False(string.IsNullOrWhiteSpace(code)));
                await using (var scope = factory.Services.CreateAsyncScope())
                {
                    var users = scope.ServiceProvider.GetRequiredService<UserManager<MarketPilotUser>>();
                    var admin = await users.FindByEmailAsync("admin@example.test");
                    Assert.NotNull(admin);
                    Assert.True((await users.RedeemTwoFactorRecoveryCodeAsync(admin, result.RecoveryCodes[0])).Succeeded);
                }
                var logoutCsrf = await GetCsrfToken(adminClient, cancellationToken);
                using (var logout = await PostWithCsrf(adminClient, "/api/v2/auth/logout", logoutCsrf, new { }, cancellationToken))
                    Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
                var loginCsrf = await GetCsrfToken(adminClient, cancellationToken);
                var authenticatorLoginCode = CreateAuthenticatorCode(authenticatorKey);
                using (var passwordStage = await Login(adminClient, "admin@example.test", "AdminPassword!2026A", loginCsrf, cancellationToken))
                {
                    Assert.Equal(HttpStatusCode.OK, passwordStage.StatusCode);
                    var stage = await passwordStage.Content.ReadFromJsonAsync<TwoFactorRequiredBody>(cancellationToken);
                    Assert.True(stage?.RequiresTwoFactor);
                    using var notAuthenticated = await adminClient.GetAsync("/api/v2/auth/me", cancellationToken);
                    Assert.Equal(false, (await notAuthenticated.Content.ReadFromJsonAsync<AuthenticationStateBody>(cancellationToken))?.Authenticated);
                }
                loginCsrf = await GetCsrfToken(adminClient, cancellationToken);
                using var twoFactorLogin = await Login(adminClient, "admin@example.test", "AdminPassword!2026A", loginCsrf, cancellationToken, authenticatorLoginCode, rememberMe: true);
                Assert.Equal(HttpStatusCode.OK, twoFactorLogin.StatusCode);
                Assert.Contains(twoFactorLogin.Headers.GetValues("Set-Cookie"), value => value.StartsWith("MarketPilot.Auth=", StringComparison.Ordinal) && value.Contains("expires=", StringComparison.OrdinalIgnoreCase));
            }
            var roleChangeCsrf = await GetCsrfToken(adminClient, cancellationToken);
            using (var lastAdminDemotion = await PatchWithCsrf(adminClient, $"/api/v2/auth/users/{Uri.EscapeDataString(adminId)}", roleChangeCsrf,
                new { isEnabled = true, roles = new[] { "Viewer" }, canAccessPrivatePortfolio = false, canUseCopilot = false }, cancellationToken))
                Assert.Equal(HttpStatusCode.Conflict, lastAdminDemotion.StatusCode);

            var resetCsrf = await GetCsrfToken(client, cancellationToken);
            using var knownReset = await PostWithCsrf(client, "/api/v2/auth/forgot-password", resetCsrf, new { email = "viewer@example.test" }, cancellationToken);
            using var unknownReset = await PostWithCsrf(client, "/api/v2/auth/forgot-password", resetCsrf, new { email = "unknown@example.test" }, cancellationToken);
            Assert.Equal(HttpStatusCode.Accepted, knownReset.StatusCode);
            Assert.Equal(HttpStatusCode.Accepted, unknownReset.StatusCode);
            Assert.Equal(await knownReset.Content.ReadAsStringAsync(cancellationToken), await unknownReset.Content.ReadAsStringAsync(cancellationToken));
            using var outboxResponse = await adminClient.GetAsync("/api/v2/auth/users/dev/email-outbox", cancellationToken);
            var messages = await outboxResponse.Content.ReadFromJsonAsync<EmailOutboxItem[]>(cancellationToken);
            var resetMessage = Assert.Single(messages!, item => item.Purpose == "PasswordReset" && item.Recipient == "viewer@example.test");
            var completeResetCsrf = await GetCsrfToken(client, cancellationToken);
            using (var reset = await PostWithCsrf(client, "/api/v2/auth/reset-password", completeResetCsrf,
                new { email = "viewer@example.test", token = resetMessage.ActionToken, newPassword = "ResetPassword!2026A" }, cancellationToken))
                Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
            using (var invalidatedSession = await client.GetAsync("/api/v2/analytics/metrics", cancellationToken))
                Assert.Equal(HttpStatusCode.Unauthorized, invalidatedSession.StatusCode);
            var reauthenticationCsrf = await GetCsrfToken(client, cancellationToken);
            using (var newPasswordLogin = await Login(client, "viewer@example.test", "ResetPassword!2026A", reauthenticationCsrf, cancellationToken))
                Assert.Equal(HttpStatusCode.OK, newPasswordLogin.StatusCode);

            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<MarketPilotUser>>();
                var account = await users.FindByEmailAsync("viewer@example.test");
                Assert.NotNull(account);
                account.IsEnabled = false;
                Assert.True((await users.UpdateSecurityStampAsync(account)).Succeeded);
            }
            using var disabled = await client.GetAsync("/api/v2/analytics/metrics", cancellationToken);
            Assert.Equal(HttpStatusCode.Unauthorized, disabled.StatusCode);

            using var lockoutClient = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            var lockoutCsrf = await GetCsrfToken(lockoutClient, cancellationToken);
            for (var attempt = 0; attempt < 5; attempt++)
            {
                using var rejected = await Login(lockoutClient, "lockout@example.test", "IncorrectPassword!2026A", lockoutCsrf, cancellationToken);
                Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
            }
            using (var lockedValidPassword = await Login(lockoutClient, "lockout@example.test", "LockoutPassword!2026A", lockoutCsrf, cancellationToken))
                Assert.Equal(HttpStatusCode.Unauthorized, lockedValidPassword.StatusCode);
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<MarketPilotUser>>();
                var lockoutUser = await users.FindByEmailAsync("lockout@example.test");
                Assert.NotNull(lockoutUser);
                Assert.True(lockoutUser.LockoutEnd > DateTimeOffset.UtcNow);
            }
        }
        finally
        {
            await using var master = new Microsoft.Data.SqlClient.SqlConnection("Server=(localdb)\\projectModels;Database=master;Integrated Security=True;TrustServerCertificate=True");
            await master.OpenAsync(cancellationToken);
            await using var command = master.CreateCommand();
            command.CommandText = $"IF DB_ID(N'{databaseName}') IS NOT NULL BEGIN ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}]; END";
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static async Task<HttpResponseMessage> Login(HttpClient client, string token, string password, CancellationToken cancellationToken) => await Login(client, "viewer@example.test", password, token, cancellationToken);

    private static async Task<HttpResponseMessage> Login(HttpClient client, string email, string password, string token, CancellationToken cancellationToken, string? twoFactorCode = null, bool useRecoveryCode = false, bool rememberMe = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v2/auth/login")
        { Content = JsonContent.Create(new { email, password, rememberMe, twoFactorCode, useRecoveryCode }) };
        request.Headers.Add("X-CSRF-TOKEN", token);
        return await client.SendAsync(request, cancellationToken);
    }

    private static async Task<string> GetCsrfToken(HttpClient client, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync("/api/v2/auth/csrf", cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CsrfBody>(cancellationToken))!.RequestToken!;
    }

    private static async Task<HttpResponseMessage> PostWithCsrf(HttpClient client, string path, string token, object body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", token);
        return await client.SendAsync(request, cancellationToken);
    }

    private static async Task<HttpResponseMessage> PatchWithCsrf(HttpClient client, string path, string token, object body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Patch, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", token);
        return await client.SendAsync(request, cancellationToken);
    }

    private static string CreateAuthenticatorCode(string sharedKey)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bits = 0; var buffer = 0; var key = new List<byte>();
        foreach (var character in sharedKey.Replace("=", "", StringComparison.Ordinal).ToUpperInvariant())
        {
            var value = alphabet.IndexOf(character);
            if (value < 0) throw new InvalidOperationException("The test authenticator key was malformed.");
            buffer = (buffer << 5) | value; bits += 5;
            if (bits >= 8) { key.Add((byte)(buffer >> (bits - 8))); bits -= 8; }
        }
        var counter = BitConverter.GetBytes(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
        if (BitConverter.IsLittleEndian) Array.Reverse(counter);
        using var hmac = new System.Security.Cryptography.HMACSHA1(key.ToArray());
        var digest = hmac.ComputeHash(counter);
        var offset = digest[^1] & 0x0f;
        var binary = ((digest[offset] & 0x7f) << 24) | ((digest[offset + 1] & 0xff) << 16) | ((digest[offset + 2] & 0xff) << 8) | (digest[offset + 3] & 0xff);
        return (binary % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private sealed record CsrfBody(string RequestToken);
    private sealed record MeBody(bool Authenticated);
    private sealed record RecoveryBody(string[] RecoveryCodes);
    private sealed record TwoFactorRequiredBody(bool RequiresTwoFactor);
    private sealed record AuthenticationStateBody(bool Authenticated);
    private sealed record AuthenticatorSetupBody(string SharedKey);
    private sealed record EmailOutboxItem(string Recipient, string Purpose, string ActionToken, DateTimeOffset CreatedAtUtc);
}
