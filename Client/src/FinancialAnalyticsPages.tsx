import { lazy, Suspense, useEffect, useState, type ReactNode } from 'react';
import { getHistoryJson } from './api/client';
import './analytics.css';
import './phase6.css';
import { FinancialChart, type ChartSeries } from './FinancialChart';
import { defaultPortfolioMetric, formatAmount, formatMoney, historyQuery, positionsMetric, signedClass, type CurrencyCode } from './financialDisplay';
import { askAiAbout } from './aiContext';

const RealHistoryExplorer = lazy(() => import('./RealHistoryExplorer').then(module => ({ default: module.RealHistoryExplorer })));
type Page = 'overview' | 'indices' | 'crypto' | 'history' | 'portfolio';
type Coverage = { value: number | null; observedSubtotal: number | null; currency: string; observedCount: number; expectedCount: number; complete: boolean };
type OandaAccount = { accountId: number; accountKey: string; displayName: string; currency: string; observedAtUtc: string; values: Record<string, number | null>; marginUtilizationPercent: number | null; equityAllocationPercent: number | null; navVersusOriginalFunding: number | null; navReconciliationDifference: number | null; navReconciles: boolean | null; hasMissingFields: boolean; investmentReturnVerified: boolean };
type Oanda = { currency: string; observedAtUtc: string | null; reportedAccounts: number; expectedAccounts: number; complete: boolean; originalFundingPerAccount: number; initialAllocationPerAccount: number; totalOriginalFunding: number; totalInitialAllocation: number; metrics: Record<string, Coverage>; accounts: OandaAccount[]; investmentReturnVerified: boolean };
type Position = { symbol: string; quantity: number | null; currentPrice: number | null; averageEntryPrice: number | null; marketValue: number | null; costBasis: number | null; brokerUnrealizedPl: number | null; allocationOfEquityPercent: number | null; economicReturnVerified: boolean; dataQualityFlags: number };
type Alpaca = { accountName: string; currency: string; observedAtUtc: string; accountResponseObservedAtUtc: string; positionsResponseObservedAtUtc: string; portfolioValue: number | null; longMarketValue: number | null; shortMarketValue: number | null; equity: number | null; cash: number | null; buyingPower: number | null; cryptoBuyingPower: number | null; brokerPositionMarketValue: number | null; summedPositionMarketValue: number | null; brokerUnrealizedPl: number | null; cashAllocationPercent: number | null; positionValueReconciliationDifference: number | null; positionValueReconciles: boolean | null; equityComponentReconciliationDifference: number | null; equityComponentsReconcile: boolean | null; positionValuesComplete: boolean; positions: Position[]; investmentReturnVerified: boolean; reconciliationWarning: string | null };
type Envelope<T> = { provider: string; dataset: string; availability: string; observedAtUtc: string | null; isCached: boolean; isStale: boolean; data: T | null; safeMessage: string | null };
type Account = { provider: string; dataset: string; accountId: number; accountName: string; accountKey: string; currency: string; observedAtUtc: string | null; isStale: boolean; collectionStatus: string; values: Record<string, number | null>; marginUtilizationPercent: number | null; equityAllocationPercent: number | null; hasMissingFields: boolean; positionCount: number; qualityFlagCount: number };
type ProviderRunHealth = { provider: string; status: string | null; completedAtUtc: string | null; accountCount: number; safeSummary: string | null };
type SnapshotHealth = { providers: ProviderRunHealth[] };
type History = { dataset: string; provider: string; metric: string; currency: string; history: { currency: string; metric: string; earliestAtUtc: string | null; latestAtUtc: string | null; pointCount: number; missingHourlyBuckets: number; latestObservationStale: boolean; drawdownAvailable: boolean; points: { observedAtUtc: string; value: number | null; observedChange: number | null; drawdownAmount: number | null; drawdownPercent: number | null; observedAccounts: number; expectedAccounts: number; complete: boolean }[] }; limitations: string };
type Resource<T> = { data: T | null; loading: boolean; error: string; reload: () => void };

function useResource<T>(url: string): Resource<T> {
  const [data, setData] = useState<T | null>(null); const [loading, setLoading] = useState(true); const [error, setError] = useState(''); const [refresh, setRefresh] = useState(0);
  useEffect(() => { const controller = new AbortController(); setLoading(true); setError(''); getHistoryJson<T>(url, controller.signal).then(setData).catch(reason => { if (!controller.signal.aborted) setError(reason instanceof Error ? reason.message : 'Financial analytics could not be loaded.'); }).finally(() => { if (!controller.signal.aborted) setLoading(false); }); return () => controller.abort(); }, [url, refresh]);
  return { data, loading, error, reload: () => setRefresh(value => value + 1) };
}

const money = (value: number | null | undefined, currency: CurrencyCode) => formatMoney(value, currency);
const dateTime = (value?: string | null) => value ? `${new Date(value).toLocaleString('en-GB', { timeZone: 'UTC' })} UTC` : 'Not available';
const date = (value?: string | null) => value ? new Date(value).toLocaleDateString('en-GB', { timeZone: 'UTC' }) : 'Not available';
const oandaFields: [string, string][] = [['originalFunding', 'Original demo funding'], ['initialAllocation', 'Initial trading allocation'], ['balance', 'Balance'], ['nav', 'NAV'], ['unrealizedPl', 'Unrealised P/L'], ['realizedPlLifetime', 'Lifetime realised P/L'], ['marginUsed', 'Margin used'], ['marginAvailable', 'Margin available'], ['financingLifetime', 'Financing']];
const alpacaFields: [string, string][] = [['equity', 'Account equity'], ['cash', 'Cash balance'], ['positionMarketValue', 'Position market value'], ['buyingPower', 'Buying power'], ['cryptoBuyingPower', 'Crypto buying power']];

