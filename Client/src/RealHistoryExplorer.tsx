import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import * as echarts from 'echarts/core';
import type { ECharts } from 'echarts/core';
import { LineChart } from 'echarts/charts';
import { DataZoomComponent, GridComponent, LegendComponent, TooltipComponent } from 'echarts/components';
import { CanvasRenderer } from 'echarts/renderers';
import { getHistoryJson } from './api/client';
import { filterHistoricalInstruments } from './historyFilters';
import { askAiAbout } from './aiContext';

echarts.use([LineChart, DataZoomComponent, GridComponent, LegendComponent, TooltipComponent, CanvasRenderer]);

type Grain = 'auto' | 'hourly' | 'daily' | 'weekly' | 'monthly' | 'yearly';
type Mode = 'indices' | 'crypto';
type Instrument = { symbol: string; displayName: string; recordCount: number; earliestRecorded: string | null; latestRecorded: string | null; latestValue: number | null; minimumValue: number | null; maximumValue: number | null };
type Summary = { provider: string; source: string; metricDefinition: string; currencyCode: string | null; timestampSemantics: string; recordCount: number; earliestRecorded: string | null; latestRecorded: string | null; instrumentCount: number; instruments: Instrument[]; dataQualityNote: string };
type ApiSeries = { symbol: string; displayName: string; sourceRecordCount: number; returnedPointCount: number; missingCalendarBuckets: number; earliestRecorded: string | null; latestRecorded: string | null; latestValue: number | null; minimumValue: number | null; maximumValue: number | null; points: { timestamp: string; value: number; sourceRowsInBucket: number }[] };
type SeriesResponse = { provider: string; source: string; metricDefinition: string; currencyCode: string | null; timestampSemantics: string; aggregation: string; requestedStart: string | null; requestedEnd: string | null; sourceRecordCount: number; returnedPointCount: number; duplicateBuckets: number; missingCalendarBuckets: number; sqlQueryMilliseconds: number; series: ApiSeries[]; dataQualityNote: string };
type ChartSeries = { id: string; label: string; symbol: string; pointCount: number; points: [string, number][]; duplicates: number };
const grains: Grain[] = ['auto', 'hourly', 'daily', 'weekly', 'monthly', 'yearly'];
const rangePresets: { days: number | null; label: string }[] = [
  { days: 1, label: 'Today' }, { days: 7, label: '7 days' }, { days: 30, label: '30 days' },
  { days: 90, label: '90 days' }, { days: 365, label: '12 months' }, { days: null, label: 'All time' },
];
const colours = ['#3b6fea', '#16a085', '#8b6bd6', '#d28d37', '#d45d6a', '#39a5bb', '#73944b', '#bd6ab2', '#68788b'];
const endpoint = (mode: Mode) => `/api/v2/history/${mode}/`;
const labels = (mode: Mode, s: ChartSeries) => mode === 'indices' ? `${s.label} · ${s.symbol}` : `${s.label} · ${s.symbol}`;
const dateOnly = (stamp: string | null) => stamp ? stamp.slice(0, 10) : '—';
const pointMillis = (stamp: string) => new Date(stamp.slice(0, 23)).getTime();
const valueText = (value: number | null | undefined) => value == null ? '—' : value.toLocaleString('en-GB', { maximumFractionDigits: 2 });

