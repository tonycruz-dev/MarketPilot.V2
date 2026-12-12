using MarketPilot.Core.Financial;

namespace MarketPilot.UnitTests;

public sealed class FoundationTests
{
    [Fact]
    public void IsoCurrencyCodesKeepReportingCurrenciesDistinct()
    {
        var oandaCurrency = CurrencyCode.Parse("GBP");
        var alpacaCurrency = CurrencyCode.Parse("USD");

        Assert.NotEqual(oandaCurrency, alpacaCurrency);
        Assert.Equal("GBP", oandaCurrency.Value);
        Assert.Equal("USD", alpacaCurrency.Value);
    }

    [Fact]
    public void UnavailableMetricHasNoInventedNumericValue()
    {
        var metric = FinancialMetric.Unavailable(
            FinancialMetricKind.NetAssetValue,
            CurrencyCode.Parse("GBP"),
            "Not stored by source.");

        Assert.Null(metric.Value);
        Assert.Null(metric.ObservedAt);
        Assert.Equal(MetricAvailability.Unavailable, metric.Availability);
    }

    [Theory]
    [InlineData("gbp")]
    [InlineData("US")]
    [InlineData("USDD")]
    public void CurrencyCodesRejectInvalidValues(string value)
    {
        Assert.Throws<ArgumentException>(() => CurrencyCode.Parse(value));
    }
}
