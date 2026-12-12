using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using MarketPilot.Api.Providers;

namespace MarketPilot.Api.MarketData;

public sealed class MarketDataService(
    IHttpClientFactory clients,
    IOptionsMonitor<OandaProviderOptions> oandaOptions,
    IOptionsMonitor<AlpacaProviderOptions> alpacaOptions,
    IOptionsMonitor<MarketDataOptions> settings,
    IMemoryCache cache,
    TimeProvider clock,
    ILogger<MarketDataService> logger)
{
    private static readonly (string Symbol, string AlpacaSymbol, string Name)[] Crypto =
    [
        ("AAVEUSD", "AAVE/USD", "Aave"), ("BCHUSD", "BCH/USD", "Bitcoin Cash"),
        ("BTCUSD", "BTC/USD", "Bitcoin"), ("DOTUSD", "DOT/USD", "Polkadot"),
        ("ETHUSD", "ETH/USD", "Ethereum"), ("LINKUSD", "LINK/USD", "Chainlink"),
        ("LTCUSD", "LTC/USD", "Litecoin"), ("SOLUSD", "SOL/USD", "Solana")
    ];
    private const string AlpacaMarketDataBase = "https://data.alpaca.markets/";

    public async Task<MarketOverviewResponse> GetOverviewAsync(bool refresh, CancellationToken ct)
    {
        if (!refresh && cache.TryGetValue("market:overview", out MarketOverviewResponse? cached) && cached is not null)
            return cached;

        var warnings = new List<string>();
        var oandaConfig = ProviderConfigurationValidation.CheckOanda(oandaOptions.CurrentValue);
        var alpacaConfig = ProviderConfigurationValidation.CheckAlpaca(alpacaOptions.CurrentValue);
        var oandaTask = oandaConfig.IsValid ? GetOandaOverviewAsync(oandaConfig.BaseUrl!, ct) : Task.FromResult<IReadOnlyList<MarketInstrumentSummary>>([]);
        var cryptoTask = alpacaConfig.IsValid ? GetCryptoOverviewAsync(ct) : Task.FromResult<IReadOnlyList<MarketInstrumentSummary>>([]);
        await Task.WhenAll(oandaTask, cryptoTask);
        var results = (await oandaTask).Concat(await cryptoTask).ToArray();
        if (!oandaConfig.IsValid) warnings.Add("OANDA market data is unavailable because provider configuration is incomplete or invalid.");
        if (!alpacaConfig.IsValid) warnings.Add("Alpaca market data is unavailable because provider configuration is incomplete or invalid.");
        if (results.Any(item => item.Price is null)) warnings.Add("Some market observations are unavailable; no values were substituted.");
        var response = new MarketOverviewResponse(clock.GetUtcNow(), results, warnings);
        cache.Set("market:overview", response, TimeSpan.FromSeconds(Math.Clamp(settings.CurrentValue.CacheSeconds, 10, 300)));
        return response;
    }

    public async Task<MarketInstrumentHistory?> GetHistoryAsync(string symbol, int days, string resolution, CancellationToken ct)
    {
        var normalized = NormalizeSymbol(symbol);
        if (normalized is null) return null;
        var hourly = resolution.Equals("hourly", StringComparison.OrdinalIgnoreCase);
        days = Math.Clamp(days, 1, hourly ? 7 : Math.Clamp(settings.CurrentValue.MaximumHistoryDays, 7, 365));
        var key = $"market:history:{normalized}:{days}:{(hourly ? "hourly" : "daily")}";
        if (cache.TryGetValue(key, out MarketInstrumentHistory? cached) && cached is not null) return cached;

        MarketInstrumentHistory? result;
        if (normalized.StartsWith("OANDA:", StringComparison.Ordinal))
        {
            var pair = oandaOptions.CurrentValue.IndexAccounts.FirstOrDefault(row =>
                string.Equals(row.Symbol, normalized[6..], StringComparison.OrdinalIgnoreCase));
            var config = ProviderConfigurationValidation.CheckOanda(oandaOptions.CurrentValue);
            if (pair.AccountId is null || !config.IsValid) return null;
            result = await GetOandaHistoryAsync(pair.Symbol, pair.DisplayName, config.BaseUrl!, days, hourly, ct);
        }
        else
        {
            var pair = Crypto.FirstOrDefault(item => item.Symbol.Equals(normalized, StringComparison.OrdinalIgnoreCase));
            var config = ProviderConfigurationValidation.CheckAlpaca(alpacaOptions.CurrentValue);
            if (pair.Symbol is null || !config.IsValid) return null;
            result = await GetAlpacaHistoryAsync(pair.Symbol, pair.AlpacaSymbol, pair.Name, days, hourly, ct);
        }
        if (result is not null)
            cache.Set(key, result, TimeSpan.FromSeconds(Math.Clamp(settings.CurrentValue.HistoricalCacheSeconds, 30, 1800)));
        return result;
    }

    private async Task<IReadOnlyList<MarketInstrumentSummary>> GetOandaOverviewAsync(string baseUrl, CancellationToken ct)
    {
        using var gate = new SemaphoreSlim(4, 4);
        var tasks = oandaOptions.CurrentValue.IndexAccounts.Select(async item =>
        {
            await gate.WaitAsync(ct);
            try { return await GetOandaSummaryAsync(item.Symbol, item.DisplayName, item.AccountId!, baseUrl, ct); }
            finally { gate.Release(); }
        });
        return await Task.WhenAll(tasks);
    }

    private async Task<MarketInstrumentSummary> GetOandaSummaryAsync(string symbol, string name, string accountId, string baseUrl, CancellationToken ct)
    {
        var config = oandaOptions.CurrentValue;
        var currency = symbol[(symbol.LastIndexOf('_') + 1)..];
        var now = clock.GetUtcNow();
        try
        {
            var client = clients.CreateClient("OandaPractice");
            using var priceDoc = await GetJsonAsync(client, new Uri(new Uri(baseUrl), $"accounts/{Uri.EscapeDataString(accountId)}/pricing?instruments={Uri.EscapeDataString(symbol)}"),
                request => request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey), ct);
            var price = priceDoc.RootElement.GetProperty("prices").EnumerateArray().FirstOrDefault();
            var bid = ReadDecimal(price, "bids", "price");
            var ask = ReadDecimal(price, "asks", "price");
            decimal? current = bid.HasValue && ask.HasValue ? (bid.Value + ask.Value) / 2m : bid ?? ask;
            var quoteTime = ReadTime(price, "time");
            bool? tradeable = ReadBool(price, "tradeable");
            var status = ReadString(price, "status") ?? (tradeable == true ? "Tradeable" : "Unavailable");

            using var candleDoc = await GetJsonAsync(client, new Uri(new Uri(baseUrl), $"instruments/{Uri.EscapeDataString(symbol)}/candles?granularity=D&count=32&price=M"),
                request => request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey), ct);
            var candles = ParseOandaCandles(candleDoc.RootElement).ToArray();
            var session = candles.LastOrDefault(candle => candle.TimeUtc <= now) ?? candles.LastOrDefault();
            var previous = candles.Where(candle => session is not null && candle.TimeUtc < session.TimeUtc).LastOrDefault();
            var previousClose = previous?.Close;
            decimal? change = current.HasValue && previousClose.HasValue ? current.Value - previousClose.Value : null;
            var dayPercent = Percent(change, previousClose);
            return new(symbol, name, "OANDA Practice", "Index CFD", currency, current, previousClose,
                session?.Open, session?.High, session?.Low, change, dayPercent,
                PeriodChange(candles, now, 7, current), PeriodChange(candles, now, 30, current), tradeable, status, quoteTime, now,
                quoteTime is null || tradeable == true && now - quoteTime > TimeSpan.FromMinutes(15), "OANDA v20 Practice pricing and D candles",
                "OANDA D candle session (default 17:00 America/New_York alignment; timestamps returned in UTC). This is an OANDA CFD quote, not an official cash-index value.",
                candles.Length < 8 ? "Provider returned limited daily history; longer-period change may be unavailable." : null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogWarning("OANDA market-data request failed for {Instrument} ({ExceptionType}).", symbol, ex.GetType().Name);
            return Unavailable(symbol, name, "OANDA Practice", "Index CFD", currency, "OANDA Practice quote or candle data is unavailable.");
        }
    }

    private async Task<IReadOnlyList<MarketInstrumentSummary>> GetCryptoOverviewAsync(CancellationToken ct)
    {
        var config = alpacaOptions.CurrentValue;
        var now = clock.GetUtcNow();
        var client = clients.CreateClient("AlpacaMarketData");
        try
        {
            var encoded = Uri.EscapeDataString(string.Join(',', Crypto.Select(item => item.AlpacaSymbol)));
            using var latestDoc = await GetAlpacaJsonAsync(client, $"v1beta3/crypto/us/latest/bars?symbols={encoded}", config, ct);
            var start = now.AddDays(-32).ToString("O", CultureInfo.InvariantCulture);
            using var historyDoc = await GetAlpacaJsonAsync(client, $"v1beta3/crypto/us/bars?symbols={encoded}&timeframe=1Day&start={Uri.EscapeDataString(start)}&end={Uri.EscapeDataString(now.ToString("O", CultureInfo.InvariantCulture))}&limit=1000&sort=asc", config, ct);
            var latestBars = AlpacaBars(latestDoc.RootElement).ToDictionary(pair => pair.Symbol, pair => pair.Candle, StringComparer.OrdinalIgnoreCase);
            var histories = AlpacaBars(historyDoc.RootElement).GroupBy(pair => pair.Symbol, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.Select(pair => pair.Candle).OrderBy(candle => candle.TimeUtc).ToArray(), StringComparer.OrdinalIgnoreCase);
            return Crypto.Select(item =>
            {
                latestBars.TryGetValue(item.AlpacaSymbol, out var minute);
                var candles = histories.GetValueOrDefault(item.AlpacaSymbol) ?? [];
                var current = minute?.Close;
                var today = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
                var currentDaily = candles.LastOrDefault(candle => candle.TimeUtc >= today);
                var prior = currentDaily is null ? candles.LastOrDefault() : candles.Where(candle => candle.TimeUtc < currentDaily.TimeUtc).LastOrDefault();
                var previousClose = prior?.Close;
                decimal? change = current.HasValue && previousClose.HasValue ? current.Value - previousClose.Value : null;
                return new MarketInstrumentSummary(item.Symbol, item.Name, "Alpaca Market Data", "Cryptocurrency", "USD",
                    current, previousClose, currentDaily?.Open, currentDaily?.High, currentDaily?.Low, change, Percent(change, previousClose),
                    PeriodChange(candles, now, 7, current), PeriodChange(candles, now, 30, current), true, "Open · 24/7", minute?.TimeUtc, now,
                    minute is null || now - minute.TimeUtc > TimeSpan.FromMinutes(10), "Alpaca crypto latest minute bar and daily bars",
                    "Crypto daily reference period is 00:00–24:00 UTC; latest price is the close of the latest available minute bar.",
                    candles.Length < 8 ? "Provider returned limited daily history; longer-period change may be unavailable." : null);
            }).ToArray();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogWarning("Alpaca crypto market-data request failed ({ExceptionType}).", ex.GetType().Name);
            return Crypto.Select(item => Unavailable(item.Symbol, item.Name, "Alpaca Market Data", "Cryptocurrency", "USD",
                "Alpaca market data is unavailable; verify Market Data entitlement and credentials.")).ToArray();
        }
    }

    private async Task<MarketInstrumentHistory?> GetOandaHistoryAsync(string symbol, string name, string baseUrl, int days, bool hourly, CancellationToken ct)
    {
        try
        {
            var config = oandaOptions.CurrentValue;
            var client = clients.CreateClient("OandaPractice");
            using var doc = await GetJsonAsync(client,
                new Uri(new Uri(baseUrl), $"instruments/{Uri.EscapeDataString(symbol)}/candles?granularity={(hourly ? "H1" : "D")}&count={(hourly ? days * 24 + 1 : days + 1)}&price=M"),
                request => request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey), ct);
            return new MarketInstrumentHistory($"OANDA:{symbol}", name, symbol[(symbol.LastIndexOf('_') + 1)..], "OANDA Practice",
                hourly ? "OANDA v20 Practice midpoint H1 candles" : "OANDA v20 Practice midpoint D candles", hourly ? "OANDA hourly candles; timestamps are UTC." : "D candles align at 17:00 America/New_York by default; returned timestamps are UTC.",
                clock.GetUtcNow(), hourly ? "1 hour" : "1 day", ParseOandaCandles(doc.RootElement).ToArray(), "OANDA index values are broker CFD prices, not official underlying index values.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) { logger.LogWarning("OANDA history request failed for {Instrument} ({ExceptionType}).", symbol, ex.GetType().Name); return null; }
    }

    private async Task<MarketInstrumentHistory?> GetAlpacaHistoryAsync(string symbol, string providerSymbol, string name, int days, bool hourly, CancellationToken ct)
    {
        try
        {
            var config = alpacaOptions.CurrentValue;
            var to = clock.GetUtcNow(); var from = to.AddDays(-days - 1);
            var query = $"v1beta3/crypto/us/bars?symbols={Uri.EscapeDataString(providerSymbol)}&timeframe={(hourly ? "1Hour" : "1Day")}&start={Uri.EscapeDataString(from.ToString("O", CultureInfo.InvariantCulture))}&end={Uri.EscapeDataString(to.ToString("O", CultureInfo.InvariantCulture))}&limit=1000&sort=asc";
            using var doc = await GetAlpacaJsonAsync(clients.CreateClient("AlpacaMarketData"), query, config, ct);
            var period = hourly ? TimeSpan.FromHours(1) : TimeSpan.FromDays(1);
            var candles = AlpacaBars(doc.RootElement).Where(pair => pair.Symbol.Equals(providerSymbol, StringComparison.OrdinalIgnoreCase)).Select(pair => pair.Candle with { IsComplete = pair.Candle.TimeUtc + period <= to }).OrderBy(candle => candle.TimeUtc).ToArray();
            return new MarketInstrumentHistory(symbol, name, "USD", "Alpaca Market Data", hourly ? "Alpaca US crypto hourly bars" : "Alpaca US crypto daily bars",
                hourly ? "Hourly candle timestamps are UTC; crypto trades continuously." : "Daily candles use UTC day boundaries; crypto markets trade continuously.",
                clock.GetUtcNow(), hourly ? "1 hour" : "1 day", candles,
                "Bars are market data and do not represent account performance or unrealised P/L.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) { logger.LogWarning("Alpaca history request failed for {Instrument} ({ExceptionType}).", symbol, ex.GetType().Name); return null; }
    }

    private async Task<JsonDocument> GetAlpacaJsonAsync(HttpClient client, string relative, AlpacaProviderOptions config, CancellationToken ct) =>
        await GetJsonAsync(client, new Uri(new Uri(AlpacaMarketDataBase), relative), request =>
        {
            request.Headers.TryAddWithoutValidation("APCA-API-KEY-ID", config.ApiKey);
            request.Headers.TryAddWithoutValidation("APCA-API-SECRET-KEY", config.ApiSecret);
        }, ct);

    private static async Task<JsonDocument> GetJsonAsync(HttpClient client, Uri uri, Action<HttpRequestMessage> configure, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        configure(request);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"Provider returned HTTP {(int)response.StatusCode}.");
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
    }

    private static IEnumerable<MarketCandle> ParseOandaCandles(JsonElement root)
    {
        if (!root.TryGetProperty("candles", out var rows) || rows.ValueKind != JsonValueKind.Array) yield break;
        foreach (var row in rows.EnumerateArray())
        {
            if (!TryTime(row, "time", out var time) || !row.TryGetProperty("mid", out var mid)) continue;
            var complete = !row.TryGetProperty("complete", out var completeNode) || completeNode.ValueKind != JsonValueKind.False;
            var candle = new MarketCandle(time, Decimal(mid, "o") ?? 0, Decimal(mid, "h") ?? 0,
                Decimal(mid, "l") ?? 0, Decimal(mid, "c") ?? 0, null, complete);
            if (candle.Open != 0 && candle.High != 0 && candle.Low != 0 && candle.Close != 0) yield return candle;
        }
    }

    private static IEnumerable<(string Symbol, MarketCandle Candle)> AlpacaBars(JsonElement root)
    {
        if (!root.TryGetProperty("bars", out var bars) || bars.ValueKind != JsonValueKind.Object) yield break;
        foreach (var property in bars.EnumerateObject())
        {
            var rows = property.Value.ValueKind == JsonValueKind.Array ? property.Value.EnumerateArray().ToArray() : [property.Value];
            foreach (var row in rows)
            {
                if (!TryTime(row, "t", out var time)) continue;
                var candle = new MarketCandle(time, Decimal(row, "o") ?? 0, Decimal(row, "h") ?? 0,
                    Decimal(row, "l") ?? 0, Decimal(row, "c") ?? 0, Decimal(row, "v"));
                if (candle.Open != 0 && candle.High != 0 && candle.Low != 0 && candle.Close != 0) yield return (property.Name, candle);
            }
        }
    }

    private static decimal? ReadDecimal(JsonElement element, string array, string key)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(array, out var values) || values.ValueKind != JsonValueKind.Array || values.GetArrayLength() == 0) return null;
        return Decimal(values[0], key);
    }
    private static decimal? Decimal(JsonElement element, string key)
    {
        if (!element.TryGetProperty(key, out var value)) return null;
        return value.ValueKind == JsonValueKind.Number ? value.GetDecimal()
            : value.ValueKind == JsonValueKind.String && decimal.TryParse(value.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var result) ? result : null;
    }
    private static string? ReadString(JsonElement element, string key) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static bool? ReadBool(JsonElement element, string key) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(key, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;
    private static bool TryTime(JsonElement element, string key, out DateTimeOffset time) => DateTimeOffset.TryParse(ReadString(element, key), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out time);
    private static DateTimeOffset? ReadTime(JsonElement element, string key) => TryTime(element, key, out var time) ? time : null;
    private static decimal? Percent(decimal? change, decimal? prior) => change.HasValue && prior.HasValue && prior.Value != 0 ? change.Value / prior.Value * 100m : null;
    private static decimal? PeriodChange(IReadOnlyList<MarketCandle> candles, DateTimeOffset latest, int days, decimal? currentPrice)
    {
        if (candles.Count < 2 || !currentPrice.HasValue) return null;
        var target = latest.AddDays(-days);
        var reference = candles.Where(candle => candle.TimeUtc <= target).LastOrDefault();
        return reference is null || reference.Close == 0 ? null : (currentPrice.Value - reference.Close) / reference.Close * 100m;
    }
    private static string? NormalizeSymbol(string symbol)
    {
        var trimmed = symbol.Trim();
        if (trimmed.StartsWith("OANDA:", StringComparison.OrdinalIgnoreCase))
            return "OANDA:" + trimmed[6..].ToUpperInvariant();
        return Crypto.Any(item => item.Symbol.Equals(trimmed, StringComparison.OrdinalIgnoreCase)) ? trimmed.ToUpperInvariant() : null;
    }
    private static MarketInstrumentSummary Unavailable(string symbol, string name, string provider, string type, string currency, string limitation) =>
        new(symbol, name, provider, type, currency, null, null, null, null, null, null, null, null, null, null,
            "Unavailable", null, DateTimeOffset.UtcNow, true, provider, "Provider session definition unavailable.", limitation);
}
