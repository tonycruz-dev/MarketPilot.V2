using Microsoft.Extensions.Configuration;

namespace MarketPilot.Api.Providers;

public sealed class OandaProviderOptions
{
    [ConfigurationKeyName("account_Id")] public string? PrimaryAccountId { get; set; }
    [ConfigurationKeyName("US30USD")] public string? Us30UsdAccountId { get; set; }
    [ConfigurationKeyName("SPX500USD")] public string? Spx500UsdAccountId { get; set; }
    [ConfigurationKeyName("NAS100USD")] public string? Nas100UsdAccountId { get; set; }
    [ConfigurationKeyName("AU200AUD")] public string? Au200AudAccountId { get; set; }
    [ConfigurationKeyName("EU50EUR")] public string? Eu50EurAccountId { get; set; }
    [ConfigurationKeyName("CN50USD")] public string? Cn50UsdAccountId { get; set; }
    [ConfigurationKeyName("JP225USD")] public string? Jp225UsdAccountId { get; set; }
    [ConfigurationKeyName("UK100GBP")] public string? Uk100GbpAccountId { get; set; }
    [ConfigurationKeyName("api_key")] public string? ApiKey { get; set; }
    [ConfigurationKeyName("url")] public string? Url { get; set; }

    public IReadOnlyList<(string Symbol, string DisplayName, string ConfigKey, string? AccountId)> IndexAccounts =>
    [
        ("US30_USD", "US Wall Street 30", "Account:US30USD", Us30UsdAccountId),
        ("SPX500_USD", "US S&P 500", "Account:SPX500USD", Spx500UsdAccountId),
        ("NAS100_USD", "US Nasdaq 100", "Account:NAS100USD", Nas100UsdAccountId),
        ("AU200_AUD", "Australia 200", "Account:AU200AUD", Au200AudAccountId),
        ("EU50_EUR", "Europe 50", "Account:EU50EUR", Eu50EurAccountId),
        ("CN50_USD", "China 50", "Account:CN50USD", Cn50UsdAccountId),
        ("JP225_USD", "Japan 225", "Account:JP225USD", Jp225UsdAccountId),
        ("UK100_GBP", "UK 100", "Account:UK100GBP", Uk100GbpAccountId)
    ];
}

public sealed class AlpacaProviderOptions
{
    [ConfigurationKeyName("API_Key")] public string? ApiKey { get; set; }
    [ConfigurationKeyName("API_Secret")] public string? ApiSecret { get; set; }
    [ConfigurationKeyName("url")] public string? Url { get; set; }
    public string AccountLabel { get; set; } = "Crypto Demo";
}

public sealed class OandaBusinessOptions
{
    public decimal OriginalDemoFundingPerAccount { get; set; } = 100_000m;
    public decimal InitialTradingAllocationPerAccount { get; set; } = 20_000m;
}

public sealed record ProviderConfigurationCheck(
    bool IsValid,
    string? BaseUrl,
    IReadOnlyList<string> MissingOrInvalidKeys,
    string? SafeError);

public static class ProviderConfigurationValidation
{
    public static ProviderConfigurationCheck CheckOanda(OandaProviderOptions options)
    {
        var issues = new List<string>();
        AddMissing(issues, "Account:account_Id", options.PrimaryAccountId);
        AddMissing(issues, "Account:api_key", options.ApiKey);
        AddMissing(issues, "Account:url", options.Url);
        foreach (var account in options.IndexAccounts)
            AddMissing(issues, account.ConfigKey, account.AccountId);

        if (!string.IsNullOrWhiteSpace(options.Url) && !IsOandaPracticeUrl(options.Url))
            issues.Add("Account:url");

        var configuredIds = options.IndexAccounts.Where(account => !string.IsNullOrWhiteSpace(account.AccountId))
            .Select(account => account.AccountId!.Trim()).ToArray();
        if (configuredIds.Distinct(StringComparer.Ordinal).Count() != configuredIds.Length)
            issues.AddRange(options.IndexAccounts.GroupBy(account => account.AccountId?.Trim(), StringComparer.Ordinal)
                .Where(group => !string.IsNullOrWhiteSpace(group.Key) && group.Count() > 1).SelectMany(group => group.Select(account => account.ConfigKey)));
        if (!string.IsNullOrWhiteSpace(options.PrimaryAccountId) && configuredIds.Contains(options.PrimaryAccountId.Trim(), StringComparer.Ordinal))
            issues.AddRange(options.IndexAccounts.Where(account => string.Equals(account.AccountId?.Trim(), options.PrimaryAccountId.Trim(), StringComparison.Ordinal)).Select(account => account.ConfigKey));

        issues = issues.Distinct(StringComparer.Ordinal).ToList();
        var validUrl = IsOandaPracticeUrl(options.Url);
        return new(issues.Count == 0, validUrl ? NormalizeUrl(options.Url!) : null, issues,
            issues.Count == 0 ? null : "Required configuration is missing, duplicated, or outside the OANDA Practice environment.");
    }

    public static ProviderConfigurationCheck CheckAlpaca(AlpacaProviderOptions options)
    {
        var issues = new List<string>();
        AddMissing(issues, "AccountCrypto:API_Key", options.ApiKey);
        AddMissing(issues, "AccountCrypto:API_Secret", options.ApiSecret);
        AddMissing(issues, "AccountCrypto:url", options.Url);
        if (!string.IsNullOrWhiteSpace(options.Url) && !IsAlpacaPaperUrl(options.Url))
            issues.Add("AccountCrypto:url");
        issues = issues.Distinct(StringComparer.Ordinal).ToList();
        var validUrl = IsAlpacaPaperUrl(options.Url);
        return new(issues.Count == 0, validUrl ? NormalizeUrl(options.Url!) : null, issues,
            issues.Count == 0 ? null : "Required configuration is missing or outside the Alpaca Paper Trading environment.");
    }

    public static bool IsOandaPracticeUrl(string? value) => IsAllowedHttpsUrl(value, "api-fxpractice.oanda.com", "/v3");
    public static bool IsAlpacaPaperUrl(string? value) => IsAllowedHttpsUrl(value, "paper-api.alpaca.markets", "");

    private static bool IsAllowedHttpsUrl(string? value, string host, string allowedPath)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(uri.Host, host, StringComparison.OrdinalIgnoreCase) || !uri.IsDefaultPort ||
            !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)) return false;
        var path = uri.AbsolutePath.TrimEnd('/');
        return string.Equals(path, allowedPath, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeUrl(string value) => value.TrimEnd('/') + "/";
    private static void AddMissing(List<string> issues, string key, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) issues.Add(key);
    }
}