export function StoredChart({ selected, grain, dark, onRender, onReset }: { selected: ChartSeries[]; grain: Grain; dark: boolean; onRender: (ms: number) => void; onReset: (reset: () => void) => void }) {
  const host = useRef<HTMLDivElement>(null);
  const chart = useRef<ECharts | null>(null);
  const reset = useCallback(() => chart.current?.dispatchAction({ type: 'dataZoom', start: 0, end: 100 }), []);
  useEffect(() => {
    if (!host.current) return;
    chart.current = echarts.init(host.current);
    const observer = new ResizeObserver(() => chart.current?.resize());
    observer.observe(host.current);
    onReset(reset);
    return () => { observer.disconnect(); chart.current?.dispose(); chart.current = null; };
  }, [onReset, reset]);
  const option = useMemo(() => {
    const axis = dark ? '#aebbcf' : '#65738a';
    const gapThreshold = ({ auto: 36, hourly: 3, daily: 36, weekly: 24 * 9, monthly: 24 * 45, yearly: 24 * 550 } as const)[grain] * 60 * 60 * 1000;
    const withGaps = (points: [string, number][]) => {
      const result: ([number, number | null])[] = [];
      let previous = 0;
      for (const [time, value] of points) {
        const current = pointMillis(time);
        if (previous && current - previous > gapThreshold) result.push([previous + gapThreshold, null]);
        result.push([current, value]);
        previous = current;
      }
      return result;
    };
    return {
      animation: false,
      grid: { left: 24, right: 20, top: 18, bottom: 60, containLabel: true },
      tooltip: { trigger: 'axis', axisPointer: { type: 'cross', snap: false, lineStyle: { color: dark ? '#b7c5d8' : '#475569', width: 1, type: 'dashed' } }, backgroundColor: dark ? '#1b2635' : '#fff', borderColor: dark ? '#344257' : '#e1e6ee', textStyle: { color: dark ? '#e8eef5' : '#253246', fontSize: 12 }, valueFormatter: (v: unknown) => v == null ? 'No observation' : valueText(Number(v)) },
      axisPointer: { link: [{ xAxisIndex: 'all' }], label: { backgroundColor: dark ? '#253244' : '#334155' } },
      legend: { type: 'scroll', bottom: 0, icon: 'circle', itemWidth: 9, textStyle: { color: axis, fontSize: 12 }, selectedMode: true },
      xAxis: { type: 'time', axisLine: { lineStyle: { color: dark ? '#344155' : '#e6eaf0' } }, axisLabel: { color: axis, hideOverlap: true, fontSize: 12 }, splitLine: { show: false } },
      yAxis: { type: 'value', scale: true, axisLabel: { color: axis, fontSize: 12, formatter: (v: number) => Math.abs(v) >= 1000 ? (v / 1000).toFixed(0) + 'k' : String(v) }, splitLine: { lineStyle: { color: dark ? '#263244' : '#edf0f4' } }, axisLine: { show: true, lineStyle: { color: dark ? '#526176' : '#aeb8c6' } } },
      dataZoom: [
        { type: 'inside', zoomOnMouseWheel: true, moveOnMouseMove: true },
        { type: 'slider', height: 12, bottom: 28, borderColor: 'transparent', backgroundColor: dark ? '#253244' : '#f0f2f6', fillerColor: dark ? 'rgba(91,144,255,.23)' : 'rgba(59,111,234,.13)', handleStyle: { color: dark ? '#819fcf' : '#6384d9' }, textStyle: { color: axis } },
      ],
      series: selected.map((s, i) => ({ name: labels('indices', s), type: 'line', showSymbol: false, connectNulls: false, sampling: 'lttb', data: withGaps(s.points), lineStyle: { width: 1.8, color: colours[i % colours.length] }, itemStyle: { color: colours[i % colours.length] }, emphasis: { focus: 'series' as const }, ...(i === 0 ? { markLine: { silent: true, symbol: 'none', lineStyle: { color: dark ? '#cbd5e1' : '#334155', width: 1.6 }, label: { show: true, formatter: 'Zero', color: dark ? '#f1f5f9' : '#334155', fontSize: 12 }, data: [{ yAxis: 0 }] } } : {}) })),
    };
  }, [selected, grain, dark]);
  useEffect(() => {
    if (!chart.current) return;
    const start = performance.now();
    chart.current.setOption(option, true);
    onRender(performance.now() - start);
  }, [option, onRender]);
  return <div ref={host} className="chart-host stored-chart" role="img" aria-label="Database-backed historical unrealised profit and loss snapshots. Currency and timezone limitations are shown below." />;
}