export function FinancialAnalyticsPages({ page, dark }: { page: Page; dark: boolean }) {
  if (page === 'overview') return <OverviewPage />;
  if (page === 'indices') return <IndicesPage dark={dark} />;
  if (page === 'crypto') return <CryptoPage dark={dark} />;
  if (page === 'history') return <HistoricalPage dark={dark} />;
  return <PortfolioPage dark={dark} />;
}

function OverviewPage() {
  const ol = useResource<Envelope<Oanda>>('/api/v2/analytics/providers/oanda/live');
  const al = useResource<Envelope<Alpaca>>('/api/v2/analytics/providers/alpaca/live');
  const os = useResource<Envelope<Oanda>>('/api/v2/analytics/providers/oanda/snapshots');
  const as = useResource<Envelope<Alpaca>>('/api/v2/analytics/providers/alpaca/snapshots');
  return <>
    <div className="analytics-toolbar"><span>Broker live observations and persisted V2 snapshots are shown separately. No values are passed into AI context.</span><button onClick={() => askAiAbout('Overview page context: explain the difference between live broker observations and persisted snapshots, keeping GBP and USD separate. No private account values are included.')}>Ask AI</button><button onClick={() => [ol.reload(), al.reload(), os.reload(), as.reload()]}>Refresh analytics</button></div>
    <div className="analytics-provider-grid">
      <ProviderOverviewCard provider="OANDA Practice" currency="GBP" live={ol} saved={os} fields={oandaFields} />
      <ProviderOverviewCard provider="Alpaca Crypto Demo · Paper" currency="USD" live={al} saved={as} fields={alpacaFields} />
    </div>
    <div className="currency-separation"><b>Currency boundary</b><span>GBP and USD are displayed in separate provider sections. No cross-currency portfolio value is calculated.</span></div>
  </>;
}

function ProviderOverviewCard<T extends Oanda | Alpaca>({ provider, currency, live, saved, fields }: { provider: string; currency: CurrencyCode; live: Resource<Envelope<T>>; saved: Resource<Envelope<T>>; fields: [string, string][] }) {
  const liveData = live.data?.data; const snapshot = saved.data?.data;
  const metrics = currency === 'GBP' ? (liveData as Oanda | null)?.metrics : null;
  const get = (source: T | null | undefined, key: string): number | null => {
    if (!source) return null;
    if ('metrics' in source) return source.metrics[key]?.value ?? null;
    if (key === 'positionMarketValue') return (source as Alpaca).brokerPositionMarketValue ?? (source as Alpaca).summedPositionMarketValue;
    return (source as Alpaca)[key as keyof Alpaca] as number | null;
  };
  const stale = live.data?.isStale || live.data?.availability === 'Stale';
  return <section className="panel analytics-provider-card">
    <header><div><div className="eyebrow">{currency} · {currency === 'GBP' ? 'OANDA PRACTICE · EIGHT INDEX ACCOUNTS' : 'ALPACA PAPER · CRYPTO DEMO'}</div><h2>{provider}</h2><p>Live: {live.data?.dataset ?? 'Loading'} · observed {dateTime(live.data?.observedAtUtc)}</p></div><StatusBadge value={live.data?.availability ?? (live.loading ? 'Loading' : live.error ? 'Unavailable' : 'No data')} stale={!!stale} /></header>
    {live.error && <ErrorPanel error={live.error} />}
    <div className="financial-card-grid">{fields.map(([key, label]) => {
      const cov = metrics?.[key]; const value = get(liveData, key);
      return <MetricCard key={key} label={label} value={money(value, currency)} note={currency === 'GBP' && cov ? `${cov.observedCount}/${cov.expectedCount} accounts${cov.complete ? ' · complete' : ' · partial'}` : undefined} tone={signedClass(key.toLowerCase().includes('pl') ? value : null)} />;
    })}</div>
    {currency === 'GBP' && liveData && 'metrics' in liveData && <div className="data-quality-panel"><b>OANDA coverage</b><span>{liveData.reportedAccounts}/{liveData.expectedAccounts} accounts · {liveData.complete ? 'all required account metrics complete' : 'incomplete metric coverage'} · observed {dateTime(liveData.observedAtUtc)}</span><span>Original demo funding {money(liveData.totalOriginalFunding, 'GBP')} and initial trading allocation {money(liveData.totalInitialAllocation, 'GBP')} are reference baselines, not current exposure.</span></div>}
    {currency === 'USD' && liveData && 'equity' in liveData && <div className="data-quality-panel"><b>Crypto Demo · {liveData.positions.length} open positions</b><span>Cash allocation {liveData.cashAllocationPercent == null ? 'Not available' : `${formatAmount(liveData.cashAllocationPercent, 2)}%`}</span><ReconciliationMessage difference={liveData.equityComponentReconciliationDifference} currency="USD" label="Equity versus cash and positions" reconciles={liveData.equityComponentsReconcile} /><ReconciliationMessage difference={liveData.positionValueReconciliationDifference} currency="USD" label="Broker position value versus summed positions" reconciles={liveData.positionValueReconciles} /><span>Broker values and exact reconciliation differences are retained without adjustment.</span><details className="quality-details"><summary>Refresh timing and return limits</summary><span>Account response {dateTime(liveData.accountResponseObservedAtUtc)} · positions response {dateTime(liveData.positionsResponseObservedAtUtc)}. Economic returns remain unverified where cost basis or entry data is incomplete.</span></details></div>}
    {saved.loading && <div className="loading-inline">Loading persisted V2 snapshot…</div>}
    <section className="persisted-strip"><div><small>MOST RECENTLY PERSISTED SNAPSHOT</small><b>{dateTime(saved.data?.observedAtUtc)}</b><span>{saved.data?.isStale ? 'Stale snapshot' : saved.data ? 'Persisted snapshot' : saved.error ? 'Unavailable' : 'Loading'}</span></div><div className="persisted-values">{fields.slice(0, currency === 'GBP' ? 4 : 3).map(([key, label]) => <span key={key}><small>{label}</small><b>{money(get(snapshot, key), currency)}</b></span>)}</div></section>
  </section>;
}

