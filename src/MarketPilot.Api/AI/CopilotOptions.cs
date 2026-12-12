using System.Text.Json;

namespace MarketPilot.Api.AI;

public sealed class CopilotOptions
{
    public bool Enabled { get; set; } = true;
    public string PreferredModel { get; set; } = "gpt-6-luna";
    public int RequestTimeoutSeconds { get; set; } = 60;
    public int MaxConcurrentRequests { get; set; } = 2;
    public int MaxRequestsPerMinute { get; set; } = 20;
    public int MaxMessageCharacters { get; set; } = 4000;
    public int MaxActiveConversations { get; set; } = 20;
    public bool AllowOfficialPublicResearch { get; set; } = true;
    public bool AllowMarketDataDisclosure { get; set; }
    public bool MarketDataDisclosureApprovalConfirmed { get; set; }
    public bool AllowPortfolioDataDisclosure { get; set; }
    // Double opt-in: enabling a feature flag alone cannot disclose private portfolio observations.
    public bool PortfolioDisclosureApprovalConfirmed { get; set; }
}

public static class OfficialResearchDisclosurePolicy
{
    public static bool IsEnabled(CopilotOptions options) => options.AllowOfficialPublicResearch;
}

public static class MarketDataDisclosurePolicy
{
    public static bool IsEnabled(CopilotOptions options) =>
        options.AllowMarketDataDisclosure && options.MarketDataDisclosureApprovalConfirmed;
}

public static class PortfolioDisclosurePolicy
{
    public static bool IsEnabled(CopilotOptions options, bool administratorAuthorized = false) =>
        administratorAuthorized && options.AllowPortfolioDataDisclosure && options.PortfolioDisclosureApprovalConfirmed;
}

public static class CopilotConversationIdentity
{
    public static string CreateKey(string userKey, string conversationId, bool portfolioAuthorized) =>
        $"{userKey.Length}:{userKey}:{(portfolioAuthorized ? 'O' : 'V')}:{conversationId.Length}:{conversationId}";
}

public static class PortfolioToolRequestValidator
{
    public static string AccountLabel(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 40 || value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or ' ')))
            throw new ArgumentException("Account label is invalid.");
        return value.Trim();
    }

    public static string OandaMetric(string? value) => value?.Trim() switch
    {
        "nav" or "balance" or "unrealizedPl" or "realizedPlLifetime" or "marginUsed" or "marginAvailable" or "financingLifetime" or "marginUtilizationPercent" => value.Trim(),
        _ => throw new ArgumentException("Metric is not in the OANDA comparison allowlist.")
    };

    public static string HistoryProvider(string? value) => value?.Trim().ToUpperInvariant() switch
    {
        "OANDA" => "OANDA", "ALPACA" => "ALPACA",
        _ => throw new ArgumentException("Provider must be OANDA or ALPACA.")
    };

    public static int HistoryDays(int days) => days is >= 1 and <= 90
        ? days : throw new ArgumentOutOfRangeException(nameof(days), "Portfolio history is limited to 90 days.");

    public static string HistoryMetric(string provider, string? value) => (provider, value?.Trim()) switch
    {
        ("OANDA", "nav") => "nav", ("ALPACA", "equity") => "equity",
        _ => throw new ArgumentException("History supports only OANDA NAV or Alpaca account equity.")
    };
}

public sealed record CopilotModelSummary(string Id, string Name, bool IsPreferred, string? Billing);
public sealed record CopilotStatusResponse(
    string Provider, string Status, bool Enabled, bool AuthenticationConfigured, string? AuthenticationMethod,
    string PreferredModel, bool PreferredModelAvailable, IReadOnlyList<CopilotModelSummary> Models,
    bool PrivatePortfolioAccessEnabled, bool MarketDataToolsEnabled, IReadOnlyList<string> AvailableTools,
    bool PortfolioDataToolsEnabled,
    string? UsageNotice, string? SafeMessage);
public sealed record CopilotChatRequest(string? ConversationId, string Message, string? ModelId);
public sealed record CopilotStreamEvent(string Type, string? Content = null, string? ConversationId = null, string? ModelId = null, string? Message = null, IReadOnlyList<MarketPilot.Api.Research.ResearchCitation>? Sources = null, long? InputTokens = null, long? OutputTokens = null)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);
}
public sealed record MarketSymbolToolRequest(string Symbol);
public sealed record MarketCompareToolRequest(IReadOnlyList<string> Symbols);
public sealed record MarketHistoryToolRequest(string Symbol, int Days = 30);
public sealed record PortfolioAccountToolRequest(string AccountLabel);
public sealed record PortfolioComparisonToolRequest(string Metric);
public sealed record PortfolioHistoryToolRequest(string Provider, string Metric, int Days = 7);
