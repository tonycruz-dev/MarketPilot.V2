namespace MarketPilot.Api.PublicMarket;

/// <summary>
/// Public allow-listed market metadata only. This service intentionally has no broker,
/// database, account, portfolio, or historical-price dependencies. Provider data publication
/// remains disabled pending written redistribution permission.
/// </summary>
public sealed class PublicMarketOverviewService(TimeProvider clock)
{
    private static readonly (string Provider, string Symbol, string Name, string Currency)[] Instruments =
    [
        ("OANDA", "US30_USD", "US Wall Street 30", "USD"),
        ("OANDA", "SPX500_USD", "US S&P 500", "USD"),
        ("OANDA", "NAS100_USD", "US Nasdaq 100", "USD"),
        ("OANDA", "AU200_AUD", "Australia 200", "AUD"),
        ("OANDA", "EU50_EUR", "Europe 50", "EUR"),
        ("OANDA", "CN50_USD", "China 50", "USD"),
        ("OANDA", "JP225_USD", "Japan 225", "USD"),
        ("OANDA", "UK100_GBP", "UK 100", "GBP"),
        ("Alpaca", "AAVEUSD", "Aave", "USD"),
        ("Alpaca", "BCHUSD", "Bitcoin Cash", "USD"),
        ("Alpaca", "BTCUSD", "Bitcoin", "USD"),
        ("Alpaca", "DOTUSD", "Polkadot", "USD"),
        ("Alpaca", "ETHUSD", "Ethereum", "USD"),
        ("Alpaca", "LINKUSD", "Chainlink", "USD"),
        ("Alpaca", "LTCUSD", "Litecoin", "USD"),
        ("Alpaca", "SOLUSD", "Solana", "USD")
    ];

    public PublicMarketOverviewResponse GetOverview() => new(
        DataPublicationEnabled: false,
        Status: "PublicationDisabled",
        Explanation: "Public display of broker market prices is disabled until provider redistribution permissions are confirmed. No private account or historical performance data is included.",
        GeneratedAtUtc: clock.GetUtcNow(),
        Instruments.Select(item => new PublicMarketInstrument(item.Provider, item.Symbol, item.Name, item.Currency,
            LatestPrice: null, ChangePercent: null, MarketStatus: null, ObservedAtUtc: null, DataSource: null,
            Freshness: "Unavailable · publication not authorised")).ToArray());
}
