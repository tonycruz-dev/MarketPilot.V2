using System.Globalization;
using System.Text;
using MarketPilot.Api.Security;
using Microsoft.AspNetCore.Mvc;

namespace MarketPilot.Api.History;

public static class HistoryEndpoints
{
    private static readonly HashSet<string> Aggregations = new(StringComparer.OrdinalIgnoreCase)
        { "auto", "hourly", "daily", "weekly", "monthly", "yearly", "raw" };

    public static IEndpointRouteBuilder MapHistoryEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.NewVersionedApi("MarketPilot API").MapGroup("/api/v{version:apiVersion}/history")
            .HasApiVersion(2.0)
            .WithTags("Historical data")
            .RequireAuthorization("PrivatePortfolio");

        MapProvider(group, "indices");
        MapProvider(group, "crypto");
        return endpoints;
    }

    private static void MapProvider(RouteGroupBuilder group, string provider)
    {
        var providerGroup = group.MapGroup($"/{provider}");
        providerGroup.MapGet("/instruments", async (HistoryQueryService service, CancellationToken ct) =>
            Results.Ok((await service.GetSummaryAsync(provider, ct)).Instruments))
            .WithName($"Get{provider}HistoryInstruments")
            .WithSummary($"Lists instruments with recorded {provider} history.")
            .Produces<IReadOnlyList<HistoryInstrument>>();

        providerGroup.MapGet("/summary", async (HistoryQueryService service, CancellationToken ct) =>
            Results.Ok(await service.GetSummaryAsync(provider, ct)))
            .WithName($"Get{provider}HistorySummary")
            .WithSummary($"Returns historical coverage and metric definitions for {provider}.")
            .Produces<HistorySummary>();

        providerGroup.MapGet("/series", async (
            HttpRequest request,
            HistoryQueryService service,
            CancellationToken ct) =>
        {
            var validation = Validate(request);
            if (validation.Error is not null) return validation.Error;

            HistorySeriesResponse response;
            try
            {
                response = await service.GetSeriesAsync(provider, validation.Symbols!, validation.Start, validation.End,
                    validation.Aggregation!, validation.Limit, ct);
            }
            catch (HistoryRequestException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { [ex.Field] = [ex.Message] }, title: "Invalid historical data request.");
            }

            request.HttpContext.Response.Headers["Server-Timing"] = $"sql;dur={response.SqlQueryMilliseconds.ToString("0.0", CultureInfo.InvariantCulture)}";
            if (request.Query.TryGetValue("format", out var format) && string.Equals(format.ToString(), "csv", StringComparison.OrdinalIgnoreCase))
                return Results.File(ToCsv(response), "text/csv; charset=utf-8", $"marketpilot-{provider}-history.csv");
            return Results.Ok(response);
        })
        .WithName($"Get{provider}HistorySeries")
        .WithSummary($"Returns bounded, server-filtered and server-aggregated {provider} history.")
        .Produces<HistorySeriesResponse>()
        .ProducesValidationProblem();
    }

    private static RequestValidation Validate(HttpRequest request)
    {
        DateOnly? start = null;
        DateOnly? end = null;
        if (request.Query.TryGetValue("start", out var startText))
        {
            if (!DateOnly.TryParseExact(startText.ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                return RequestValidation.Invalid("start", "Use an ISO date in yyyy-MM-dd format.");
            start = parsed;
        }
        if (request.Query.TryGetValue("end", out var endText))
        {
            if (!DateOnly.TryParseExact(endText.ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                return RequestValidation.Invalid("end", "Use an ISO date in yyyy-MM-dd format.");
            end = parsed;
        }
        if (start is { } from && end is { } to && from > to)
            return RequestValidation.Invalid("start", "The start date must be on or before the end date.");

        var aggregation = request.Query.TryGetValue("aggregation", out var aggregationText) ? aggregationText.ToString().ToLowerInvariant() : "daily";
        if (!Aggregations.Contains(aggregation))
            return RequestValidation.Invalid("aggregation", "Choose auto, hourly, daily, weekly, monthly, yearly, or raw.");

        var limit = HistoryQueryService.MaximumPoints;
        if (request.Query.TryGetValue("limit", out var limitText) &&
            (!int.TryParse(limitText.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out limit) || limit is < 1 or > HistoryQueryService.MaximumPoints))
            return RequestValidation.Invalid("limit", $"Limit must be between 1 and {HistoryQueryService.MaximumPoints:N0} points.");

        var symbols = request.Query.TryGetValue("symbols", out var symbolText)
            ? symbolText.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : [];
        if (symbols.Length > 12 || symbols.Any(symbol => symbol.Length is < 2 or > 24 || symbol.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '_')))
            return RequestValidation.Invalid("symbols", "Select up to 12 valid instrument symbols.");

        if (request.Query.TryGetValue("format", out var format) && format.ToString() is not ("csv" or "json"))
            return RequestValidation.Invalid("format", "Choose csv or json.");

        return new(start, end, aggregation, limit, symbols, null);
    }

    private static byte[] ToCsv(HistorySeriesResponse response)
    {
        var builder = new StringBuilder("Provider,Symbol,Display name,Timestamp (timezone unknown),Stored value,Source rows in bucket,Currency status\r\n");
        foreach (var series in response.Series)
            foreach (var point in series.Points)
                builder.Append(Csv(response.Provider)).Append(',').Append(Csv(series.Symbol)).Append(',').Append(Csv(series.DisplayName)).Append(',')
                    .Append(point.Timestamp.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff", CultureInfo.InvariantCulture)).Append(',')
                    .Append(point.Value.ToString(CultureInfo.InvariantCulture)).Append(',').Append(point.SourceRowsInBucket).Append(",UNVERIFIED\r\n");
        return Encoding.UTF8.GetBytes(builder.ToString());
    }

    private static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";

    private sealed record RequestValidation(DateOnly? Start, DateOnly? End, string? Aggregation, int Limit, string[]? Symbols, IResult? Error)
    {
        public static RequestValidation Invalid(string field, string message) => new(null, null, null, 0, null,
            Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] }, title: "Invalid historical data request."));
    }
}
