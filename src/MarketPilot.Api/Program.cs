using Asp.Versioning;
using MarketPilot.Api.History;
using MarketPilot.Api.Analytics;
using MarketPilot.Api.Security;
using MarketPilot.Api.Providers;
using MarketPilot.Api.MarketData;
using MarketPilot.Api.AI;
using MarketPilot.Api.Research;
using MarketPilot.Api.Intelligence;
using MarketPilot.Api.PublicMarket;
using Microsoft.AspNetCore.Authentication;
using MarketPilot.Infrastructure;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using System.Threading.RateLimiting;
using MarketPilot.Infrastructure.Data;
using Microsoft.AspNetCore.DataProtection;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);
builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);

builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        context.ProblemDetails.Instance = context.HttpContext.Request.Path;
        context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
    };
});
var dataProtectionPath = builder.Configuration["DataProtection:KeyPath"];
if (builder.Environment.IsDevelopment())
    dataProtectionPath ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarketPilotV2", "DataProtectionKeys");
if (string.IsNullOrWhiteSpace(dataProtectionPath))
    throw new InvalidOperationException("DataProtection:KeyPath must point to a persistent protected key store outside Development.");
Directory.CreateDirectory(dataProtectionPath);
var dataProtection = builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(dataProtectionPath)).SetApplicationName("MarketPilot.V2");
if (builder.Environment.IsDevelopment() && OperatingSystem.IsWindows()) dataProtection.ProtectKeysWithDpapi();
if (!builder.Environment.IsDevelopment())
{
    var certificatePath = builder.Configuration["DataProtection:CertificatePath"];
    var certificatePassword = builder.Configuration["DataProtection:CertificatePassword"];
    if (string.IsNullOrWhiteSpace(certificatePath) || string.IsNullOrWhiteSpace(certificatePassword))
        throw new InvalidOperationException("Production Data Protection requires DataProtection:CertificatePath and DataProtection:CertificatePassword from protected configuration.");
    var certificate = System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadPkcs12FromFile(certificatePath, certificatePassword,
        System.Security.Cryptography.X509Certificates.X509KeyStorageFlags.MachineKeySet | System.Security.Cryptography.X509Certificates.X509KeyStorageFlags.EphemeralKeySet);
    dataProtection.ProtectKeysWithCertificate(certificate);
}
builder.Services.AddExceptionHandler<MarketPilot.Api.ProblemDetailsExceptionHandler>();
builder.Services.AddOpenApi("v2");
builder.Services.AddResponseCompression(options => options.EnableForHttps = true);
builder.Services.AddApiVersioning(options =>
{
    options.DefaultApiVersion = new ApiVersion(2.0);
    options.AssumeDefaultVersionWhenUnspecified = false;
    options.ReportApiVersions = true;
    options.ApiVersionReader = new UrlSegmentApiVersionReader();
});

builder.Services.AddMarketPilotInfrastructure(builder.Configuration);
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddSingleton<DevelopmentEmailOutbox>();
    builder.Services.AddSingleton<IMarketPilotEmailSender>(sp => sp.GetRequiredService<DevelopmentEmailOutbox>());
}
else builder.Services.AddSingleton<IMarketPilotEmailSender, UnconfiguredEmailSender>();
builder.Services.Configure<IdentityOptions>(options =>
{
    options.User.RequireUniqueEmail = true;
    options.SignIn.RequireConfirmedEmail = true;
    options.Password.RequiredLength = 14;
    options.Password.RequireDigit = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireNonAlphanumeric = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
});
const string authSelector = "MarketPilotAuthentication";
var authenticationBuilder = builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = authSelector;
    options.DefaultAuthenticateScheme = authSelector;
    options.DefaultChallengeScheme = authSelector;
    options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
})
.AddPolicyScheme(authSelector, "MarketPilot cookie authentication with Development token compatibility", options =>
{
    options.ForwardDefaultSelector = context =>
        builder.Environment.IsDevelopment() && context.Request.Headers.ContainsKey("Authorization")
            ? DevelopmentHistoryTokenHandler.SchemeName
            : IdentityConstants.ApplicationScheme;
});
if (builder.Environment.IsDevelopment())
    authenticationBuilder.AddScheme<AuthenticationSchemeOptions, DevelopmentHistoryTokenHandler>(DevelopmentHistoryTokenHandler.SchemeName, _ => { });
