using System.Text.RegularExpressions;
using MarketPilot.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

// Match the API's Development configuration order. The Identity connection is
// currently defined in the API's appsettings.Development.json, while the
// provisioner previously loaded User Secrets only. Both projects share the
// same UserSecretsId, so secrets and environment overrides retain precedence.
var projectRoot = FindProjectRoot();
if (projectRoot is null)
{
    Console.Error.WriteLine("Could not locate the MarketPilot V2 project configuration.");
    return 2;
}

var apiConfigurationPath = Path.Combine(projectRoot, "src", "MarketPilot.Api");
var environmentName = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
    ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
    ?? "Development";
var configuration = new ConfigurationBuilder()
    .SetBasePath(apiConfigurationPath)
    .AddJsonFile("appsettings.json", optional: true)
    .AddJsonFile($"appsettings.{environmentName}.json", optional: true)
    .AddUserSecrets<Program>(optional: true)
    .AddEnvironmentVariables()
    .Build();
var connectionString = configuration.GetConnectionString("MarketPilotIdentity");
var approvedLocalDatabase = configuration["Database:ApprovedLocalDatabase"];
var approvedLocalDbInstance = configuration["Database:ApprovedLocalDbInstance"];
if (string.IsNullOrWhiteSpace(connectionString))
{
    Console.Error.WriteLine("Required local configuration key is missing: ConnectionStrings:MarketPilotIdentity.");
    return 2;
}

Microsoft.Data.SqlClient.SqlConnectionStringBuilder sql;
try { sql = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connectionString); }
catch { Console.Error.WriteLine("The local connection configuration is invalid."); return 2; }
if (string.IsNullOrWhiteSpace(approvedLocalDatabase) || string.IsNullOrWhiteSpace(approvedLocalDbInstance) ||
    !Regex.IsMatch(approvedLocalDbInstance, "^[A-Za-z0-9_.-]{1,128}$", RegexOptions.CultureInvariant) ||
    !string.Equals(sql.DataSource, $@"(localdb)\{approvedLocalDbInstance}", StringComparison.OrdinalIgnoreCase) ||
    !string.Equals(sql.InitialCatalog, approvedLocalDatabase, StringComparison.OrdinalIgnoreCase) || !sql.IntegratedSecurity)
{
    Console.Error.WriteLine("Provisioning is permitted only for the approved LocalDB development database.");
    return 2;
}

var services = new ServiceCollection();
services.AddDbContext<MarketPilotIdentityDbContext>(options => options.UseSqlServer(connectionString, sqlOptions => sqlOptions
    .MigrationsHistoryTable("__MarketPilotIdentityMigrationsHistory", "dbo")));
services.AddIdentityCore<MarketPilotUser>(options =>
{
    options.User.RequireUniqueEmail = true;
    options.Password.RequiredLength = 14;
    options.Password.RequireDigit = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireNonAlphanumeric = true;
}).AddRoles<IdentityRole>().AddEntityFrameworkStores<MarketPilotIdentityDbContext>();
await using var provider = services.BuildServiceProvider();
var db = provider.GetRequiredService<MarketPilotIdentityDbContext>();
try
{
    if (!await db.Database.CanConnectAsync()) { Console.Error.WriteLine("The approved LocalDB could not be reached."); return 3; }
    var identityTables = await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM sys.tables WHERE name IN ('AspNetUsers','AspNetRoles','AspNetUserRoles') AND schema_id=SCHEMA_ID('dbo')").SingleAsync();
    if (identityTables != 3) { Console.Error.WriteLine("Identity tables are not present. Review and apply the prepared local Identity migration first."); return 3; }
}
catch { Console.Error.WriteLine("Could not verify the local Identity store. No provisioning changes were made."); return 3; }

var users = provider.GetRequiredService<UserManager<MarketPilotUser>>();
var roles = provider.GetRequiredService<RoleManager<IdentityRole>>();
if ((await users.GetUsersInRoleAsync("Administrator")).Any())
{ Console.Error.WriteLine("An Administrator already exists. No account was created."); return 4; }

Console.Write("Initial administrator email: ");
var email = (Console.ReadLine() ?? string.Empty).Trim();
if (string.IsNullOrWhiteSpace(email) || email.Length > 256 || !email.Contains('@'))
{ Console.Error.WriteLine("Enter a valid email address. No account was created."); return 2; }
Console.WriteLine("Enter a strong administrator password (input hidden; minimum 14 characters, upper/lowercase, digit and symbol):");
var password = ReadHidden();
Console.WriteLine("Confirm password:");
var confirmation = ReadHidden();
if (!string.Equals(password, confirmation, StringComparison.Ordinal))
{ Console.Error.WriteLine("Passwords did not match. No account was created."); return 2; }
Console.Write("Grant this administrator private portfolio access? Type YES to grant; default is no: ");
var privateAccess = string.Equals(Console.ReadLine(), "YES", StringComparison.Ordinal);
Console.Write("Grant this administrator MarketPilot AI usage? Type YES to grant; default is no: ");
var copilotAccess = string.Equals(Console.ReadLine(), "YES", StringComparison.Ordinal);

foreach (var name in new[] { "Administrator", "Analyst", "Viewer" })
    if (!await roles.RoleExistsAsync(name))
    {
        var createdRole = await roles.CreateAsync(new IdentityRole(name));
        if (!createdRole.Succeeded) { Console.Error.WriteLine("Could not initialize required application roles. No administrator was created."); return 5; }
    }
var user = new MarketPilotUser
{
    UserName = email,
    Email = email,
    EmailConfirmed = true,
    IsEnabled = true,
    CanAccessPrivatePortfolio = privateAccess,
    CanUseCopilot = copilotAccess
};
var create = await users.CreateAsync(user, password);
if (!create.Succeeded)
{
    Console.Error.WriteLine("The administrator account could not be created. Review password-policy requirements and retry.");
    return 5;
}
var assigned = await users.AddToRoleAsync(user, "Administrator");
if (!assigned.Succeeded)
{
    await users.DeleteAsync(user);
    Console.Error.WriteLine("Administrator role assignment failed. The incomplete account was removed.");
    return 5;
}
Console.WriteLine("Initial administrator created in the approved local Identity store. Configure authenticator-based two-factor authentication before production use.");
return 0;

static string ReadHidden()
{
    var buffer = new System.Text.StringBuilder();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter) { Console.WriteLine(); return buffer.ToString(); }
        if (key.Key == ConsoleKey.Backspace && buffer.Length > 0) { buffer.Length--; continue; }
        if (!char.IsControl(key.KeyChar)) buffer.Append(key.KeyChar);
    }
}

static string? FindProjectRoot()
{
    foreach (var start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
    {
        var directory = new DirectoryInfo(start);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "MarketPilot.V2.sln")))
                return directory.FullName;
            directory = directory.Parent;
        }
    }

    return null;
}