function IndicesPage({ dark }: { dark: boolean }) {
  const live = useResource<Envelope<Oanda>>('/api/v2/analytics/providers/oanda/live');
  const saved = useResource<Envelope<Oanda>>('/api/v2/analytics/providers/oanda/snapshots');
  const accounts = useResource<Account[]>('/api/v2/analytics/accounts?provider=oanda');
  const collectionHealth = useResource<SnapshotHealth>('/api/v2/snapshots/health');
  const view = live.data?.data; const savedView = saved.data?.data; const accountRows = accounts.data ?? [];
  const latestRun = collectionHealth.data?.providers.find(provider => provider.provider.toUpperCase().includes('OANDA'));
  const liveAccounts = view?.accounts ?? [];
  const nav = comparison(liveAccounts, 'nav'); const unrealized = comparison(liveAccounts, 'unrealizedPl'); const realized = comparison(liveAccounts, 'realizedPlLifetime'); const allocation = comparison(liveAccounts, 'equityAllocationPercent');
  return <>
    <div className="analytics-toolbar"><span>Only public market context can be sent. OANDA account observations remain private.</span><button onClick={() => askAiAbout('Research global indices and official news for NAS100_USD, SPX500_USD and US30_USD. Do not assume account values.')}>Ask AI about indices</button></div>
    <DataHeading title="OANDA Practice · GBP" sub={`${view?.reportedAccounts ?? 0}/${view?.expectedAccounts ?? 8} index accounts · single live broker response · observed ${dateTime(live.data?.observedAtUtc)}`} status={live.data?.availability ?? (live.loading ? 'Loading' : 'Unavailable')} stale={!!live.data?.isStale} />
    {(live.error || saved.error || accounts.error) && <ErrorPanel error={live.error || saved.error || accounts.error} />}
      <div className="financial-card-grid six">{[['NAV', 'nav'], ['Balance', 'balance'], ['Unrealised P/L', 'unrealizedPl'], ['Lifetime realised P/L', 'realizedPlLifetime'], ['Margin used', 'marginUsed'], ['Margin available', 'marginAvailable'], ['Margin utilisation', 'marginUtilizationPercent'], ['Financing', 'financingLifetime']].map(([label, key]) => <MetricCard key={key} label={`${label} · GBP`} value={key === 'marginUtilizationPercent' ? (metric(view, key)?.value == null ? 'Not available' : `${formatAmount(metric(view, key)?.value)}%`) : money(metric(view, key)?.value, 'GBP')} note={coverageNote(metric(view, key))} tone={signedClass(key.toLowerCase().includes('pl') ? metric(view, key)?.value : null)} />)}</div>
    {view && !view.complete && <QualityBanner>The live broker response is incomplete, so the backend does not present partial account subtotals as portfolio totals.</QualityBanner>}
    {savedView && (!savedView.complete || saved.data?.availability === 'Partial') && <QualityBanner>Latest persisted run: {savedView.reportedAccounts}/{savedView.expectedAccounts} account snapshots at {dateTime(saved.data?.observedAtUtc)}. {latestRun?.safeSummary ?? saved.data?.safeMessage ?? 'This run is incomplete.'} Values from different runs are not combined. Cards and account comparison charts above use one live response at {dateTime(live.data?.observedAtUtc)}{live.data?.isStale ? ' (stale)' : live.data?.data?.complete ? ' (fresh and complete)' : ''}.</QualityBanner>}
    <section className="panel legacy-history-block featured-history"><div className="eyebrow">LEGACY DATASET · DISTINCT FROM V2 NAV</div><p>Historical stored TotalAmount is broker-recorded unrealised P/L, not NAV, balance or account return.</p><Suspense fallback={<div className="page-loading">Loading legacy history…</div>}><RealHistoryExplorer dark={dark} mode="indices" /></Suspense></section>
    <div className="financial-chart-grid"><ChartPanel title="NAV comparison by account" subtitle={`Single live OANDA response · GBP · ${dateTime(live.data?.observedAtUtc)}`}><FinancialChart kind="bar" categories={nav.categories} series={[{ name: 'NAV', values: nav.values }]} currency="GBP" height={300} dark={dark} /></ChartPanel><ChartPanel title="Unrealised P/L by account" subtitle={`Single live response · broker-reported open-position P/L · ${dateTime(live.data?.observedAtUtc)}`}><FinancialChart kind="bar" categories={unrealized.categories} series={[{ name: 'Unrealised P/L', values: unrealized.values }]} currency="GBP" height={300} dark={dark} /></ChartPanel><ChartPanel title="Lifetime realised P/L" subtitle={`Single live response · GBP · ${dateTime(live.data?.observedAtUtc)}`}><FinancialChart kind="bar" categories={realized.categories} series={[{ name: 'Realised P/L', values: realized.values }]} currency="GBP" height={300} dark={dark} /></ChartPanel><ChartPanel title="NAV allocation" subtitle="Denominator: sum of all eight NAV values in this same live response"><FinancialChart kind="pie" categories={allocation.categories} series={[{ name: 'NAV allocation', values: allocation.values }]} currency="GBP" unit="percent" height={300} dark={dark} centerLabel={view?.metrics.nav.value == null ? 'Not available' : money(view.metrics.nav.value, 'GBP')} /></ChartPanel></div>
    <section className="panel financial-table-panel"><div className="panel-heading"><div><div className="eyebrow">ACCOUNT OBSERVATIONS</div><h2>Eight index accounts</h2><p>Account table values are latest persisted observations per account and show their own timestamps. They are not summed across observation times. Margin utilisation is margin used divided by NAV.</p></div></div><div className="table-wrap"><table><thead><tr><th>Account</th><th>Balance</th><th>NAV</th><th>Unrealised P/L</th><th>Lifetime realised P/L</th><th>Margin utilisation</th><th>Financing</th><th>Positions</th><th>Observed</th></tr></thead><tbody>{accountRows.map(account => <tr key={account.accountId}><td><b>{account.accountKey}</b><small>{account.accountName}</small></td><td>{money(account.values.balance, 'GBP')}</td><td>{money(account.values.nav, 'GBP')}</td><td className={signedClass(account.values.unrealizedPl)}>{money(account.values.unrealizedPl, 'GBP')}</td><td className={signedClass(account.values.realizedPlLifetime)}>{money(account.values.realizedPlLifetime, 'GBP')}</td><td>{account.marginUtilizationPercent == null ? 'Not available' : `${formatAmount(account.marginUtilizationPercent)}%`}</td><td>{money(account.values.financingLifetime, 'GBP')}</td><td>{account.positionCount || 'No position detail'}</td><td>{dateTime(account.observedAtUtc)}{account.isStale && <StatusBadge value="Stale" stale />}</td></tr>)}</tbody></table></div><p className="data-footnote">The analytics API does not currently return individual OANDA open trade rows. Position counts and the provider’s aggregate open-position value are shown only where available.</p></section>
    <V2HistoryPanel provider="oanda" dark={dark} title="V2 account NAV history" metric="nav" />
  </>;
}

