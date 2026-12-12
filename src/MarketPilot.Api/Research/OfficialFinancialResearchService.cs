using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Caching.Memory;

namespace MarketPilot.Api.Research;

/// <summary>Read-only reader for a fixed list of official public publisher feeds and calendars.</summary>
public sealed class OfficialFinancialResearchService(
    IHttpClientFactory clients,
    IMemoryCache cache,
    TimeProvider clock,
    ILogger<OfficialFinancialResearchService> logger)
{
    private const int MaximumDocumentBytes = 1_500_000;
    private const int MaximumNewsPerFeed = 40;
    private static readonly TimeSpan NewsCacheTime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan CalendarCacheTime = TimeSpan.FromHours(4);
    private static readonly TimeSpan FailureCacheTime = TimeSpan.FromMinutes(2);
    private static readonly string[] AllowedHosts =
    [
        "www.federalreserve.gov", "www.bankofengland.co.uk", "www.ecb.europa.eu",
        "www.boj.or.jp", "www.ons.gov.uk"
    ];
    private static readonly NewsFeed[] NewsFeeds =
    [
        new("fed-monetary", "Federal Reserve Board", "https://www.federalreserve.gov/feeds/press_monetary.xml"),
        new("boe-news", "Bank of England", "https://www.bankofengland.co.uk/rss/news"),
        new("ecb-press", "European Central Bank", "https://www.ecb.europa.eu/rss/press.html"),
        new("boj-whats-new", "Bank of Japan", "https://www.boj.or.jp/en/rss/whatsnew.xml"),
        new("ons-releases", "Office for National Statistics", "https://www.ons.gov.uk/releasecalendar?rss")
    ];
    private static readonly CalendarSource[] CalendarSources =
    [
        new("fomc-calendar", "Federal Reserve Board", "https://www.federalreserve.gov/monetarypolicy/fomccalendars.htm", "America/New_York"),
        new("boe-mpc-calendar", "Bank of England", "https://www.bankofengland.co.uk/monetary-policy/upcoming-mpc-dates", "Europe/London"),
        new("ecb-calendar", "European Central Bank", "https://www.ecb.europa.eu/press/calendars/mgcgc/html/index.en.html", "Europe/Berlin")
    ];
    private readonly ConcurrentDictionary<string, SemaphoreSlim> cacheGates = new(StringComparer.Ordinal);

    public async Task<OfficialNewsResponse> GetNewsAsync(string? query, int limit, CancellationToken ct)
    {
        if (query?.Length > 120) throw new ArgumentOutOfRangeException(nameof(query), "Search text is limited to 120 characters.");
        if (limit is < 1 or > 20) throw new ArgumentOutOfRangeException(nameof(limit), "Result limit must be from 1 to 20.");
        var normalizedQuery = string.IsNullOrWhiteSpace(query) ? null : query.Trim();
        var sources = await Task.WhenAll(NewsFeeds.Select(feed => ReadNewsFeedAsync(feed, ct)));
        IEnumerable<FinancialNewsItem> all = sources.SelectMany(source => source.Items)
            .GroupBy(item => CanonicalUrl(item.SourceUrl), StringComparer.OrdinalIgnoreCase)
            .Select(group => group.OrderByDescending(item => item.PublishedAtUtc).First())
            .OrderByDescending(item => item.PublishedAtUtc ?? DateTimeOffset.MinValue);

        if (normalizedQuery is not null)
        {
            var terms = Regex.Matches(normalizedQuery, "[\\p{L}\\p{N}]{2,}").Select(match => match.Value).ToArray();
            if (terms.Length > 0)
                all = all.Where(item => terms.Any(term => (item.Headline + " " + item.FactualSummary + " " + item.Publisher)
                    .Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        var selected = all.Take(limit).ToArray();
        var limitations = new List<string>
        {
            "This is a bounded search over official publisher RSS feeds, not general web search or a comprehensive financial-news service.",
            "Feed summaries are publisher supplied and treated as untrusted factual material; publication time is not the time of an event."
        };
        if (sources.All(source => source.Items.Count == 0)) limitations.Add("No official publisher feed returned usable items; current news is unavailable.");
        return new(clock.GetUtcNow(), normalizedQuery, selected, sources.Select(source => source.Status).ToArray(), limitations);
    }

    public async Task<EconomicCalendarResponse> GetUpcomingEventsAsync(int days, CancellationToken ct)
    {
        if (days is < 1 or > 31) throw new ArgumentOutOfRangeException(nameof(days), "Calendar look-ahead must be from 1 to 31 days.");
        var todayUtc = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var calendarTasks = CalendarSources.Select(source => ReadCalendarAsync(source, todayUtc, ct)).ToArray();
        var onsTask = ReadOnsUpcomingAsync(days, ct);
        await Task.WhenAll(calendarTasks.Append(onsTask));
        var calendarResults = calendarTasks.Select(task => task.Result).ToArray();
        var ons = await onsTask;
        var events = calendarResults.SelectMany(result => result.Events).Concat(ons.Events)
            .Where(item => item.EventDate >= todayUtc.AddDays(-2) && item.EventDate <= todayUtc.AddDays(days))
            .GroupBy(item => item.EventId, StringComparer.OrdinalIgnoreCase).Select(group => group.First())
            .OrderBy(item => item.EventDate).ThenBy(item => item.Publisher, StringComparer.Ordinal).ToArray();
        var statuses = calendarResults.Select(result => result.Status).Append(ons.Status).ToArray();
        var limitations = new List<string>
        {
            "Calendars are fetched on demand from fixed official sources. Dates without a published event time are shown as date only in the publisher's timezone.",
            "No forecasts, consensus estimates, or economic outcomes are inferred. Central-bank dates retain the publisher's tentative/confirmed status."
        };
        if (events.Length == 0) limitations.Add("No matching event dates were returned for this window; this does not mean the global calendar is empty.");
        return new(clock.GetUtcNow(), days, events, statuses, limitations);
    }

    public async Task<ResearchBriefingResponse> GetResearchBriefingAsync(CancellationToken ct)
    {
        var newsTask = GetNewsAsync(null, 10, ct);
        var eventsTask = GetUpcomingEventsAsync(7, ct);
        await Task.WhenAll(newsTask, eventsTask);
        var news = await newsTask;
        var events = await eventsTask;
        return new(clock.GetUtcNow(), "Official public news and calendar sources only; no provider prices or portfolio information are included.",
            news.Items, events.Events.Where(item => item.Status == "Upcoming").ToArray(),
            news.Sources.Concat(events.Sources).GroupBy(source => source.SourceUrl, StringComparer.OrdinalIgnoreCase).Select(group => group.First()).ToArray(),
            news.Limitations.Concat(events.Limitations).Distinct().ToArray());
    }

    public static bool IsApprovedSourceUrl(string? value)
    {
        return Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && AllowedHosts.Contains(uri.IdnHost, StringComparer.OrdinalIgnoreCase);
    }

    private async Task<NewsFeedResult> ReadNewsFeedAsync(NewsFeed feed, CancellationToken ct) =>
        await GetCachedAsync("research:feed:" + feed.Id, NewsCacheTime,
            () => ReadNewsFeedUncachedAsync(feed, ct), ct,
            () => new NewsFeedResult([], new(feed.Publisher, "Unavailable", feed.Url, 0, "The official feed could not be read.")));

    private async Task<NewsFeedResult> ReadNewsFeedUncachedAsync(NewsFeed feed, CancellationToken ct)
    {
        var document = await FetchTextAsync(feed.Url, ct);
        if (document is null) return new([], new(feed.Publisher, "Unavailable", feed.Url, 0, "The official feed returned no usable response."));
        try
        {
            using var reader = XmlReader.Create(new StringReader(document.TrimStart('\uFEFF')), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaximumDocumentBytes
            });
            var xml = XDocument.Load(reader, LoadOptions.None);
            var items = xml.Descendants().Where(element => element.Name.LocalName is "item" or "entry")
                .Take(MaximumNewsPerFeed).Select(element => ParseNewsItem(element, feed))
                .Where(item => item is not null).Select(item => item!).ToArray();
            return new(items, new(feed.Publisher, "Available", feed.Url, items.Length, null));
        }
        catch (Exception ex) when (ex is XmlException or InvalidOperationException or ArgumentException)
        {
            logger.LogWarning("Official research feed {SourceId} could not be parsed ({ExceptionType}).", feed.Id, ex.GetType().Name);
            return new([], new(feed.Publisher, "Unavailable", feed.Url, 0, "The official feed format was unavailable or invalid."));
        }
    }

    private async Task<CalendarLoad> ReadCalendarAsync(CalendarSource source, DateOnly today, CancellationToken ct) =>
        await GetCachedAsync("research:calendar:" + source.Id, CalendarCacheTime,
            async () =>
            {
                var html = await FetchTextAsync(source.Url, ct);
                if (html is null) return new CalendarLoad([], new(source.Publisher, "Unavailable", source.Url, 0, "The official calendar could not be read."));
                try
                {
                    var events = source.Id switch
                    {
                        "fomc-calendar" => ParseFomcCalendar(html, today),
                        "boe-mpc-calendar" => ParseBoECalendar(html, today),
                        "ecb-calendar" => ParseEcbCalendar(html, today),
                        _ => []
                    };
                    return new CalendarLoad(events, new(source.Publisher, "Available", source.Url, events.Length, null));
                }
                catch (Exception ex) when (ex is ArgumentException or FormatException or RegexMatchTimeoutException)
                {
                    logger.LogWarning("Official economic calendar {SourceId} could not be parsed ({ExceptionType}).", source.Id, ex.GetType().Name);
                    return new CalendarLoad([], new(source.Publisher, "Unavailable", source.Url, 0, "The official calendar format changed or could not be parsed."));
                }
            }, ct,
            () => new CalendarLoad([], new(source.Publisher, "Unavailable", source.Url, 0, "The official calendar could not be read.")));

    private async Task<CalendarLoad> ReadOnsUpcomingAsync(int days, CancellationToken ct)
    {
        const string url = "https://www.ons.gov.uk/releasecalendar?highlight=true&limit=10&page=1&release-type=type-upcoming&rss=&sort=date-newest";
        return await GetCachedAsync("research:calendar:ons-upcoming", CalendarCacheTime,
            async () =>
            {
                var document = await FetchTextAsync(url, ct);
                if (document is null) return new CalendarLoad([], new("Office for National Statistics", "Unavailable", url, 0, "The official release calendar could not be read."));
                try
                {
                    using var reader = XmlReader.Create(new StringReader(document.TrimStart('\uFEFF')), new XmlReaderSettings
                    {
                        DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaximumDocumentBytes
                    });
                    var xml = XDocument.Load(reader, LoadOptions.None);
                    var events = xml.Descendants().Where(element => element.Name.LocalName == "item")
                        .Take(20).Select(element => ParseOnsEvent(element)).Where(item => item is not null).Select(item => item!)
                        .Where(item => item.EventDate <= DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(days)).ToArray();
                    return new CalendarLoad(events, new("Office for National Statistics", "Available", url, events.Length, null));
                }
                catch (Exception ex) when (ex is XmlException or InvalidOperationException or ArgumentException)
                {
                    logger.LogWarning("ONS upcoming-release feed could not be parsed ({ExceptionType}).", ex.GetType().Name);
                    return new CalendarLoad([], new("Office for National Statistics", "Unavailable", url, 0, "The official release-calendar format was unavailable or invalid."));
                }
            }, ct,
            () => new CalendarLoad([], new("Office for National Statistics", "Unavailable", url, 0, "The official release calendar could not be read.")));
    }

    private async Task<string?> FetchTextAsync(string url, CancellationToken ct)
    {
        if (!IsApprovedSourceUrl(url)) return null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var response = await clients.CreateClient("OfficialFinancialResearch").GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode || (response.Content.Headers.ContentLength is > MaximumDocumentBytes)) return null;
            var finalUrl = response.RequestMessage?.RequestUri?.AbsoluteUri;
            if (!IsApprovedSourceUrl(finalUrl)) return null;
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var bytes = new MemoryStream();
            var buffer = new byte[8192];
            while (true)
            {
                var count = await stream.ReadAsync(buffer, timeout.Token);
                if (count == 0) break;
                if (bytes.Length + count > MaximumDocumentBytes) return null;
                await bytes.WriteAsync(buffer.AsMemory(0, count), timeout.Token);
            }
            return Encoding.UTF8.GetString(bytes.ToArray());
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogDebug("Approved official research source could not be reached ({ExceptionType}).", ex.GetType().Name);
            return null;
        }
    }

    private async Task<T> GetCachedAsync<T>(string key, TimeSpan lifetime, Func<Task<T>> fetch, CancellationToken ct, Func<T> failure)
    {
        if (cache.TryGetValue(key, out T? value) && value is not null) return value;
        var gate = cacheGates.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            if (cache.TryGetValue(key, out value) && value is not null) return value;
            try
            {
                value = await fetch();
                var unavailable = value switch
                {
                    NewsFeedResult news => news.Status.Status == "Unavailable",
                    CalendarLoad calendar => calendar.Status.Status == "Unavailable",
                    _ => false
                };
                cache.Set(key, value, unavailable ? FailureCacheTime : lifetime);
                return value;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                logger.LogWarning("Official research source fetch failed ({ExceptionType}).", ex.GetType().Name);
                value = failure();
                cache.Set(key, value, FailureCacheTime);
                return value;
            }
        }
        finally { gate.Release(); }
    }

    private static FinancialNewsItem? ParseNewsItem(XElement item, NewsFeed feed)
    {
        var title = CleanText(FirstValue(item, "title"), 240);
        var url = FirstValue(item, "link");
        if (string.IsNullOrWhiteSpace(title) || !IsApprovedSourceUrl(url)) return null;
        var summary = CleanText(FirstValue(item, "description", "summary", "content"), 1200);
        var date = ParseDate(FirstValue(item, "pubDate", "published", "updated", "date"));
        return new(title, feed.Publisher, CanonicalUrl(url!), date, null, RelatedInstruments(title + " " + summary), summary, feed.Id);
    }

    private EconomicCalendarEvent? ParseOnsEvent(XElement item)
    {
        var title = CleanText(FirstValue(item, "title"), 240);
        var url = FirstValue(item, "link");
        var scheduledAtUtc = ParseDate(FirstValue(item, "pubDate", "published", "updated"));
        if (string.IsNullOrWhiteSpace(title) || !IsApprovedSourceUrl(url) || scheduledAtUtc is null) return null;
        var localSchedule = TimeZoneInfo.ConvertTime(scheduledAtUtc.Value, TimeZoneInfo.FindSystemTimeZoneById("GMT Standard Time"));
        var date = DateOnly.FromDateTime(localSchedule.DateTime);
        var canonicalUrl = CanonicalUrl(url!);
        var stableId = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalUrl)))[..12];
        var categories = string.Join(", ", EventCategories(title));
        return BuildEvent("ons-" + stableId, title, "Office for National Statistics", canonicalUrl, date, null,
            scheduledAtUtc, "Europe/London", "Scheduled", categories);
    }

    private EconomicCalendarEvent[] ParseFomcCalendar(string html, DateOnly today)
    {
        var text = ToPlainText(html);
        var events = new List<EconomicCalendarEvent>();
        for (var year = today.Year; year <= today.Year + 2; year++)
        {
            var section = Regex.Match(text, $@"{year}\s+FOMC Meetings(?<body>[\s\S]*?)(?=20\d{{2}}\s+FOMC Meetings|Note:|$)", RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100));
            if (!section.Success) continue;
            foreach (Match meeting in Regex.Matches(section.Groups["body"].Value,
                @"(?<month>January|February|March|April|May|June|July|August|September|October|November|December)\s+(?<start>\d{1,2})\s*[-–]\s*(?<end>\d{1,2})\*?",
                RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100)))
            {
                if (!int.TryParse(meeting.Groups["start"].Value, out var startDay) || !int.TryParse(meeting.Groups["end"].Value, out var endDay)) continue;
                var month = DateTime.ParseExact(meeting.Groups["month"].Value, "MMMM", CultureInfo.InvariantCulture).Month;
                var start = new DateOnly(year, month, startDay); var end = new DateOnly(year, month, endDay);
                events.Add(BuildEvent($"fomc-{year}-{month:D2}-{startDay:D2}", "Federal Open Market Committee meeting", "Federal Reserve Board",
                    CalendarSources[0].Url, start, end, null, "America/New_York", "Tentative", "Monetary policy, interest rates"));
            }
        }
        return events.ToArray();
    }

    private EconomicCalendarEvent[] ParseBoECalendar(string html, DateOnly today)
    {
        var text = ToPlainText(html);
        var events = new List<EconomicCalendarEvent>();
        for (var year = today.Year; year <= today.Year + 2; year++)
        {
            var section = Regex.Match(text, $@"{year}\s+confirmed dates(?<body>[\s\S]*?)(?=20\d{{2}}\s+confirmed dates|Current Bank Rate|$)", RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100));
            if (!section.Success) continue;
            foreach (Match date in Regex.Matches(section.Groups["body"].Value,
                @"(?:Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sunday)\s+(?<day>\d{1,2})\s+(?<month>January|February|March|April|May|June|July|August|September|October|November|December)",
                RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100)))
            {
                if (!int.TryParse(date.Groups["day"].Value, out var day)) continue;
                var month = DateTime.ParseExact(date.Groups["month"].Value, "MMMM", CultureInfo.InvariantCulture).Month;
                var eventDate = new DateOnly(year, month, day);
                events.Add(BuildEvent($"boe-mpc-{year}-{month:D2}-{day:D2}", "Bank of England MPC decision and minutes", "Bank of England",
                    CalendarSources[1].Url, eventDate, null, null, "Europe/London", "Confirmed", "Monetary policy, interest rates"));
            }
        }
        return events.ToArray();
    }

    private EconomicCalendarEvent[] ParseEcbCalendar(string html, DateOnly today)
    {
        var matches = Regex.Matches(html,
            @"<dt\b[^>]*>(?<date>[\s\S]*?)</dt>\s*<dd\b[^>]*>(?<title>[\s\S]*?)</dd>",
            RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100));
        return matches.Select(match =>
        {
            var dateText = CleanText(match.Groups["date"].Value, 100);
            if (!DateOnly.TryParseExact(dateText, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return null;
            var title = CleanText(match.Groups["title"].Value, 240);
            var id = $"ecb-{date:yyyy-MM-dd}-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(title)))[..8]}";
            return BuildEvent(id, title, "European Central Bank", CalendarSources[2].Url, date, null, null, "Europe/Berlin", "Scheduled", "Monetary policy, interest rates");
        }).Where(item => item is not null).Select(item => item!).ToArray();
    }

    private EconomicCalendarEvent BuildEvent(string id, string title, string publisher, string url,
        DateOnly date, DateOnly? endDate, DateTimeOffset? atUtc, string timeZone, string certainty, string categories)
    {
        var localToday = LocalToday(timeZone);
        var status = date < localToday ? "Occurred" : "Upcoming";
        return new(id, title, publisher, CanonicalUrl(url), date, endDate, atUtc, timeZone, status, certainty,
            categories.Split(", ", StringSplitOptions.RemoveEmptyEntries));
    }

    private DateOnly LocalToday(string timeZone)
    {
        var windowsId = timeZone switch
        {
            "America/New_York" => "Eastern Standard Time",
            "Europe/London" => "GMT Standard Time",
            "Europe/Berlin" => "W. Europe Standard Time",
            _ => "UTC"
        };
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(windowsId)).DateTime);
    }

    private static string? FirstValue(XElement element, params string[] names)
    {
        foreach (var name in names)
        {
            var child = element.Elements().FirstOrDefault(candidate => candidate.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (child is not null)
            {
                var value = (string?)child.Attribute("href") ?? child.Value;
                if (!string.IsNullOrWhiteSpace(value)) return value.Trim();
            }
        }
        return null;
    }

    private static DateTimeOffset? ParseDate(string? value) => DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date) ? date : null;

    private static string CleanText(string? text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var clean = WebUtility.HtmlDecode(Regex.Replace(text, "<[^>]*>", " "));
        clean = Regex.Replace(clean, "\\s+", " ").Trim();
        return clean.Length <= maxLength ? clean : clean[..maxLength];
    }

    private static string ToPlainText(string html) => CleanText(html, MaximumDocumentBytes);

    private static string CanonicalUrl(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || !IsApprovedSourceUrl(value)) return string.Empty;
        var builder = new UriBuilder(uri) { Fragment = string.Empty };
        return builder.Uri.AbsoluteUri;
    }

    private static string[] RelatedInstruments(string text)
    {
        var map = new (string Term, string Symbol)[]
        {
            ("bitcoin", "BTCUSD"), ("crypto", "BTCUSD"), ("nasdaq", "NAS100_USD"), ("s&p 500", "SPX500_USD"),
            ("dow jones", "US30_USD"), ("wall street", "US30_USD"), ("bank rate", "UK100_GBP"), ("bank of england", "UK100_GBP"),
            ("euro area", "EU50_EUR"), ("european central bank", "EU50_EUR"), ("bank of japan", "JP225_USD"),
            ("nikkei", "JP225_USD"), ("australia", "AU200_AUD"), ("china", "CN50_USD")
        };
        return map.Where(item => text.Contains(item.Term, StringComparison.OrdinalIgnoreCase)).Select(item => item.Symbol).Distinct(StringComparer.Ordinal).ToArray();
    }

    private static string[] EventCategories(string title)
    {
        var categories = new HashSet<string>(StringComparer.Ordinal);
        if (title.Contains("rate", StringComparison.OrdinalIgnoreCase) || title.Contains("policy", StringComparison.OrdinalIgnoreCase) || title.Contains("MPC", StringComparison.OrdinalIgnoreCase)) categories.Add("Monetary policy");
        if (title.Contains("inflation", StringComparison.OrdinalIgnoreCase) || title.Contains("CPI", StringComparison.OrdinalIgnoreCase) || title.Contains("price", StringComparison.OrdinalIgnoreCase)) categories.Add("Inflation and prices");
        if (title.Contains("employment", StringComparison.OrdinalIgnoreCase) || title.Contains("labour", StringComparison.OrdinalIgnoreCase) || title.Contains("labor", StringComparison.OrdinalIgnoreCase) || title.Contains("wage", StringComparison.OrdinalIgnoreCase)) categories.Add("Employment");
        if (title.Contains("GDP", StringComparison.OrdinalIgnoreCase) || title.Contains("gross domestic product", StringComparison.OrdinalIgnoreCase) || title.Contains("output", StringComparison.OrdinalIgnoreCase)) categories.Add("GDP and output");
        if (categories.Count == 0) categories.Add("Economic release");
        return categories.ToArray();
    }

    private sealed record NewsFeed(string Id, string Publisher, string Url);
    private sealed record CalendarSource(string Id, string Publisher, string Url, string EventTimeZone);
    private sealed record NewsFeedResult(IReadOnlyList<FinancialNewsItem> Items, ResearchSourceStatus Status);
    private sealed record CalendarLoad(IReadOnlyList<EconomicCalendarEvent> Events, ResearchSourceStatus Status);
}
