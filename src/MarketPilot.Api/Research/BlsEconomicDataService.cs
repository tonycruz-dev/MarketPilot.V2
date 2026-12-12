using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace MarketPilot.Api.Research;

public sealed record BlsEconomicObservation(string SeriesId, string SeriesName, string Measure, string Units,
    string ObservationPeriod, decimal Value, decimal? YearOverYearPercent, DateTimeOffset RetrievedAtUtc,
    string Publisher, string SourceUrl, string Limitation);

public sealed class BlsEconomicDataService(IHttpClientFactory clients, IMemoryCache cache, TimeProvider clock,
    ILogger<BlsEconomicDataService> logger)
{
    private const string SeriesId = "CUUR0000SA0";
    private const string Url = "https://www.bls.gov/cpi/data.htm";

    public async Task<BlsEconomicObservation?> GetLatestCpiAsync(CancellationToken ct)
    {
        if (cache.TryGetValue("research:bls:cpi", out BlsEconomicObservation? cached)) return cached;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.bls.gov/publicAPI/v1/timeseries/data/{SeriesId}");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            using var response = await clients.CreateClient("BlsPublicData").SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            if (!doc.RootElement.TryGetProperty("status", out var status) || status.GetString() != "REQUEST_SUCCEEDED" ||
                !doc.RootElement.TryGetProperty("Results", out var results) || !results.TryGetProperty("series", out var series) || series.GetArrayLength() == 0)
                return null;
            var points = series[0].GetProperty("data").EnumerateArray().Select(ParsePoint).Where(point => point is not null).Select(point => point!.Value)
                .OrderByDescending(point => point.Year).ThenByDescending(point => point.Month).ToArray();
            if (points.Length == 0) return null;
            var latest = points[0];
            var yearAgo = points.FirstOrDefault(point => point.Year == latest.Year - 1 && point.Month == latest.Month);
            decimal? yoy = yearAgo.Value == 0 ? null : (latest.Value - yearAgo.Value) / yearAgo.Value * 100m;
            var result = new BlsEconomicObservation(SeriesId, "Consumer Price Index for All Urban Consumers (CPI-U), all items",
                "U.S. city average; not seasonally adjusted", "Index (1982–84=100)",
                $"{CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(latest.Month)} {latest.Year}", latest.Value, yoy,
                clock.GetUtcNow(), "U.S. Bureau of Labor Statistics", Url,
                "This is a monthly economic time-series observation, not a release timestamp or an economic announcement calendar. Latest month may be preliminary/revised according to BLS source metadata.");
            cache.Set("research:bls:cpi", result, TimeSpan.FromHours(12));
            return result;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogWarning("BLS public CPI series could not be retrieved ({ExceptionType}).", ex.GetType().Name);
            return null;
        }
    }

    private static (int Year, int Month, decimal Value)? ParsePoint(JsonElement row)
    {
        if (!int.TryParse(row.GetProperty("year").GetString(), out var year) ||
            !int.TryParse(row.GetProperty("period").GetString()?.TrimStart('M'), out var month) || month is < 1 or > 12 ||
            !decimal.TryParse(row.GetProperty("value").GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var value)) return null;
        return (year, month, value);
    }
}