authenticationBuilder.AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "MarketPilot.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
    options.Events.OnValidatePrincipal = async context =>
    {
        var users = context.HttpContext.RequestServices.GetRequiredService<UserManager<MarketPilotUser>>();
        var user = await users.GetUserAsync(context.Principal!);
        var stampClaimType = context.HttpContext.RequestServices.GetRequiredService<IOptions<IdentityOptions>>().Value.ClaimsIdentity.SecurityStampClaimType;
        var cookieStamp = context.Principal?.FindFirst(stampClaimType)?.Value;
        var currentStamp = user is null ? null : await users.GetSecurityStampAsync(user);
        if (user is not { IsEnabled: true } || string.IsNullOrWhiteSpace(cookieStamp) || !string.Equals(cookieStamp, currentStamp, StringComparison.Ordinal))
        { context.RejectPrincipal(); await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme); }
    };
    options.Events.OnRedirectToLogin = context => { context.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
    options.Events.OnRedirectToAccessDenied = context => { context.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
});
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.Name = "MarketPilot.AntiForgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});
builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, UserPermissionHandler>();
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("Administrator", policy => policy.RequireRole("Administrator"))
    .AddPolicy("Analyst", policy => policy.RequireRole("Administrator", "Analyst"))
    .AddPolicy("Viewer", policy => policy.RequireRole("Administrator", "Analyst", "Viewer"))
    .AddPolicy("PrivatePortfolio", policy => policy.RequireAuthenticatedUser().AddRequirements(new UserPermissionRequirement("PrivatePortfolio")))
    .AddPolicy("Copilot", policy => policy.RequireAuthenticatedUser().AddRequirements(new UserPermissionRequirement("Copilot")));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    var authenticationLimit = Math.Clamp(builder.Configuration.GetValue<int?>("Authentication:MaxAttemptsPerFiveMinutes") ?? 10, 1, 1000);
    options.AddPolicy("auth-attempts", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = authenticationLimit, Window = TimeSpan.FromMinutes(5), QueueLimit = 0, AutoReplenishment = true }));
    options.AddPolicy("ai-per-user", context =>
    {
        var limit = Math.Clamp(context.RequestServices.GetRequiredService<IOptionsMonitor<CopilotOptions>>().CurrentValue.MaxRequestsPerMinute, 1, 1000);
        return RateLimitPartition.GetFixedWindowLimiter(
            context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "anonymous",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true });
    });
});
builder.Services.AddScoped<HistoryQueryService>();
builder.Services.AddScoped<FinancialAnalyticsService>();
builder.Services.Configure<OandaProviderOptions>(builder.Configuration.GetSection("Account"));
builder.Services.Configure<AlpacaProviderOptions>(builder.Configuration.GetSection("AccountCrypto"));
builder.Services.Configure<OandaBusinessOptions>(builder.Configuration.GetSection("OandaBusiness"));
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<ProviderSnapshotCache>();
builder.Services.AddSingleton<OandaProviderService>();
builder.Services.AddSingleton<AlpacaProviderService>();
builder.Services.Configure<MarketDataOptions>(builder.Configuration.GetSection("MarketData"));
builder.Services.AddSingleton<MarketDataService>();
builder.Services.AddHttpClient("OfficialFinancialResearch", client =>
{
    client.Timeout = TimeSpan.FromSeconds(12);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("MarketPilotV2/1.0 (official public research feeds)");
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<OfficialFinancialResearchService>();
builder.Services.AddHttpClient("BlsPublicData", client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("MarketPilotV2/1.0 (read-only public economic series)");
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<BlsEconomicDataService>();
builder.Services.AddSingleton<PublicMarketOverviewService>();
builder.Services.AddOptions<MarketAlertOptions>().Bind(builder.Configuration.GetSection("MarketAlerts"))
    .Validate(x => x.GlobalIndexMovePercent > 0 && x.CryptocurrencyMovePercent > 0 && x.SevenDayMovePercent > 0 && x.ThirtyDayMovePercent > 0 && x.MarginUtilisationPercent > 0 && x.AccountNavOrEquityChangePercent > 0 && x.CooldownMinutes is >= 0 and <= 1440, "Market alert thresholds must be positive; cooldown must be from 0 to 1440 minutes.")
    .ValidateOnStart();
builder.Services.AddOptions<DailyBriefingScheduleOptions>().Bind(builder.Configuration.GetSection("DailyBriefing"))
    .Validate(x => TimeOnly.TryParse(x.PreferredTime, out _) && TryBriefingTimeZone(x.TimeZone) && x.MaximumGenerationsPerDay is >= 1 and <= 5, "DailyBriefing requires a valid time, timezone, and daily limit.")
    .ValidateOnStart();
builder.Services.AddSingleton<MarketAlertService>();
builder.Services.AddSingleton<CopilotUsageLedger>();
builder.Services.Configure<CopilotOptions>(builder.Configuration.GetSection("Copilot"));
builder.Services.AddSingleton<CopilotMarketService>();
builder.Services.AddScoped<SnapshotManualCollector>();
builder.Services.AddSingleton<SnapshotSchedulerState>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpClient("OandaPractice", client => client.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddHttpClient("AlpacaPaper", client => client.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddHttpClient("AlpacaMarketData", client => client.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddOptions<SnapshotCollectionOptions>()
    .Bind(builder.Configuration.GetSection("SnapshotCollection"))
    .Validate(options => SnapshotCollectionOptions.IsValidInterval(options.IntervalMinutes), "SnapshotCollection:IntervalMinutes must be exactly 60 for UTC hourly collection.")
    .Validate(options => !options.Enabled || SnapshotDestinationSafety.IsApprovedCollectionTarget(
        builder.Environment.EnvironmentName,
        builder.Configuration.GetConnectionString("MarketPilot"),
        builder.Configuration.GetConnectionString("MarketPilotSnapshots"),
        builder.Configuration.GetConnectionString("MarketPilotIdentity"),
        options.ProductionEnablementConfirmed,
        builder.Configuration["Database:ApprovedLocalDatabase"],
        builder.Configuration["Database:ApprovedLocalDbInstance"],
        builder.Configuration["Database:ApprovedProductionDataSource"],
        builder.Configuration["Database:ApprovedProductionDatabase"]),
        "Enabled collection requires all configured database connections to match the approved environment-specific destination; Production additionally requires explicit confirmation.")
    .ValidateOnStart();
builder.Services.AddHostedService<SnapshotCollectionWorker>();

builder.Services.AddHealthChecks()
    .AddCheck("application", () => HealthCheckResult.Healthy(), tags: ["live", "ready"]);

var configuredOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
if (configuredOrigins.Any(origin => !Uri.TryCreate(origin, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || origin.Contains('*') || !builder.Environment.IsDevelopment() && uri.Scheme != Uri.UriSchemeHttps))
    throw new InvalidOperationException("Cors:AllowedOrigins must contain exact absolute HTTP(S) origins without wildcards.");
var corsOrigins = configuredOrigins.Concat(builder.Environment.IsDevelopment()
    ? new[] { "http://localhost:5173", "http://127.0.0.1:5173", "http://localhost:5175", "http://127.0.0.1:5175" }
    : Array.Empty<string>()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
builder.Services.AddCors(options => options.AddPolicy("Application", policy => policy
    .WithOrigins(corsOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

var app = builder.Build();
app.UseResponseCompression();
app.UseExceptionHandler();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}
app.Use(async (context, next) =>
{
    context.Response.Headers.TryAdd("X-Content-Type-Options", "nosniff");
    context.Response.Headers.TryAdd("X-Frame-Options", "DENY");
    context.Response.Headers.TryAdd("Referrer-Policy", "strict-origin-when-cross-origin");
    context.Response.Headers.TryAdd("Permissions-Policy", "camera=(), microphone=(), geolocation=()");
    context.Response.Headers.TryAdd("Content-Security-Policy", "default-src 'self'; frame-ancestors 'none'; object-src 'none'; base-uri 'self'; form-action 'self'; upgrade-insecure-requests; script-src 'self' 'unsafe-inline' https://s3.tradingview.com https://www.tradingview.com https://*.tradingview.com; style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; font-src 'self' data: https://fonts.gstatic.com; img-src 'self' data: blob: https://*.tradingview.com; connect-src 'self' https://*.tradingview.com wss://*.tradingview.com; frame-src https://www.tradingview.com https://*.tradingview.com https://www.tradingview-widget.com");
    var bodyLimit = context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
    if (bodyLimit is { IsReadOnly: false }) bodyLimit.MaxRequestBodySize = 1_048_576;
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseStatusCodePages(async statusContext =>
{
    var httpContext = statusContext.HttpContext;
    var details = new ProblemDetails
    {
        Status = httpContext.Response.StatusCode,
        Title = "The request could not be completed.",
        Type = $"https://httpstatuses.com/{httpContext.Response.StatusCode}",
        Instance = httpContext.Request.Path
    };
    details.Extensions["traceId"] = httpContext.TraceIdentifier;
    await httpContext.RequestServices.GetRequiredService<IProblemDetailsService>().TryWriteAsync(
        new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = details });
});
app.UseCors("Application");
app.UseAuthentication();
app.UseRateLimiter();
app.Use(async (context, next) =>
{
    if (HttpMethods.IsPost(context.Request.Method) || HttpMethods.IsPut(context.Request.Method) || HttpMethods.IsPatch(context.Request.Method) || HttpMethods.IsDelete(context.Request.Method))
    {
        try { await context.RequestServices.GetRequiredService<Microsoft.AspNetCore.Antiforgery.IAntiforgery>().ValidateRequestAsync(context); }
        catch (Microsoft.AspNetCore.Antiforgery.AntiforgeryValidationException)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new { title = "A valid anti-forgery token is required." });
            return;
        }
    }
    await next();
});
app.UseAuthorization();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi("/openapi/{documentName}.json");
}

static bool TryBriefingTimeZone(string zone) { try { _ = TimeZoneInfo.FindSystemTimeZoneById(zone); return true; } catch (TimeZoneNotFoundException) { return false; } catch (InvalidTimeZoneException) { return false; } }

static Task WriteHealth(HttpContext context, HealthReport report) =>
    context.Response.WriteAsJsonAsync(new { status = report.Status.ToString() }, context.RequestAborted);

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("live"),
    ResponseWriter = WriteHealth
}).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    ResponseWriter = WriteHealth
}).AllowAnonymous();

app.MapHistoryEndpoints();
app.MapProviderEndpoints();
app.MapMarketDataEndpoints();
app.MapCopilotEndpoints();
app.MapCopilotUsageEndpoints();
app.MapIntelligenceEndpoints();
app.MapFinancialResearchEndpoints();
app.MapPublicMarketEndpoints();
app.MapFinancialAnalyticsEndpoints();
app.MapAuthenticationEndpoints(app.Environment);
if (app.Environment.IsDevelopment())
{
    app.MapSnapshotCollectionEndpoints();
}

// Serve the built React application from the same origin when Client/dist is copied
// into wwwroot by the production publish script. Unknown API and health routes stay 404.
app.MapFallback("/{**path}", (HttpContext context, IWebHostEnvironment environment) =>
{
    var path = context.Request.Path;
    if (path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/openapi", StringComparison.OrdinalIgnoreCase))
        return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "The request could not be completed.");
    if (!(HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
        || !context.Request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase))
        return Results.NotFound();

    var indexPath = string.IsNullOrWhiteSpace(environment.WebRootPath)
        ? null
        : Path.Combine(environment.WebRootPath, "index.html");
    return indexPath is not null && File.Exists(indexPath)
        ? Results.File(indexPath, "text/html; charset=utf-8")
        : Results.NotFound();
}).AllowAnonymous();

var apiV2 = app.NewVersionedApi("MarketPilot API").MapGroup("/api/v{version:apiVersion}");
apiV2.MapGet("/status", (CancellationToken cancellationToken) =>
    cancellationToken.IsCancellationRequested
        ? Results.StatusCode(499)
        : Results.Ok(new { name = "MarketPilot API", version = "2.0", status = "Foundation" }))
    .HasApiVersion(2.0)
    .WithName("GetApiStatus")
    .WithSummary("Returns non-sensitive API foundation status.")
    .AllowAnonymous();

app.Run();

public partial class Program;
