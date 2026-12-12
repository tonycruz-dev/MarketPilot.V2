import { useEffect, useMemo, useRef, useState } from 'react';
import * as echarts from 'echarts/core';
import type { ECharts } from 'echarts/core';
import { CandlestickChart, LineChart } from 'echarts/charts';
import { DataZoomComponent, GridComponent, LegendComponent, MarkLineComponent, TooltipComponent, ToolboxComponent } from 'echarts/components';
import { CanvasRenderer } from 'echarts/renderers';

echarts.use([CandlestickChart, LineChart, DataZoomComponent, GridComponent, LegendComponent, MarkLineComponent, TooltipComponent, ToolboxComponent, CanvasRenderer]);

export type PriceCandle = { timeUtc: string; open: number; high: number; low: number; close: number; volume?: number | null; isComplete?: boolean };
export type PriceHistory = { symbol: string; name: string; currency: string; provider: string; source: string; sessionDefinition: string; retrievedAtUtc: string; candles: PriceCandle[]; limitation: string | null };
export type PriceRange = '1d' | '7d' | '30d' | '90d' | '1y';

export function MarketPriceChart({ history, range, onRangeChange, onRefresh, loading, dark, error }: {
  history: PriceHistory | null; range: PriceRange; onRangeChange: (range: PriceRange) => void;
  onRefresh: () => void; loading: boolean; dark: boolean; error: string;
}) {
  const panel = useRef<HTMLElement>(null);
  const host = useRef<HTMLDivElement>(null);
  const chart = useRef<ECharts | null>(null);
  const [kind, setKind] = useState<'line' | 'candlestick'>('line');
  const [fullscreen, setFullscreen] = useState(false);
  const days = range === '1d' ? 1 : range === '7d' ? 7 : range === '30d' ? 30 : range === '90d' ? 90 : 365;
  const cutoff = Date.now() - days * 86400000;
  const candles = (history?.candles ?? []).filter(candle => new Date(candle.timeUtc).getTime() >= cutoff);
  const expectedStep = range === '1d' || range === '7d' ? 3600000 : 86400000;
  const gaps = candles.slice(1).filter((candle, index) => new Date(candle.timeUtc).getTime() - new Date(candles[index].timeUtc).getTime() > expectedStep * 2).length;
  useEffect(() => {
    if (!host.current) return;
    chart.current = echarts.init(host.current);
    const observer = new ResizeObserver(() => chart.current?.resize());
    observer.observe(host.current);
    const exit = () => { setFullscreen(Boolean(document.fullscreenElement)); chart.current?.resize(); };
    document.addEventListener('fullscreenchange', exit);
    return () => { observer.disconnect(); document.removeEventListener('fullscreenchange', exit); chart.current?.dispose(); chart.current = null; };
  }, []);
  const option = useMemo(() => {
    const axis = dark ? '#adbbce' : '#65738a';
    const dates = candles.map(candle => new Date(candle.timeUtc).getTime());
    const data: (number | null)[][] = [];
    const step = range === '1d' || range === '7d' ? 3600000 : 86400000;
    let previousTime: number | null = null;
    for (const candle of candles) {
      const timestamp = new Date(candle.timeUtc).getTime();
      if (kind === 'line' && previousTime !== null && timestamp - previousTime > step * 2) data.push([(timestamp + previousTime) / 2, null]);
      data.push(kind === 'line' ? [timestamp, candle.close] : [timestamp, candle.open, candle.close, candle.low, candle.high]);
      previousTime = timestamp;
    }
    return {
      animation: false,
      grid: { left: 64, right: 22, top: 28, bottom: 68, containLabel: false },
      tooltip: { trigger: 'axis', axisPointer: { type: 'cross' }, formatter: (params: unknown) => {
        const values = Array.isArray(params) ? params as { axisValue: number; dataIndex: number; value: number[] | number }[] : [];
        const first = values[0];
        if (!first) return '';
        const stamp = new Date(first.axisValue).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short', timeZone: 'UTC' }) + ' UTC';
        const html = kind === 'candlestick' && Array.isArray(first.value)
          ? `Open ${Number(first.value[1]).toLocaleString()}<br/>High ${Number(first.value[4]).toLocaleString()}<br/>Low ${Number(first.value[3]).toLocaleString()}<br/>Close ${Number(first.value[2]).toLocaleString()}`
          : `Close ${Number(first.value).toLocaleString()}`;
        const sourceCandle = candles.find(candle => new Date(candle.timeUtc).getTime() === first.axisValue);
        return `${stamp}<br/>${html}${sourceCandle?.isComplete === false ? '<br/><b>Incomplete provider candle</b>' : ''}`;
      } },
      xAxis: { type: 'time', min: dates.length ? dates[0] : undefined, max: dates.length ? dates[dates.length - 1] : undefined,
        axisLabel: { color: axis, hideOverlap: true, fontSize: 12 }, axisLine: { lineStyle: { color: axis } }, splitLine: { show: false } },
      yAxis: { type: 'value', scale: true, name: history?.currency ?? '', nameTextStyle: { color: axis }, axisLabel: { color: axis, fontSize: 12 },
        splitLine: { lineStyle: { color: dark ? '#273448' : '#edf0f4' } } },
      dataZoom: [{ type: 'inside', zoomOnMouseWheel: true, moveOnMouseMove: true, moveOnMouseWheel: true }, { type: 'slider', height: 12, bottom: 25, show: true }],
      toolbox: { right: 8, feature: { dataZoom: { yAxisIndex: 'none' }, restore: {} } },
      series: [{ name: history?.name ?? 'Price', type: kind, data,
        showSymbol: false, connectNulls: false, sampling: 'lttb', lineStyle: { width: 2, color: '#3b6fea' },
        itemStyle: { color: '#16a085', color0: '#d05252', borderColor: '#16a085', borderColor0: '#d05252' },
        markLine: { silent: true, symbol: 'none', lineStyle: { color: dark ? '#c7d2e2' : '#526176', width: 1 }, label: { formatter: 'Latest close', color: axis }, data: candles.length ? [{ yAxis: candles[candles.length - 1].close }] : [] } }],
    };
  }, [candles, dark, history?.currency, history?.name, kind, range]);
  useEffect(() => { chart.current?.setOption(option, true); }, [option]);
  const changeRange = (value: string) => { if (['1d', '7d', '30d', '90d', '1y'].includes(value)) onRangeChange(value as PriceRange); };
  const toggleFullscreen = async () => {
    if (!panel.current) return;
    if (document.fullscreenElement) await document.exitFullscreen();
    else await panel.current.requestFullscreen?.();
    chart.current?.resize();
  };
  const hourly = range === '1d' || range === '7d';
  const label = range === '1y' ? '1 year' : range.toUpperCase();
  return <section ref={panel} className="market-price-chart">
    <div className="market-chart-toolbar"><div><div className="eyebrow">{label} · {hourly ? 'HOURLY' : 'DAILY'} PROVIDER CANDLES</div><h3>{history?.name ?? 'Market price history'} · {history?.currency ?? ''}</h3></div>
      <div className="market-chart-controls"><label>Period<select value={range} onChange={event => changeRange(event.target.value)}><option value="1d">1 day</option><option value="7d">7 days</option><option value="30d">30 days</option><option value="90d">90 days</option><option value="1y">1 year</option></select></label>
        <label>Chart<select value={kind} onChange={event => setKind(event.target.value as 'line' | 'candlestick')}><option value="line">Closing price</option><option value="candlestick">OHLC candles</option></select></label>
        <button type="button" onClick={() => { chart.current?.dispatchAction({ type: 'dataZoom', start: 0, end: 100 }); }}>Reset zoom</button>
        <button type="button" onClick={() => void toggleFullscreen()}>{fullscreen ? 'Exit full screen' : 'Full screen'}</button>
        <button type="button" onClick={onRefresh} disabled={loading}>{loading ? 'Loading…' : 'Reload history'}</button></div>
    </div>
    <div ref={host} className="market-price-echart" role="img" aria-label={`${history?.name ?? ''} ${label} ${kind} provider price chart`} />
    {loading && !history ? <div className="market-chart-overlay">Loading provider history…</div> : error ? <div className="market-chart-overlay" role="alert">{error}</div> : !candles.length ? <div className="market-chart-overlay">The provider returned an empty result for this period. No values are interpolated.</div> : null}
    <div className="market-chart-meta"><span>{candles.length.toLocaleString()} candles · {hourly ? '1 hour' : '1 day'} interval · {candles.filter(candle => candle.isComplete === false).length} incomplete</span><span>{history?.source ?? 'Source unavailable'}</span><span>{history ? `Retrieved ${new Date(history.retrievedAtUtc).toLocaleString()} UTC` : 'History unavailable'}</span></div>
    {gaps > 0 && <small>{gaps} provider interval gap{gaps === 1 ? '' : 's'} are shown without interpolated prices. {history?.provider === 'OANDA Practice' ? 'For OANDA, gaps may coincide with normal market-session closures; this chart does not carry prices forward.' : 'Crypto markets trade continuously, so Alpaca gaps indicate missing provider observations.'}</small>}
    {history && <small>{history.sessionDefinition}{history.limitation ? ` ${history.limitation}` : ''} Missing periods remain gaps; OANDA CFDs and Alpaca market data are prices, not portfolio returns.</small>}
  </section>;
}
