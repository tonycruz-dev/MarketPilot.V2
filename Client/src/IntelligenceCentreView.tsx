import { useEffect, useMemo, useState } from 'react';
import { askAiAbout } from './aiContext';
import { getHistoryJson, postHistoryJson } from './api/client';
import { movementReferenceLabel } from './marketMetrics';

type Instrument = {
  symbol: string; name: string; provider: string; previousSessionClose: number | null; instrumentType: string;
  currency: string; price: number | null; changePercent: number | null; sevenDayChangePercent: number | null;
  thirtyDayChangePercent: number | null; isTradeable: boolean | null; tradingStatus: string;
  observedAtUtc: string | null; retrievedAtUtc: string; isStale: boolean; source: string;
};
type News = { headline: string; publisher: string; sourceUrl: string; publishedAtUtc: string | null; eventAtUtc: string | null; relatedInstruments: string[]; factualSummary: string };
type Event = { eventId: string; title: string; publisher: string; sourceUrl: string; eventDate: string; endDate: string | null; eventAtUtc: string | null; eventTimeZone: string; status: string; certainty: string; categories: string[] };
type Source = { publisher: string; status: string; sourceUrl: string; itemCount: number; limitation: string | null };
type Alert = { id: string; severity: string; category: string; provider: string; subject: string; value: number | null; reference: number | null; threshold: number | null; currency: string | null; observedAtUtc: string; source: string; status: string; explanation: string };
type AlertPreferences = { globalIndexMovePercent: number; cryptocurrencyMovePercent: number; sevenDayMovePercent: number; thirtyDayMovePercent: number; marginUtilisationPercent: number; accountNavOrEquityChangePercent: number; cooldownMinutes: number };
type Briefing = { retrievedAtUtc: string; oandaCfds: Instrument[]; alpacaCrypto: Instrument[]; news: News[]; upcomingEvents: Event[]; sources: Source[]; limitations: string[]; privatePortfolioIncluded: boolean; providerPricesDisclosedToAi: boolean };
type Schedule = { enabled: boolean; preferredTime: string; timeZone: string; nextScheduledAtUtc: string | null; lastSuccessfulGenerationAtUtc: string | null; state: string; note: string };
type EconomicObservation = { seriesId: string; seriesName: string; measure: string; units: string; observationPeriod: string; value: number; yearOverYearPercent: number | null; retrievedAtUtc: string; publisher: string; sourceUrl: string; limitation: string };
type View = 'movers' | 'alerts' | 'calendar' | 'news' | 'briefing';
type MarketWindow = 'today' | 'this-week' | 'next-week' | 'upcoming';
type NewsLoadState = 'loading' | 'available' | 'partial' | 'empty' | 'failed';
type EconomicLoadState = 'loading' | 'available' | 'unavailable' | 'failed' | 'empty';

