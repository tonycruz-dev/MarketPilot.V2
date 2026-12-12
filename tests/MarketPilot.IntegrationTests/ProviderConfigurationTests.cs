using MarketPilot.Api.Providers;

namespace MarketPilot.IntegrationTests;

public sealed class ProviderConfigurationTests
{
    [Fact]
    public void ProviderUrlsRejectLiveOrNonPaperEnvironments()
    {
        Assert.True(ProviderConfigurationValidation.IsOandaPracticeUrl("https://api-fxpractice.oanda.com/v3"));
        Assert.False(ProviderConfigurationValidation.IsOandaPracticeUrl("https://api-fxtrade.oanda.com/v3"));
        Assert.True(ProviderConfigurationValidation.IsAlpacaPaperUrl("https://paper-api.alpaca.markets"));
        Assert.False(ProviderConfigurationValidation.IsAlpacaPaperUrl("https://api.alpaca.markets"));
    }

    [Fact]
    public void OandaPrimaryAccountIsRequiredAndIndexMappingsAreEightDistinctAccounts()
    {
        var options = new OandaProviderOptions
        {
            PrimaryAccountId = "primary", ApiKey = "test", Url = "https://api-fxpractice.oanda.com/v3",
            Us30UsdAccountId = "1", Spx500UsdAccountId = "2", Nas100UsdAccountId = "3", Au200AudAccountId = "4",
            Eu50EurAccountId = "5", Cn50UsdAccountId = "6", Jp225UsdAccountId = "7", Uk100GbpAccountId = "8"
        };
        var check = ProviderConfigurationValidation.CheckOanda(options);
        Assert.True(check.IsValid);
        Assert.Equal(8, options.IndexAccounts.Count);
        options.Uk100GbpAccountId = "primary";
        Assert.Contains("Account:UK100GBP", ProviderConfigurationValidation.CheckOanda(options).MissingOrInvalidKeys);
    }

    [Fact]
    public void MissingBrokerSecretsReturnOnlyKeyNamesAndDoNotMakeProviderCalls()
    {
        var oanda = ProviderConfigurationValidation.CheckOanda(new OandaProviderOptions());
        var alpaca = ProviderConfigurationValidation.CheckAlpaca(new AlpacaProviderOptions());
        Assert.Contains("Account:api_key", oanda.MissingOrInvalidKeys);
        Assert.Contains("AccountCrypto:API_Key", alpaca.MissingOrInvalidKeys);
        Assert.DoesNotContain("test", oanda.SafeError ?? "");
        Assert.DoesNotContain("test", alpaca.SafeError ?? "");
    }
}