export function RealHistoryExplorer({ dark, mode: forcedMode }: { dark: boolean; mode?: Mode }) {
  const [mode, setMode] = useState<Mode>(forcedMode ?? 'indices');
  const [summary, setSummary] = useState<Summary | null>(null);
  const [response, setResponse] = useState<SeriesResponse | null>(null);
  const [selected, setSelected] = useState<string[]>([]);
  const [grain, setGrain] = useState<Grain>('auto');
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const [excludeBitcoin, setExcludeBitcoin] = useState(false);
  const [loadingSummary, setLoadingSummary] = useState(true);
  const [loadingSeries, setLoadingSeries] = useState(false);
  const [error, setError] = useState('');
  const [renderMs, setRenderMs] = useState(0);
  const [resetChart, setResetChart] = useState<() => void>(() => () => undefined);
  const chartPanel = useRef<HTMLElement>(null);
  const onRender = useCallback((ms: number) => setRenderMs(ms), []);
  const onReset = useCallback((reset: () => void) => setResetChart(() => reset), []);
  const available = useMemo(() => summary?.instruments ?? [], [summary]);
  const selectedAvailable = useMemo(() => filterHistoricalInstruments(available, selected, excludeBitcoin), [available, selected, excludeBitcoin]);
  const series: ChartSeries[] = useMemo(() => (response?.series ?? []).map(s => ({ id: s.symbol, label: s.displayName, symbol: s.symbol, pointCount: s.returnedPointCount, points: s.points.map(p => [p.timestamp, p.value]), duplicates: s.points.reduce((n, p) => n + p.sourceRowsInBucket - 1, 0) })), [response]);
  const seriesBySymbol = useMemo(() => new Map(series.map(s => [s.symbol, s])), [series]);

  useEffect(() => { if (forcedMode) setMode(forcedMode); }, [forcedMode]);
  useEffect(() => {
    const controller = new AbortController();
    setLoadingSummary(true); setSummary(null); setResponse(null); setSelected([]); setError('');
    getHistoryJson<Summary>(endpoint(mode) + 'summary', controller.signal).then(data => {
      setSummary(data); setSelected(data.instruments.map(item => item.symbol));
    }).catch(err => { if (!controller.signal.aborted) setError(err instanceof Error ? err.message : 'Historical summary could not be loaded.'); })
      .finally(() => { if (!controller.signal.aborted) setLoadingSummary(false); });
    return () => controller.abort();
  }, [mode]);
  useEffect(() => {
    if (!summary || selectedAvailable.length === 0) { setResponse(null); setLoadingSeries(false); return; }
    const controller = new AbortController();
    setLoadingSeries(true); setError(''); setResponse(null);
    const query = new URLSearchParams({ aggregation: grain, symbols: selectedAvailable.map(item => item.symbol).join(','), limit: '120000' });
    if (selectedAvailable.length === available.length) query.delete('symbols');
    if (from) query.set('start', from);
    if (to) query.set('end', to);
    getHistoryJson<SeriesResponse>(endpoint(mode) + `series?${query}`, controller.signal).then(setResponse)
      .catch(err => { if (!controller.signal.aborted) { setError(err instanceof Error ? err.message : 'Historical series could not be loaded.'); setResponse(null); } })
      .finally(() => { if (!controller.signal.aborted) setLoadingSeries(false); });
    return () => controller.abort();
  }, [mode, summary, selectedAvailable, grain, from, to]);
  const toggle = (symbol: string) => setSelected(old => old.includes(symbol) ? old.filter(item => item !== symbol) : [...old, symbol]);
  const allSelected = selected.length === available.length;
  const chooseAll = () => setSelected(allSelected ? [] : available.map(item => item.symbol));
  const exportCsv = () => {
    if (!series.length) return;
    const rows = [['Provider', 'Symbol', 'Display name', 'Timestamp (timezone unknown)', 'Stored TotalAmount', 'Source rows in bucket', 'Currency (unverified)']];
    for (const line of series) for (const [timestamp, value] of line.points) {
      const p = response?.series.find(item => item.symbol === line.symbol)?.points.find(item => item.timestamp === timestamp);
      rows.push([response?.provider ?? '', line.symbol, line.label, timestamp, String(value), String(p?.sourceRowsInBucket ?? 1), '']);
    }
    const csv = rows.map(row => row.map(value => `"${value.replaceAll('"', '""')}"`).join(',')).join('\r\n');
    const link = document.createElement('a'); link.href = URL.createObjectURL(new Blob([csv], { type: 'text/csv;charset=utf-8' })); link.download = `marketpilot-${mode}-${grain}-history.csv`; link.click(); URL.revokeObjectURL(link.href);
  };
  const onFullscreen = async () => {
    if (!chartPanel.current) return;
    if (!document.fullscreenElement) await chartPanel.current.requestFullscreen?.();
    else await document.exitFullscreen?.();
  };

  const isCrypto = mode === 'crypto';
  const ranges = series.flatMap(item => item.points.map(point => point[0]));
  const latestDate = ranges.length ? ranges.reduce((max, item) => item > max ? item : max, '') : '';
  const latestLabel = (s: Instrument) => {
    const item = seriesBySymbol.get(s.symbol);
    if (response) return item?.points.at(-1)?.[1] ?? null;
    return s.latestValue;
  };
  const viewTitle = isCrypto ? 'Cryptocurrency historical performance' : 'Market indices historical performance';
  const setPresetRange = (days: number | null) => {
    if (days === null) { setFrom(''); setTo(''); return; }
    const end = new Date(); const start = new Date(end); start.setDate(start.getDate() - (days - 1));
    const fmt = (date: Date) => `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;
    setFrom(fmt(start)); setTo(fmt(end));
  };

  return <>
    {!forcedMode && <div className="range-switch real-provider-switch" role="group" aria-label="Historical provider"><button className={mode === 'indices' ? 'selected' : ''} onClick={() => setMode('indices')}>OANDA indices</button><button className={mode === 'crypto' ? 'selected' : ''} onClick={() => setMode('crypto')}>Alpaca crypto</button></div>}
    {loadingSummary && <section className="panel page-loading" role="status" aria-live="polite">Loading instrument coverage from the authenticated local database API…</section>}
    {!!error && !summary && <section className="panel local-error"><h2>{error.includes('locked') ? 'Private history is locked' : 'Historical data unavailable'}</h2><p>{error}</p><button onClick={() => window.dispatchEvent(new CustomEvent('marketpilot-auth-required'))}>Enter or update access token</button></section>}
    {summary && !error && <>
      <div className="crypto-live-summary panel"><div><div className="eyebrow">{isCrypto ? 'ALPACA PAPER · CRYPTO DEMO' : 'OANDA PRACTICE · MARKET INDICES'}</div><h2>{viewTitle}</h2><p>{summary.source} · read-only local database API</p></div><div className="crypto-health"><b>{summary.recordCount.toLocaleString('en-GB')} stored observations · {summary.instrumentCount} instruments</b><small>Latest recorded {dateOnly(summary.latestRecorded)} · currency unverified for historical rows</small></div></div>
      <div className="page-summary crypto-summary"><article className="panel stat-card"><small>Historical instruments</small><b>{summary.instrumentCount}</b><span className="stat-note">{isCrypto ? 'Includes USDTUSD historical series' : 'Eight separate index accounts'}</span></article><article className="panel stat-card"><small>Source records</small><b>{(response?.sourceRecordCount ?? summary.recordCount).toLocaleString('en-GB')}</b><span className="stat-note">{response ? 'Rows in the selected result' : 'Historical source records'}</span></article><article className="panel stat-card" aria-live="polite"><small>Visible observations</small><b>{loadingSeries ? 'Loading…' : error ? 'Unavailable' : response ? response.returnedPointCount.toLocaleString('en-GB') : selectedAvailable.length ? 'No result' : '—'}</b><span className="stat-note">{loadingSeries ? 'Querying the selected range and aggregation' : error ? 'History query failed' : response ? 'After server-side resampling' : 'No query result yet'}</span></article><article className="panel stat-card" aria-live="polite"><small>Rows consolidated by interval</small><b>{loadingSeries ? 'Loading…' : error ? 'Unavailable' : response ? response.duplicateBuckets.toLocaleString('en-GB') : selectedAvailable.length ? 'No result' : '—'}</b><span className="stat-note">{loadingSeries ? 'Waiting for the selected history query' : error ? 'History query failed' : response ? 'Newest observation retained per instrument and bucket' : 'No query result yet'}</span></article></div>
      <details className="panel compact-note history-limit-details"><summary>Metric details · stored TotalAmount is unrealised P/L, not NAV, balance or total return</summary><span>{summary.metricDefinition} {summary.timestampSemantics} {summary.dataQualityNote}</span></details>
      {isCrypto && <section className="panel compact-note"><b>Symbol reconciliation</b><span>The single AAVEUSD row labelled “Tether” is mapped to AAVEUSD by its verified 16 Sep 2025 20:00 timestamp. Remaining Tether rows appear as historical USDTUSD. Source records are untouched.</span></section>}
      <div className="filter-row real-toolbar">
        <fieldset className="chart-control-group"><legend>Aggregation</legend>{grains.map(item => <button key={item} className={grain === item ? 'selected' : ''} onClick={() => setGrain(item)}>{item === 'auto' ? 'Automatic' : item}</button>)}</fieldset>
        <fieldset className="chart-control-group"><legend>Date range</legend>{rangePresets.map(({ days, label }) => <button key={label} className={days === null && !from && !to ? 'selected' : ''} onClick={() => setPresetRange(days)}>{label}</button>)}<label className="date-picker">From <input type="date" value={from} onChange={e => setFrom(e.target.value)} /></label><label className="date-picker">To <input type="date" value={to} onChange={e => setTo(e.target.value)} /></label></fieldset>
        {isCrypto && <label className="bitcoin-exclusion"><input type="checkbox" checked={excludeBitcoin} onChange={event => setExcludeBitcoin(event.target.checked)} /> Exclude Bitcoin</label>}
        <button className="chart-action" onClick={() => askAiAbout(`Explain the historical ${isCrypto ? 'cryptocurrency' : 'OANDA index'} period for public instruments ${selectedAvailable.map(item => item.symbol).join(', ') || 'none selected'}; date range ${from || 'all-time'} to ${to || 'latest'}, aggregation ${grain}. Discuss data limitations; no historical financial observations are included.`)}>Ask AI</button>
        <button className="export" onClick={exportCsv} disabled={!series.length}>⇩ Export CSV</button>
      </div>
      <div className="series-picker"><div className="series-picker-heading"><b>{isCrypto ? 'Historical cryptocurrency symbols' : 'Market index accounts'}</b><span>{selectedAvailable.length} selected</span><button className="text-link" onClick={chooseAll}>{allSelected ? 'Clear all' : 'Select all'}</button></div><div className="series-options">{available.map((item, i) => <label key={item.symbol}><input type="checkbox" checked={selected.includes(item.symbol)} onChange={() => toggle(item.symbol)} /><i style={{ background: colours[i % colours.length] }} />{item.displayName} · {item.symbol}{isCrypto && item.symbol === 'USDTUSD' && <small>Historical only</small>}<small>{item.recordCount.toLocaleString('en-GB')}</small></label>)}</div></div>
      <section className="panel performance-panel real-performance" ref={chartPanel}><div className="panel-heading"><div><div className="eyebrow">{response?.provider ?? summary.provider} · {(response?.aggregation ?? grain).toUpperCase()} · UNREALISED P/L SNAPSHOTS</div><h2>{isCrypto ? 'Crypto historical unrealised P/L' : 'Index account historical unrealised P/L'}</h2><p>Stored TotalAmount · numeric value only, historical currency not verified.</p></div><div className="chart-actions"><span className="render-time">SQL {response?.sqlQueryMilliseconds.toFixed(0) ?? '—'} ms · chart {renderMs.toFixed(1)} ms</span><button className="chart-action" title="Reset zoom" onClick={() => resetChart()}>Reset zoom</button><button className="chart-action" title="Full screen chart" onClick={onFullscreen}>⛶</button></div></div>
        {loadingSeries && <div className="chart-loading" role="status" aria-live="polite">Loading filtered history from SQL Server…</div>}
        {!loadingSeries && !selectedAvailable.length && <div className="chart-empty"><div className="chart-empty-grid"/><div><b>No instruments selected</b><span>Select one or more instruments to load actual history.</span></div></div>}
        {!loadingSeries && !error && selectedAvailable.length > 0 && response && !series.length && <div className="chart-empty"><div className="chart-empty-grid"/><div><b>No observations in this range</b><span>Choose another date range or aggregation interval.</span></div></div>}
        {!loadingSeries && error && <div className="chart-empty" role="status"><div><b>History query unavailable</b><span>Correct the query or retry; this is not an empty historical result.</span></div></div>}
        {series.length > 0 && <StoredChart selected={series} grain={(response?.aggregation as Grain | undefined) ?? grain} dark={dark} onRender={onRender} onReset={onReset} />}
      <div className="chart-foot"><span>{loadingSeries ? 'Loading selected observations…' : error ? 'No result · query unavailable' : response ? `${response.returnedPointCount.toLocaleString('en-GB')} resampled points · ${response.missingCalendarBuckets.toLocaleString('en-GB')} unobserved calendar buckets · latest ${latestDate ? latestDate.replace('T', ' ') : '—'}` : selectedAvailable.length ? 'No query result' : 'No instruments selected'}</span><span>Calendar gaps include market closures and are not collection-failure counts. Crosshair · legend · zoom/pan · range slider</span></div>
      </section>
      <section className="panel market-stats"><div className="panel-heading compact"><div><div className="eyebrow">INSTRUMENT SUMMARY · SELECTED PERIOD</div><h2>Latest, range extremes, coverage and row counts</h2></div></div><div className="table-wrap"><table><thead><tr><th>INSTRUMENT</th><th>LATEST STORED</th><th>MINIMUM</th><th>MAXIMUM</th><th>ROWS</th><th>POINTS</th></tr></thead><tbody>{available.filter(item => selected.includes(item.symbol)).map(item => { const line = response?.series.find(s => s.symbol === item.symbol); return <tr key={item.symbol}><td><b>{item.displayName}</b><small>{item.symbol}</small></td><td>{valueText(latestLabel(item))}</td><td>{valueText(response ? line?.minimumValue : item.minimumValue)}</td><td>{valueText(response ? line?.maximumValue : item.maximumValue)}</td><td>{(response ? line?.sourceRecordCount ?? 0 : item.recordCount).toLocaleString('en-GB')}</td><td>{(line?.returnedPointCount ?? 0).toLocaleString('en-GB')}</td></tr>; })}</tbody></table></div><p className="data-footnote">No currency symbol is applied because legacy rows do not store a currency code. OANDA’s current accounts are GBP and Crypto Demo is USD; historical attribution/currency remains unverified. No rows are summed across time.</p></section>
    </>}
  </>;
}