function CryptoPage({ dark }: { dark: boolean }) {
  const saved = useResource<Envelope<Alpaca>>('/api/v2/analytics/providers/alpaca/snapshots');
  const allocation = useResource<{ currency: string; basis: string; accountEquity: number | null; cash: number | null; cashAllocationPercent: number | null; positions: Position[] }>('/api/v2/analytics/allocations/alpaca');
  const data = saved.data?.data; const positions = data?.positions ?? [];
  const labels = [...positions.map(position => position.symbol), 'Cash'];
  const marketValues = positions.map(position => position.marketValue);
  const marketTotal = marketValues.every(value => value != null) ? marketValues.reduce<number>((sum, value) => sum + (value ?? 0), 0) : null;
  const cash = data?.cash ?? null;
  const [allocationMode, setAllocationMode] = useState<'positions' | 'equity'>('positions');
  const positionTotal = marketValues.every(value => value != null) ? marketValues.reduce<number>((sum, value) => sum + (value ?? 0), 0) : null;
  const allocationValues = allocationMode === 'positions'
    ? positions.map(position => position.marketValue == null || !positionTotal ? null : position.marketValue / positionTotal * 100)
    : [...positions.map(position => position.allocationOfEquityPercent), data?.cashAllocationPercent ?? null];
  const allocationLabels = allocationMode === 'positions' ? positions.map(position => position.symbol) : labels;
  const allocationTotal = allocationMode === 'positions' ? positionTotal : data?.equity ?? null;
  return <>
    <div className="analytics-toolbar"><span>Only public instrument context can be sent; position quantities and portfolio values remain private.</span><button onClick={() => askAiAbout('Research Bitcoin and cryptocurrency markets using official public sources. Do not use or request my private positions or portfolio values.')}>Ask AI about crypto markets</button></div>
    <DataHeading title="Crypto Demo · Alpaca Paper · USD" sub={`Persisted broker snapshot · observed ${dateTime(saved.data?.observedAtUtc)}`} status={saved.data?.availability ?? (saved.loading ? 'Loading' : 'Unavailable')} stale={!!saved.data?.isStale} />
    {saved.error && <ErrorPanel error={saved.error} />}
    {data && <section className="data-quality-panel reconciliation-panel"><b>Financial reconciliation</b><ReconciliationMessage difference={data.equityComponentReconciliationDifference} currency="USD" label="Equity versus cash and positions" reconciles={data.equityComponentsReconcile} /><ReconciliationMessage difference={data.positionValueReconciliationDifference} currency="USD" label="Broker position value versus summed positions" reconciles={data.positionValueReconciles} /><span>Broker-reported figures remain unchanged; exact differences are shown as returned.</span></section>}
    {data?.positions.some(position => !position.economicReturnVerified) && <QualityBanner>Economic return is Not available or Unverified for positions with zero or unverified cost basis. Broker-reported unrealised P/L remains visible as a separate metric.</QualityBanner>}
    <div className="financial-card-grid six">{[['Account equity', data?.equity], ['Cash balance', data?.cash], ['Position market value', data?.summedPositionMarketValue], ['Buying power', data?.buyingPower], ['Broker unrealised P/L', data?.brokerUnrealizedPl], ['Open positions', positions.length]].map(([label, value]) => <MetricCard key={String(label)} label={`${label}${label === 'Open positions' ? '' : ' · USD'}`} value={label === 'Open positions' ? formatAmount(Number(value), 0) : money(value as number | null, 'USD')} tone={String(label).includes('P/L') ? signedClass(value as number | null) : 'neutral'} />)}</div>
    <section className="panel legacy-history-block featured-history"><div className="eyebrow">LEGACY CRYPTO HISTORY · DISTINCT FROM V2 EQUITY</div><p>Stored unrealised P/L observations are shown as recorded; they are not account equity, NAV or total return.</p><Suspense fallback={<div className="page-loading">Loading legacy crypto history…</div>}><RealHistoryExplorer dark={dark} mode="crypto" /></Suspense></section>
    <div className="crypto-position-layout">
      <section className="panel financial-table-panel crypto-position-panel"><div className="panel-heading"><div><div className="eyebrow">CRYPTO DEMO POSITIONS</div><h2>{positions.length} open positions</h2><p>Live position fields from the latest saved broker snapshot.</p></div></div><div className="table-wrap"><table><thead><tr><th>Symbol</th><th>Quantity</th><th>Current price</th><th>Market value</th><th>Cost basis</th><th>Average entry</th><th>Broker unrealised P/L</th><th>Allocation</th><th>Economic return</th></tr></thead><tbody>{positions.map(position => <tr key={position.symbol}><td><b>{position.symbol}</b></td><td>{formatAmount(position.quantity, 8)}</td><td>{money(position.currentPrice, 'USD')}</td><td>{money(position.marketValue, 'USD')}</td><td>{money(position.costBasis, 'USD')}</td><td>{money(position.averageEntryPrice, 'USD')}</td><td className={signedClass(position.brokerUnrealizedPl)}>{money(position.brokerUnrealizedPl, 'USD')}</td><td>{position.allocationOfEquityPercent == null ? 'Not available' : `${formatAmount(position.allocationOfEquityPercent)}%`}</td><td>{position.economicReturnVerified ? 'Verified' : 'Unverified'}</td></tr>)}</tbody></table></div><p className="data-footnote">Position values come from broker snapshots. Historical USDTUSD remains in the history explorer and is not treated as an open position.</p></section>
      <ChartPanel title="Portfolio allocation" subtitle={allocationMode === 'positions' ? 'Position only · excludes cash · denominator is total open position market value.' : 'Account equity · includes cash · denominator is broker reported equity.'}><div className="allocation-mode" role="group" aria-label="Allocation denominator"><button className={allocationMode === 'positions' ? 'selected' : ''} onClick={() => setAllocationMode('positions')}>Positions only</button><button className={allocationMode === 'equity' ? 'selected' : ''} onClick={() => setAllocationMode('equity')}>Account equity</button></div><FinancialChart kind="pie" categories={allocationLabels} series={[{ name: 'Allocation', values: allocationValues }]} currency="USD" unit="percent" height={340} dark={dark} centerLabel={allocationTotal == null ? 'Not available' : money(allocationTotal, 'USD')} /></ChartPanel>
    </div>
    <div className="financial-chart-grid"><ChartPanel title="Position market value" subtitle="Current positions · USD"><FinancialChart kind="bar" categories={positions.map(position => position.symbol)} series={[{ name: 'Market value', values: marketValues }]} currency="USD" height={300} dark={dark} /></ChartPanel><ChartPanel title="Cash versus invested market value" subtitle="Cash and summed open position values · USD"><FinancialChart kind="bar" categories={['Cash', 'Open positions']} series={[{ name: 'Account components', values: [cash, marketTotal] }]} currency="USD" height={300} dark={dark} /></ChartPanel></div>
    <V2HistoryPanel provider="alpaca" dark={dark} title="V2 account equity history" metric="equity" />
    {allocation.error && <div className="data-footnote">Allocation endpoint unavailable: {allocation.error}</div>}
  </>;
}