const officialHosts = new Set(['www.federalreserve.gov', 'www.bankofengland.co.uk', 'www.ecb.europa.eu', 'www.boj.or.jp', 'www.ons.gov.uk']);
const verified = (value: string) => { try { const url = new URL(value); return url.protocol === 'https:' && officialHosts.has(url.hostname.toLowerCase()); } catch { return false; } };
const stamp = (value: string | null, timeZone = 'UTC') => value ? new Intl.DateTimeFormat('en-GB', { timeZone, dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value)) + ` ${timeZone}` : 'Date unavailable';
const currency = (value: number | null, code: string) => value === null ? 'Unavailable' : new Intl.NumberFormat('en-GB', { style: 'currency', currency: code, maximumFractionDigits: code === 'JPY' ? 0 : 2 }).format(value);
const percent = (value: number | null) => value === null ? 'Unavailable' : `${value > 0 ? '+' : ''}${value.toFixed(2)}%`;
const pctClass = (value: number | null) => value === null ? '' : value >= 0 ? 'positive' : 'negative';
const alertValue = (value: number | null, alert: Alert) => alert.category === 'account-value' ? currency(value, alert.currency ?? 'GBP') : value === null ? 'Condition detected' : percent(value);
const alertReference = (value: number | null, alert: Alert) => value === null ? 'Not applicable' : alert.category === 'account-value' ? currency(value, alert.currency ?? 'GBP') : percent(value);
const marketStatus = (item: Instrument) => item.isStale ? 'Stale observation' : item.isTradeable === false ? 'Valid last-session price · market closed' : item.tradingStatus || 'Status unavailable';
const londonDate = (date = new Date()) => {
  const parts = new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/London', year: 'numeric', month: '2-digit', day: '2-digit' }).formatToParts(date);
  return `${parts.find(part => part.type === 'year')?.value}-${parts.find(part => part.type === 'month')?.value}-${parts.find(part => part.type === 'day')?.value}`;
};
const eventDay = (date: string) => date.slice(0, 10);
const displayDate = (date: string) => new Intl.DateTimeFormat('en-GB', { timeZone: 'UTC', weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' }).format(new Date(`${eventDay(date)}T12:00:00Z`));
const eventWindow = (window: MarketWindow, today: string) => {
  const date = new Date(`${today}T12:00:00Z`);
  const monday = new Date(date);
  monday.setUTCDate(date.getUTCDate() - ((date.getUTCDay() + 6) % 7));
  const nextMonday = new Date(monday);
  nextMonday.setUTCDate(monday.getUTCDate() + 7);
  const sunday = new Date(monday);
  sunday.setUTCDate(monday.getUTCDate() + 6);
  const nextSunday = new Date(nextMonday);
  nextSunday.setUTCDate(nextMonday.getUTCDate() + 6);
  const iso = (value: Date) => value.toISOString().slice(0, 10);
  if (window === 'today') return { start: today, end: today, label: displayDate(today) };
  if (window === 'this-week') return { start: iso(monday), end: iso(sunday), label: `${iso(monday)} to ${iso(sunday)} (Europe/London)` };
  if (window === 'next-week') return { start: iso(nextMonday), end: iso(nextSunday), label: `${iso(nextMonday)} to ${iso(nextSunday)} (Europe/London)` };
  return { start: today, end: '9999-12-31', label: `From ${today} onwards (Europe/London)` };
};
function groupNews(items: News[]) {
  const groups = new Map<string, News[]>();
  for (const item of items) {
    const key = item.headline.toLocaleLowerCase().replace(/[^\p{L}\p{N}]+/gu, ' ').trim();
    groups.set(key, [...(groups.get(key) ?? []), item]);
  }
  return [...groups.values()].map(group => ({ ...group[0], copies: group }));
}
function londonWindows(events: Event[], view: MarketWindow, today: string) {
  const bounds = eventWindow(view, today);
  return { bounds, events: events.filter(item => eventDay(item.eventDate) >= bounds.start && eventDay(item.eventDate) <= bounds.end).sort((a, b) => eventDay(a.eventDate).localeCompare(eventDay(b.eventDate)) || a.title.localeCompare(b.title)) };
}

export function IntelligenceCentreView({ view }: { view: View }) {
  const [instruments, setInstruments] = useState<Instrument[]>([]);
  const [news, setNews] = useState<News[]>([]);
  const [events, setEvents] = useState<Event[]>([]);
  const [sources, setSources] = useState<Source[]>([]);
  const [alerts, setAlerts] = useState<Alert[]>([]);
  const [alertPreferences, setAlertPreferences] = useState<AlertPreferences | null>(null);
  const [briefing, setBriefing] = useState<Briefing | null>(null);
  const [schedule, setSchedule] = useState<Schedule | null>(null);
  const [economicData, setEconomicData] = useState<EconomicObservation | null>(null);
  const [economicLoadState, setEconomicLoadState] = useState<EconomicLoadState>('loading');
  const [newsLoadState, setNewsLoadState] = useState<NewsLoadState>('loading');
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [actionError, setActionError] = useState('');
  const [calendarWindow, setCalendarWindow] = useState<MarketWindow>('upcoming');
  const [publisher, setPublisher] = useState('All publishers');
  const [category, setCategory] = useState('All categories');
  const [marketFilter, setMarketFilter] = useState<'all' | 'indices' | 'crypto'>('all');
  const [movementFilter, setMovementFilter] = useState<'all' | 'gainers' | 'decliners'>('all');
  const [sortPeriod, setSortPeriod] = useState<'daily' | 'seven' | 'thirty'>('daily');
  const [severityFilter, setSeverityFilter] = useState('All severities');
  const [providerFilter, setProviderFilter] = useState('All providers');
  const [alertStatusFilter, setAlertStatusFilter] = useState('All statuses');
  const [acknowledging, setAcknowledging] = useState<string | null>(null);

  const load = async () => {
    setLoading(true);
    setError('');
    setActionError('');
    try {
      if (view === 'movers') {
        const data = await getHistoryJson<{ instruments: Instrument[] }>('/api/v2/market-data/overview');
        setInstruments(data.instruments);
      }
      if (view === 'alerts') {
        const [items, preferences] = await Promise.all([
          getHistoryJson<Alert[]>('/api/v2/intelligence/alerts'),
          getHistoryJson<AlertPreferences>('/api/v2/intelligence/alerts/preferences'),
        ]);
        setAlerts(items);
        setAlertPreferences(preferences);
      }
      if (view === 'calendar') {
        const data = await getHistoryJson<{ events: Event[]; sources: Source[] }>('/api/v2/research/events?days=31');
        setEvents(data.events);
        setSources(data.sources);
      }
      if (view === 'news') {
        setNews([]);
        setSources([]);
        setEconomicData(null);
        setEconomicLoadState('loading');
        setNewsLoadState('loading');
        const [newsResult, seriesResult] = await Promise.allSettled([
          getHistoryJson<{ items: News[]; sources: Source[] }>('/api/v2/research/news?limit=20'),
          getHistoryJson<EconomicObservation>('/api/v2/research/economic-data/cpi'),
        ]);
        if (newsResult.status === 'fulfilled') {
          const data = newsResult.value;
          setNews(data.items);
          setSources(data.sources);
          const available = data.sources.filter(source => source.status === 'Available').length;
          const unavailable = data.sources.some(source => source.status === 'Unavailable');
          setNewsLoadState(available === 0 && unavailable ? 'failed' : unavailable ? 'partial' : data.items.length ? 'available' : 'empty');
        } else {
          setNewsLoadState('failed');
        }
        if (seriesResult.status === 'fulfilled') {
          setEconomicData(seriesResult.value);
          setEconomicLoadState(seriesResult.value ? 'available' : 'empty');
        } else {
          setEconomicLoadState(seriesResult.reason instanceof Error && seriesResult.reason.message.includes('(503)') ? 'unavailable' : 'failed');
        }
      }
      if (view === 'briefing') {
        const [data, plan] = await Promise.all([
          getHistoryJson<Briefing>('/api/v2/research/daily-briefing'),
          getHistoryJson<Schedule>('/api/v2/intelligence/briefing-schedule'),
        ]);
        setBriefing(data);
        setSchedule(plan);
      }
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Intelligence data is temporarily unavailable.');
    } finally {
      setLoading(false);
    }
  };
  useEffect(() => { void load(); }, [view]);

  const today = londonDate();
  const windows = useMemo(() => londonWindows(events, calendarWindow, today), [events, calendarWindow, today]);
  const visibleEvents = useMemo(() => windows.events.filter(item => (publisher === 'All publishers' || item.publisher === publisher) && (category === 'All categories' || item.categories.includes(category))), [windows.events, publisher, category]);
  const eventGroups = useMemo(() => {
    const groups = new Map<string, Event[]>();
    for (const item of visibleEvents) groups.set(eventDay(item.eventDate), [...(groups.get(eventDay(item.eventDate)) ?? []), item]);
    return [...groups.entries()];
  }, [visibleEvents]);
  const newsGroups = useMemo(() => groupNews(news), [news]);
  const newsPublishers = useMemo(() => ['All publishers', ...new Set(news.map(item => item.publisher).sort())], [news]);
  const visibleNewsGroups = useMemo(() => newsGroups.map(group => ({ ...group, copies: publisher === 'All publishers' ? group.copies : group.copies.filter(item => item.publisher === publisher) })).filter(group => group.copies.length > 0), [newsGroups, publisher]);
  const calendarPublishers = useMemo(() => ['All publishers', ...new Set(events.map(item => item.publisher).sort())], [events]);
  const eventCategories = useMemo(() => ['All categories', ...new Set(events.flatMap(item => item.categories).filter(Boolean).sort())], [events]);
  const todayCounts = useMemo(() => ({
    total: alerts.length,
    fresh: alerts.filter(item => item.status === 'New').length,
    acknowledged: alerts.filter(item => item.status === 'Acknowledged').length,
    critical: alerts.filter(item => item.severity === 'Critical').length,
  }), [alerts]);
  const alertProviders = useMemo(() => ['All providers', ...new Set(alerts.map(item => item.provider).sort())], [alerts]);
  const alertSeverities = useMemo(() => ['All severities', ...new Set(alerts.map(item => item.severity).sort())], [alerts]);
  const filteredAlerts = useMemo(() => alerts.filter(item =>
    (severityFilter === 'All severities' || item.severity === severityFilter) &&
    (providerFilter === 'All providers' || item.provider === providerFilter) &&
    (alertStatusFilter === 'All statuses' || item.status === alertStatusFilter)), [alerts, severityFilter, providerFilter, alertStatusFilter]);
  const visibleMovers = useMemo(() => {
    const movement = (item: Instrument) => sortPeriod === 'daily' ? item.changePercent : sortPeriod === 'seven' ? item.sevenDayChangePercent : item.thirtyDayChangePercent;
    return instruments
      .filter(item => marketFilter === 'all' || (marketFilter === 'indices' ? item.instrumentType === 'Index CFD' : item.instrumentType === 'Cryptocurrency'))
      .filter(item => movementFilter === 'all' || (movementFilter === 'gainers' ? (movement(item) ?? -Infinity) > 0 : (movement(item) ?? Infinity) < 0))
      .sort((a, b) => { const av = movement(a); const bv = movement(b); if (av === null) return 1; if (bv === null) return -1; return bv - av; });
  }, [instruments, marketFilter, movementFilter, sortPeriod]);

  const ask = (question: string) => askAiAbout(`Use approved official public research tools for general context only. Do not include or infer private portfolio values or provider market prices. ${question}`);
  const acknowledge = async (id: string) => {
    setAcknowledging(id);
    setActionError('');
    try {
      const updated = await postHistoryJson<Alert>(`/api/v2/intelligence/alerts/${encodeURIComponent(id)}/acknowledge`);
      setAlerts(items => items.map(item => item.id === id ? updated : item));
    } catch (reason) {
      setActionError(reason instanceof Error ? reason.message : 'The alert could not be acknowledged. Refresh and try again.');
    } finally {
      setAcknowledging(null);
    }
  };

  const titles: Record<View, string> = { movers: 'Market movers', alerts: 'Market alerts', calendar: 'Economic calendar', news: 'Financial news', briefing: 'Daily Market Briefing' };
  return <section className={`panel intelligence-centre-panel intelligence-${view}`}>
    <header className="market-heading intelligence-heading"><div><div className="eyebrow">INTELLIGENCE CENTRE</div><h2>{titles[view]}</h2><p>{view === 'briefing' ? 'On-demand public-data summary. Broker observations remain local and outside Copilot context.' : 'Read-only observations from configured providers and approved official publishers.'}</p></div><button className="mp-button mp-button-secondary" onClick={() => void load()} disabled={loading}>{loading ? 'Refreshing…' : 'Refresh'}</button></header>
    {error && <div className="market-error" role="alert">{error}</div>}
    {actionError && <div className="market-error" role="alert">{actionError}</div>}
    {loading && <div className="market-state" role="status">Loading {titles[view].toLowerCase()}…</div>}

    {view === 'movers' && !loading && <>
      <p className="intelligence-explainer">Movements rank instruments individually. OANDA session moves and crypto UTC-day moves use different reference periods; currencies are not combined.</p>
      <div className="intelligence-toolbar">
        <label>Market<select value={marketFilter} onChange={event => setMarketFilter(event.target.value as typeof marketFilter)}><option value="all">All markets</option><option value="indices">Global indices</option><option value="crypto">Cryptocurrency</option></select></label>
        <label>Direction<select value={movementFilter} onChange={event => setMovementFilter(event.target.value as typeof movementFilter)}><option value="all">All movements</option><option value="gainers">Gainers</option><option value="decliners">Decliners</option></select></label>
        <label>Sort by<select value={sortPeriod} onChange={event => setSortPeriod(event.target.value as typeof sortPeriod)}><option value="daily">Daily / last session</option><option value="seven">7-day movement</option><option value="thirty">30-day movement</option></select></label>
        <span className="intelligence-result-count">{visibleMovers.length} instruments</span>
      </div>
      {visibleMovers.length ? <div className="intelligence-table-wrap"><table className="intelligence-table movers-table"><thead><tr><th>Instrument</th><th>Provider</th><th>Daily / last session</th><th>7 days</th><th>30 days</th><th>Observation &amp; status</th><th>Action</th></tr></thead><tbody>{visibleMovers.map(item => <tr key={item.symbol}>
        <td><b>{item.name}</b><small>{item.symbol} · {item.currency}</small></td>
        <td>{item.provider}</td>
        <td><strong className={pctClass(item.changePercent)}>{percent(item.changePercent)}</strong><small>{movementReferenceLabel(item)}</small></td>
        <td><strong className={pctClass(item.sevenDayChangePercent)}>{percent(item.sevenDayChangePercent)}</strong><small>7-day source window</small></td>
        <td><strong className={pctClass(item.thirtyDayChangePercent)}>{percent(item.thirtyDayChangePercent)}</strong><small>30-day source window</small></td>
        <td>{stamp(item.observedAtUtc)}<small className={item.isStale ? 'intelligence-stale' : ''}>{marketStatus(item)}</small></td>
        <td><button className="mp-button mp-button-secondary mp-button-small" onClick={() => ask(`Explain general factors that may influence ${item.name} (${item.symbol}) over its displayed reference periods. The specific quote and movement values have not been provided to you.`)}>Ask AI</button></td>
      </tr>)}</tbody></table></div> : <div className="intelligence-empty">No instruments match these filters. Missing movements are not treated as gainers or decliners.</div>}
      <p className="intelligence-footnote">Daily/last-session periods follow each provider’s reference definition. Seven-day and 30-day values are separate source windows and are not assumed to use identical trading sessions.</p>
    </>}

    {view === 'alerts' && !loading && <>
      <p className="intelligence-explainer">Monitoring signals are deterministic thresholds, not investment advice. Alert records and acknowledgements exist in memory only and reset when the API restarts.</p>
      <div className="intelligence-summary-grid"><Summary label="Active alerts" value={String(todayCounts.total)}/><Summary label="New" value={String(todayCounts.fresh)}/><Summary label="Acknowledged" value={String(todayCounts.acknowledged)}/><Summary label="Critical magnitude" value={String(todayCounts.critical)}/></div>
      <div className="intelligence-thresholds"><b>Configured monitoring thresholds</b><span>1d: indices {alertPreferences?.globalIndexMovePercent ?? '—'}% · crypto {alertPreferences?.cryptocurrencyMovePercent ?? '—'}%</span><span>7d {alertPreferences?.sevenDayMovePercent ?? '—'}% · 30d {alertPreferences?.thirtyDayMovePercent ?? '—'}% · margin/NAV {alertPreferences?.marginUtilisationPercent ?? '—'}%</span><span>Same-account NAV/equity change {alertPreferences?.accountNavOrEquityChangePercent ?? '—'}% · cooldown {alertPreferences?.cooldownMinutes ?? '—'} minutes</span><small>Configured in MarketPilot.Api Development settings under <code>MarketAlerts</code> (appsettings or User Secrets); this page is read-only. Current thresholds cannot be edited here.</small></div>
      <div className="intelligence-toolbar">
        <label>Severity<select value={severityFilter} onChange={event => setSeverityFilter(event.target.value)}>{alertSeverities.map(value => <option key={value}>{value}</option>)}</select></label>
        <label>Provider<select value={providerFilter} onChange={event => setProviderFilter(event.target.value)}>{alertProviders.map(value => <option key={value}>{value}</option>)}</select></label>
        <label>Status<select value={alertStatusFilter} onChange={event => setAlertStatusFilter(event.target.value)}><option>All statuses</option><option>New</option><option>Acknowledged</option><option>Resolved</option></select></label>
        <span className="intelligence-result-count">{filteredAlerts.length} shown</span>
      </div>
      {filteredAlerts.length ? <div className="intelligence-alert-list">{filteredAlerts.map(alert => <article className="intelligence-alert" key={alert.id}>
        <div className="intelligence-alert-heading"><span className={`severity-badge severity-${alert.severity.toLowerCase()}`}>{alert.severity}</span><span className={`alert-status alert-status-${alert.status.toLowerCase()}`}>{alert.status}</span><span>{alert.provider} · {alert.subject}</span></div>
        <div className="intelligence-alert-metrics"><span><small>Observed value</small><b className={alert.value === null || alert.category === 'account-value' ? '' : pctClass(alert.value)}>{alertValue(alert.value, alert)}{alert.currency && alert.category !== 'account-value' ? ` · ${alert.currency}` : ''}</b></span><span><small>Reference / threshold</small><b>{alertReference(alert.reference, alert)} reference · {alert.threshold === null ? 'No threshold' : `${alert.threshold}% threshold`}</b></span><span><small>Reference period</small><b>{alert.category === 'movement' ? alert.subject.match(/·\s*(1d|7d|30d)$/i)?.[1] ?? 'Movement period' : alert.category === 'margin' ? 'Observed margin / NAV' : alert.category === 'account-value' ? 'Latest same-account snapshot' : 'Data/collection condition'}</b></span><span><small>Observation time</small><b>{stamp(alert.observedAtUtc)}</b></span></div>
        <p>{alert.explanation}</p><small className="intelligence-alert-source">Source: {alert.source}</small>
        <div className="intelligence-actions">{alert.status === 'New' && <button className="mp-button mp-button-primary mp-button-small" disabled={acknowledging === alert.id} onClick={() => void acknowledge(alert.id)}>{acknowledging === alert.id ? 'Acknowledging…' : 'Acknowledge'}</button>}<button className="mp-button mp-button-secondary mp-button-small" onClick={() => ask(`Explain the general meaning of a ${alert.category} alert, the reference period shown in the interface, and its limitations. Do not use or infer the alert's value, any provider price, or portfolio information.`)}>Ask AI</button></div>
      </article>)}</div> : <div className="intelligence-empty">No alerts match these filters.</div>}
      <p className="intelligence-footnote">Critical indicates a magnitude threshold in the current rules; it does not mean the market movement is negative. Positive and negative movements can both receive the same severity. Consider direction-aware alert severity as a future policy review; no severity rules were changed here.</p>
    </>}

    {view === 'calendar' && !loading && <>
      <p className="intelligence-explainer">Events come from the approved official publisher calendars. Windows use Europe/London calendar dates. Dates and times are shown only as supplied by the source.</p>
      <div className="intelligence-toolbar">
        <label>Window<select value={calendarWindow} onChange={event => setCalendarWindow(event.target.value as MarketWindow)}><option value="today">Today</option><option value="this-week">This week</option><option value="next-week">Next week</option><option value="upcoming">Upcoming events</option></select></label>
        <label>Publisher<select value={publisher} onChange={event => setPublisher(event.target.value)}>{calendarPublishers.map(value => <option key={value}>{value}</option>)}</select></label>
        <label>Category<select value={category} onChange={event => setCategory(event.target.value)}>{eventCategories.map(value => <option key={value}>{value}</option>)}</select></label>
        <span className="intelligence-result-count">{windows.events.filter(item => (publisher === 'All publishers' || item.publisher === publisher) && (category === 'All categories' || item.categories.includes(category))).length} events · {windows.bounds.label}</span>
      </div>
      {eventGroups.length ? <div className="intelligence-calendar">{eventGroups.map(([date, items]) => <section className="intelligence-calendar-day" key={date}><h3>{displayDate(date)}</h3>{items.map(item => <article key={item.eventId}>
        <div><b>{item.title}</b><small>{item.publisher} · {item.categories.join(', ') || 'Economic announcement'}</small></div>
        <div className="calendar-event-meta"><span>{item.eventAtUtc ? `${stamp(item.eventAtUtc, item.eventTimeZone || 'UTC')}` : `Time not provided${item.eventTimeZone ? ` · ${item.eventTimeZone}` : ''}`}</span><span>{item.status} · {item.certainty}</span></div>
        {verified(item.sourceUrl) && <a href={item.sourceUrl} target="_blank" rel="noopener noreferrer">Official source</a>}
        <button className="mp-button mp-button-secondary mp-button-small" onClick={() => ask(`Explain the general significance of the economic announcement “${item.title}” from ${item.publisher}. No market prices, forecasts, or consensus estimates were supplied.`)}>Ask AI</button>
      </article>)}</section>)}</div> : <div className="intelligence-empty"><b>No matching events for {windows.bounds.label}.</b><span>{events.length ? `${events.length} events were retrieved, but none match the selected date, publisher and category filters.` : 'The approved calendar sources returned no events for the requested look-ahead.'}</span>{calendarWindow !== 'upcoming' && <button className="mp-button mp-button-secondary" onClick={() => setCalendarWindow('upcoming')}>Show upcoming events</button>}</div>}
      <SourceCoverage sources={sources}/>
      <p className="intelligence-footnote">This week filters the official calendar response by Europe/London date boundaries. An empty current-week view can be valid when returned events fall later in the look-ahead window. Country/region fields are not consistent enough to filter; BLS time-series observations are separate from this calendar.</p>
    </>}

    {view === 'news' && !loading && <>
      <p className="intelligence-explainer">Official announcements are limited to the approved publisher feeds; this is not comprehensive global financial news search.</p>
      {newsLoadState === 'partial' && <div className="intelligence-research-state partial" role="status">Some official feeds are unavailable. Stories from successful sources remain available below.</div>}
      {newsLoadState === 'failed' && <div className="intelligence-research-state failed" role="alert">Official news could not be retrieved. Check local API access and refresh; economic-series retrieval is reported separately.</div>}
      {newsLoadState === 'empty' && <div className="intelligence-research-state empty" role="status">Official feeds responded, but no publishable stories were returned for this request.</div>}
      <div className="intelligence-toolbar"><label>Publisher<select value={publisher} onChange={event => setPublisher(event.target.value)}>{newsPublishers.map(value => <option key={value}>{value}</option>)}</select></label><span className="intelligence-result-count">{visibleNewsGroups.length} grouped stories · {visibleNewsGroups.reduce((count, group) => count + group.copies.length, 0)} source items</span></div>
      {visibleNewsGroups.length ? <div className="intelligence-news-list">{visibleNewsGroups.map((group, index) => <article className="intelligence-news-card" key={`${group.headline}-${index}`}>
        <header><div><h3>{group.headline}</h3><span>{[...new Set(group.copies.map(item => item.publisher))].join(' · ')} · published {stamp(group.publishedAtUtc)}</span>{group.eventAtUtc && <small>Event date: {stamp(group.eventAtUtc)}</small>}</div><span className="news-source-count">{group.copies.length} source{group.copies.length === 1 ? '' : 's'}</span></header>
        {group.factualSummary && <p>{group.factualSummary}</p>}
        <details className="intelligence-related-sources"><summary>Original sources ({group.copies.length})</summary>{group.copies.map(item => verified(item.sourceUrl) && <a key={item.sourceUrl} href={item.sourceUrl} target="_blank" rel="noopener noreferrer">{item.publisher}: {item.headline}</a>)}</details>
        <button className="mp-button mp-button-secondary mp-button-small" onClick={() => ask(`Summarise the general significance of this official public announcement using approved public research sources. Announcement: ${group.headline}. Publisher: ${group.publisher}. Published: ${group.publishedAtUtc ?? 'date not supplied'}. Source summary: ${group.factualSummary || 'No factual summary supplied'}. Do not make trading recommendations or claim causation beyond the source.`)}>Ask AI about this announcement</button>
      </article>)}</div> : newsLoadState !== 'failed' && <div className="intelligence-empty">{newsLoadState === 'empty' ? 'No official stories were returned.' : 'No stories match this publisher filter.'}</div>}
      <section className="intelligence-data-series"><div className="intelligence-section-heading"><h3>Economic time-series observation</h3><p>Kept separate from scheduled calendar events and news announcements.</p></div>{economicData ? <article><div><b>{economicData.seriesName}</b><small>{economicData.publisher} · observation period {economicData.observationPeriod} · retrieved {stamp(economicData.retrievedAtUtc)}</small></div><strong>{economicData.value} {economicData.units}{economicData.yearOverYearPercent !== null ? ` · ${percent(economicData.yearOverYearPercent)} year over year` : ''}</strong><p>{economicData.limitation}</p>{verified(economicData.sourceUrl) && <a href={economicData.sourceUrl} target="_blank" rel="noopener noreferrer">Original series source</a>}</article> : <div className="intelligence-empty compact">{economicLoadState === 'unavailable' ? 'The BLS endpoint returned no current observation; news retrieval is unaffected.' : economicLoadState === 'failed' ? 'The economic-series request failed; news retrieval is unaffected. Check local access and refresh.' : 'No time-series observation was returned.'}</div>}</section>
      <SourceCoverage sources={sources}/><p className="intelligence-footnote">Feed metadata does not provide a consistent category taxonomy. Publisher filtering is available; no market category is inferred from headline text. Related stories with the same normalized headline are grouped while preserving each verified source link.</p>
    </>}

    {view === 'briefing' && !loading && briefing && <>
      <div className="market-source-line"><span>Retrieved {stamp(briefing.retrievedAtUtc)}</span><span>Private portfolio: {briefing.privatePortfolioIncluded ? 'Included' : 'Not included'} · Provider prices sent to AI: {briefing.providerPricesDisclosedToAi ? 'Yes' : 'No'}</span></div>
      <BriefingSection title="Global indices · OANDA CFDs" caption="Broker CFD observations · values and movements stay on this page"><div className="briefing-market-grid">{briefing.oandaCfds.map(item => <BriefingMarketCard key={item.symbol} item={item}/>)}</div></BriefingSection>
      <BriefingSection title="Cryptocurrency · Alpaca" caption="USD quote data · observations and movements stay on this page"><div className="briefing-market-grid">{briefing.alpacaCrypto.map(item => <BriefingMarketCard key={item.symbol} item={item}/>)}</div></BriefingSection>
      <BriefingSection title="Leading gainers and decliners" caption="Locally calculated from provider observations; not generated by AI"><MovementLeaders items={[...briefing.oandaCfds, ...briefing.alpacaCrypto]}/></BriefingSection>
      <BriefingSection title="Official financial developments" caption="Approved public feeds only"><div className="briefing-announcements">{briefing.news.length ? groupNews(briefing.news).map((item, index) => <article key={`${item.headline}-${index}`}><b>{item.headline}</b><small>{item.publisher} · published {stamp(item.publishedAtUtc)}</small><p>{item.factualSummary || 'No factual summary supplied.'}</p>{item.copies.filter(copy => verified(copy.sourceUrl)).map(copy => <a key={copy.sourceUrl} href={copy.sourceUrl} target="_blank" rel="noopener noreferrer">Original source · {copy.publisher}</a>)}</article>) : <div className="intelligence-empty compact">No announcement items were returned.</div>}</div></BriefingSection>
      <BriefingSection title="Upcoming economic events" caption="Publisher dates and confirmed times only"><div className="briefing-announcements">{briefing.upcomingEvents.length ? briefing.upcomingEvents.map(item => <article key={item.eventId}><b>{item.title}</b><small>{item.publisher} · {item.eventDate}{item.endDate && item.endDate !== item.eventDate ? ` to ${item.endDate}` : ''} · {item.eventAtUtc ? stamp(item.eventAtUtc, item.eventTimeZone || 'UTC') : `Time not supplied${item.eventTimeZone ? ` · ${item.eventTimeZone}` : ''}`}</small>{verified(item.sourceUrl) && <a href={item.sourceUrl} target="_blank" rel="noopener noreferrer">Official source</a>}</article>) : <div className="intelligence-empty compact">No upcoming events were returned by the approved calendars.</div>}</div></BriefingSection>
      <BriefingSection title="AI research commentary" caption="Commentary is separate from locally displayed prices"><div className="intelligence-ai-commentary"><p>No AI commentary has been generated for this briefing. Copilot has not received provider market observations or private portfolio data.</p><button className="mp-button mp-button-secondary" onClick={() => ask('Provide general public-source context about the approved official financial announcements and upcoming economic events. You have not received broker prices, market movements, or private portfolio information. Do not claim to have analysed them.')}>Ask AI for public-source context</button></div></BriefingSection>
      <BriefingSection title="Source coverage and limitations" caption="Availability, coverage and collection time"><SourceCoverage sources={briefing.sources}/><div className="briefing-limitations">{briefing.limitations.map((limitation, index) => <p key={`${index}-${limitation}`}>{limitation}</p>)}</div></BriefingSection>
      <div className="intelligence-schedule"><b>Automated briefing: {schedule?.state ?? 'Disabled'}</b><span>{schedule?.timeZone ?? 'Europe/London'} · preferred time {schedule?.preferredTime ?? '07:00'}</span><small>{schedule?.note ?? 'No automatic Copilot schedule is active.'}</small></div>
    </>}
  </section>;
}

function Summary({ label, value }: { label: string; value: string }) { return <article className="intelligence-summary-card"><small>{label}</small><b>{value}</b></article>; }
function BriefingSection({ title, caption, children }: { title: string; caption: string; children: React.ReactNode }) { return <section className="briefing-section"><header className="intelligence-section-heading"><h3>{title}</h3><p>{caption}</p></header>{children}</section>; }
function BriefingMarketCard({ item }: { item: Instrument }) { return <article className="market-instrument-card briefing-market-card"><div className="market-card-top"><b>{item.name}</b><span>{item.symbol}</span></div><strong>{currency(item.price, item.currency)}</strong><span className={`market-movement ${pctClass(item.changePercent)}`}>{percent(item.changePercent)} · {movementReferenceLabel(item)}</span><span className="market-card-meta">{item.currency} quote · {stamp(item.observedAtUtc)}</span><span className={`market-freshness ${item.isStale ? 'stale' : ''}`}>{marketStatus(item)}</span></article>; }
function MovementLeaders({ items }: { items: Instrument[] }) {
  const ranked = items.filter(item => item.changePercent !== null && !item.isStale).sort((a, b) => (b.changePercent ?? 0) - (a.changePercent ?? 0));
  const highest = ranked[0];
  const lowest = ranked.at(-1);
  if (!highest || !lowest) return <div className="intelligence-empty compact">Not enough fresh movement observations to rank gainers and decliners.</div>;
  return <div className="briefing-leaders"><article><small>Leading gainer</small><b>{highest.name} · {highest.symbol}</b><strong className="positive">{percent(highest.changePercent)}</strong><span>{movementReferenceLabel(highest)} · {highest.currency}</span></article><article><small>Leading decliner</small><b>{lowest.name} · {lowest.symbol}</b><strong className="negative">{percent(lowest.changePercent)}</strong><span>{movementReferenceLabel(lowest)} · {lowest.currency}</span></article></div>;
}
function SourceCoverage({ sources }: { sources: Source[] }) { return <details className="intelligence-source-coverage"><summary>Source coverage ({sources.length})</summary>{sources.map(item => <div key={item.sourceUrl}><b>{item.publisher}</b> · {item.status} · {item.itemCount} items{item.limitation && <small> · {item.limitation}</small>}</div>)}</details>; }