function HistoricalPage({ dark }: { dark: boolean }) {
  return <>
    <div className="analytics-toolbar"><span>Passes selected public symbols and dates only; stored financial observations are not sent.</span><button onClick={() => askAiAbout('Help explain the historical period I am reviewing. Ask me for public instrument identifiers and a date range; do not assume or request private portfolio observations.')}>Ask AI about historical performance</button></div>
    <section className="panel dataset-separation"><b>Two separate datasets</b><span>Legacy history contains stored unrealised P/L observations. V2 history contains persisted account or position metrics from hourly broker snapshots. These are never joined into a continuous series.</span></section>
    <section className="panel legacy-history-block"><div className="eyebrow">A · LEGACY HISTORICAL UNREALISED P/L</div><p>Provider switching, instruments, automatic aggregation, quick ranges and custom date controls are available below.</p><Suspense fallback={<div className="page-loading">Loading legacy performance…</div>}><RealHistoryExplorer dark={dark} /></Suspense></section>
    <V2HistoryPanel provider="oanda" dark={dark} title="B · V2 persisted account history" metric="nav" />
  </>;
}

function PortfolioPage({ dark }: { dark: boolean }) {
  const [provider, setProvider] = useState<'oanda' | 'alpaca'>('oanda');
  const currency: CurrencyCode = provider === 'oanda' ? 'GBP' : 'USD';
  const [metric, setMetric] = useState(defaultPortfolioMetric(provider));
  useEffect(() => setMetric(defaultPortfolioMetric(provider)), [provider]);
  const accounts = useResource<Account[]>(`/api/v2/analytics/accounts?provider=${provider}`);
  const history = useResource<History>(historyQuery(provider, metric, '', ''));
  const allocations = useResource<{ accountEquity: number | null; cash: number | null; cashAllocationPercent: number | null; positions: Position[] }>('/api/v2/analytics/allocations/alpaca');
  const values = history.data?.history.points ?? [];
  const histSeries: ChartSeries[] = [{ name: `${provider === 'oanda' ? 'OANDA' : 'Alpaca'} ${metric}`, values: values.map(point => point.value) }];
  const categories = values.map(point => dateTime(point.observedAtUtc));
  return <>
    <div className="provider-switch panel" role="group" aria-label="Analysis provider"><button className={provider === 'oanda' ? 'selected' : ''} onClick={() => setProvider('oanda')}>OANDA · GBP</button><button className={provider === 'alpaca' ? 'selected' : ''} onClick={() => setProvider('alpaca')}>Alpaca · USD</button></div>
    <div className="analytics-toolbar"><span>Context carries provider, metric and date controls only; private observations are never attached.</span><button onClick={() => askAiAbout(`Portfolio Analysis page context: ${provider.toUpperCase()}, ${currency}, metric ${metric}. Explain metric definitions and limitations only; no account values or observations are included.`)}>Ask AI about this analysis</button></div>
    <section className="panel portfolio-analysis"><header><div><div className="eyebrow">{provider === 'oanda' ? 'OANDA PRACTICE · GBP' : 'CRYPTO DEMO · ALPACA PAPER · USD'}</div><h2>Portfolio analysis</h2><p>Observed snapshot changes are not verified investment returns because cash flows and external deposits are not fully known.</p></div><label>Metric<select value={metric} onChange={event => setMetric(event.target.value)}>{(provider === 'oanda' ? oandaFields : alpacaFields).map(([key, label]) => <option key={key} value={key}>{label}</option>)}</select></label></header>
      <div className="financial-card-grid"><MetricCard label="Latest observed value" value={money(values.at(-1)?.value, currency)} /><MetricCard label="Observed change" value={money(values.at(-1)?.observedChange, currency)} tone={signedClass(values.at(-1)?.observedChange)} note="Adjacent persisted observation difference; not a return."/><MetricCard label="Latest drawdown" value={values.at(-1)?.drawdownPercent == null ? 'Not available' : `${formatAmount(values.at(-1)?.drawdownPercent)}%`} tone={signedClass(values.at(-1)?.drawdownPercent)} note={history.data?.history.drawdownAvailable ? 'Observed equity/NAV drawdown' : 'Insufficient eligible observations'} /><MetricCard label="Observation coverage" value={values.length ? `${values.at(-1)?.observedAccounts}/${values.at(-1)?.expectedAccounts}` : 'Not available'} note="Expected provider accounts at latest observation" /></div>
      {history.data?.history.latestObservationStale && <QualityBanner>Latest financial history observation is stale.</QualityBanner>}
      {history.data && <ChartPanel title={`${metricLabel(metric)} history`} subtitle={`${values.length} observations · ${date(history.data.history.earliestAtUtc)} to ${date(history.data.history.latestAtUtc)} · ${currency}`}><FinancialChart kind="line" categories={categories} timeValues={values.map(point => point.observedAtUtc)} series={histSeries} currency={currency} dark={dark} /></ChartPanel>}
      {(history.error || accounts.error) && <ErrorPanel error={history.error || accounts.error} />}
      <section className="panel financial-table-panel"><div className="panel-heading"><div><div className="eyebrow">CURRENT ACCOUNT COMPARISON</div><h2>{provider === 'oanda' ? 'NAV allocation denominator: sum of eight same-run NAV observations' : 'Crypto allocation denominator: broker-reported account equity'}</h2></div></div><div className="table-wrap"><table><thead><tr><th>Account</th><th>{metricLabel(metric)}</th><th>Allocation / margin utilisation</th><th>Snapshot status</th><th>Observed</th></tr></thead><tbody>{accounts.data?.map(account => { const value = account.values[metric]; return <tr key={account.accountId}><td><b>{account.accountKey}</b><small>{account.accountName}</small></td><td>{money(value, currency)}</td><td>{provider === 'oanda' ? (account.equityAllocationPercent == null ? 'Allocation not available' : `NAV ${formatAmount(account.equityAllocationPercent)}%`) + ` · margin ${account.marginUtilizationPercent == null ? 'Not available' : `${formatAmount(account.marginUtilizationPercent)}%`}` : account.positionCount ? `${account.positionCount} positions` : 'Not available'}</td><td><StatusBadge value={account.collectionStatus} stale={account.isStale || account.hasMissingFields}/></td><td>{dateTime(account.observedAtUtc)}</td></tr>; })}</tbody></table></div></section>
      {provider === 'alpaca' && allocations.data && <section className="panel compact-note"><b>Crypto allocation basis</b><span>Cash allocation {allocations.data.cashAllocationPercent == null ? 'Not available' : `${formatAmount(allocations.data.cashAllocationPercent)}%`}; position allocation percentages use account equity. {allocations.data.positions.some(position => !position.economicReturnVerified) ? 'Economic returns remain unverified for one or more positions.' : ''}</span></section>}
      <small className="data-footnote">{history.data?.limitations}</small>
    </section>
  </>;
}

function V2HistoryPanel({ provider: initialProvider, dark, title, metric: initialMetric }: { provider: 'oanda' | 'alpaca'; dark: boolean; title: string; metric: string }) {
  const [provider, setProvider] = useState<'oanda' | 'alpaca'>(initialProvider);
  const [metric, setMetric] = useState(initialMetric);
  const [start, setStart] = useState(''); const [end, setEnd] = useState(''); const [range, setRange] = useState('all');
  const [accountId, setAccountId] = useState(''); const [symbol, setSymbol] = useState(''); const [response, setResponse] = useState<History | null>(null); const [loading, setLoading] = useState(false); const [error, setError] = useState('');
  const accounts = useResource<Account[]>(`/api/v2/analytics/accounts?provider=${provider}`);
  const alpaca = useResource<Envelope<Alpaca>>('/api/v2/analytics/providers/alpaca/snapshots');
  const positions = alpaca.data?.data?.positions ?? [];
  const metrics: [string, string][] = provider === 'oanda' ? oandaFields : [...alpacaFields, ['marketValue', 'Position market value'], ['unrealizedPl', 'Position unrealised P/L'], ['quantity', 'Position quantity'], ['currentPrice', 'Current price'], ['realizedPlLifetime', 'Position lifetime realised P/L']];
  const positionMetric = positionsMetric(metric);
  useEffect(() => { setMetric(provider === 'oanda' ? 'nav' : 'equity'); setAccountId(''); setSymbol(''); }, [provider]);
  useEffect(() => {
    if (positionMetric && !symbol) { setLoading(false); setResponse(null); setError(''); return; }
    const controller = new AbortController(); setLoading(true); setError(''); setResponse(null);
    getHistoryJson<History>(historyQuery(provider, metric, start, end, accountId ? Number(accountId) : null, positionMetric ? symbol || undefined : undefined), controller.signal)
      .then(setResponse).catch(reason => { if (!controller.signal.aborted) setError(reason instanceof Error ? reason.message : 'V2 financial history is unavailable.'); })
      .finally(() => { if (!controller.signal.aborted) setLoading(false); });
    return () => controller.abort();
  }, [provider, metric, start, end, accountId, symbol, positionMetric]);
  const applyRange = (days: number | null) => { setRange(days == null ? 'all' : String(days)); if (days == null) { setStart(''); setEnd(''); return; } const to = new Date(); const from = new Date(to); from.setDate(from.getDate() - days + 1); const fmt = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`; setStart(fmt(from)); setEnd(fmt(to)); };
  const points = response?.history.points ?? []; const currency: CurrencyCode = provider === 'oanda' ? 'GBP' : 'USD';
  return <section className="panel v2-history-panel"><div className="panel-heading"><div><div className="eyebrow">V2 BROKER SNAPSHOTS · DISTINCT FINANCIAL DATASET</div><h2>{title}</h2><p>First available observation: {date(response?.history.earliestAtUtc)} · {currency} · collection timestamps are UTC.</p></div></div>
    <div className="v2-history-controls"><label>Provider<select value={provider} onChange={event => setProvider(event.target.value as 'oanda' | 'alpaca')}><option value="oanda">OANDA · GBP</option><option value="alpaca">Alpaca · USD</option></select></label><label>Metric<select value={metric} onChange={event => setMetric(event.target.value)}>{metrics.map(([key, label]) => <option key={key} value={key}>{label}</option>)}</select></label>{provider === 'oanda' && <label>Account<select value={accountId} onChange={event => setAccountId(event.target.value)}><option value="">Portfolio aggregate</option>{accounts.data?.map(account => <option key={account.accountId} value={account.accountId}>{account.accountKey}</option>)}</select></label>}{positionMetric && <label>Instrument<select value={symbol} onChange={event => setSymbol(event.target.value)}><option value="">Select a position</option>{positions.map(position => <option key={position.symbol} value={position.symbol}>{position.symbol}</option>)}</select></label>}
      <div className="range-switch" role="group" aria-label="V2 snapshot range">{[[1, 'Today'], [7, '7 days'], [30, '30 days'], [90, '90 days'], [365, '12 months'], [null, 'All time']].map(([days, label]) => <button type="button" key={String(label)} className={range === (days == null ? 'all' : String(days)) ? 'selected' : ''} onClick={() => applyRange(days == null ? null : Number(days))}>{label}</button>)}</div><label>From<input type="date" value={start} onChange={event => { setStart(event.target.value); setRange('custom'); }} /></label><label>To<input type="date" value={end} onChange={event => { setEnd(event.target.value); setRange('custom'); }} /></label>
    </div>
    {positionMetric && !symbol && <div className="empty-state">Choose a position to view its V2 metric history.</div>}{loading && <div className="loading-inline">Loading authenticated V2 snapshot history…</div>}{error && <ErrorPanel error={error} />}
    {!loading && response && points.length === 0 && <div className="empty-state">No V2 observations exist for this metric and range. No earlier values are inferred.</div>}
    {!loading && response && points.length > 0 && <><FinancialChart kind="line" categories={points.map(point => dateTime(point.observedAtUtc))} timeValues={points.map(point => point.observedAtUtc)} series={[{ name: `${provider.toUpperCase()} ${metric}`, values: points.map(point => point.value) }]} currency={currency} dark={dark} /><div className="chart-foot"><span>{points.length} observed points · {response.history.missingHourlyBuckets.toLocaleString('en-GB')} missing hourly buckets · latest {dateTime(response.history.latestAtUtc)}</span><span>{response.history.latestObservationStale ? 'Latest observation is stale.' : 'Latest observation is current.'} {response.history.drawdownAvailable ? 'Drawdown available.' : 'Drawdown requires additional eligible observations.'}</span></div><p className="data-footnote">{response.limitations} Observed change is not a verified investment return; cash flows are not established.</p></>}
  </section>;
}

function comparison<T extends { accountKey: string; values: Record<string, number | null>; equityAllocationPercent: number | null }>(accounts: T[], metric: string) { return { categories: accounts.map(account => account.accountKey), values: accounts.map(account => metric === 'equityAllocationPercent' ? account.equityAllocationPercent : account.values[metric] ?? null) }; }
function metric(view: Oanda | null | undefined, key: string) { return view?.metrics[key]; }
function coverageNote(item?: Coverage) { return item ? `${item.observedCount}/${item.expectedCount} accounts${item.complete ? ' · complete' : ' · partial'}` : undefined; }
function metricLabel(metric: string) { return [...oandaFields, ...alpacaFields].find(item => item[0] === metric)?.[1] ?? metric; }

function MetricCard({ label, value, note, tone = 'neutral' }: { label: string; value: string; note?: string; tone?: string }) { return <article className="panel analytics-metric"><small>{label}</small><b className={tone}>{value}</b>{note && <span>{note}</span>}</article>; }
function StatusBadge({ value, stale = false }: { value: string; stale?: boolean }) { const warning = stale || /partial|stale|warning|unavailable|failed/i.test(value); return <span className={`analytics-status ${warning ? 'warning' : /available|success|healthy|operating/i.test(value) ? 'success' : ''}`}>{stale ? 'Stale · ' : ''}{value}</span>; }
function DataHeading({ title, sub, status, stale }: { title: string; sub: string; status: string; stale: boolean }) { return <div className="data-heading panel"><div><h2>{title}</h2><p>{sub}</p></div><StatusBadge value={status} stale={stale} /></div>; }
function QualityBanner({ children }: { children: ReactNode }) { return <div className="data-quality-panel quality-banner"><b>Financial data quality</b><span>{children}</span></div>; }
function ReconciliationMessage({ difference, currency, label, reconciles }: { difference: number | null; currency: CurrencyCode; label: string; reconciles: boolean | null }) {
  if (difference == null) return <span>{label}: unavailable because required values are missing.</span>;
  const isRoundingLevel = Math.abs(difference) <= 0.01;
  const symbol = currency === 'GBP' ? '£' : 'US$';
  const exactDifference = difference === 0 ? `${symbol}0.00` : `${difference < 0 ? '−' : ''}${symbol}${Math.abs(difference).toString()}`;
  return <span className={isRoundingLevel ? 'reconciliation-rounding' : 'reconciliation-material'}>{label}: {isRoundingLevel ? 'rounding-level difference' : 'material discrepancy'} {exactDifference}{reconciles === false && isRoundingLevel ? ' (strict reconciliation flag remains false)' : ''}.</span>;
}
function ErrorPanel({ error }: { error: string }) { return <div className="analytics-error" role="alert"><b>Analytics data unavailable</b><span>{error}</span></div>; }
function ChartPanel({ title, subtitle, children }: { title: string; subtitle?: string; children: ReactNode }) { return <section className="panel financial-chart-panel"><div className="panel-heading"><div><div className="eyebrow">FINANCIAL ANALYTICS</div><h2>{title}</h2>{subtitle && <p>{subtitle}</p>}</div></div>{children}</section>; }

