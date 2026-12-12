import { useEffect, useMemo, useRef } from 'react';
import * as echarts from 'echarts/core';
import type { ECharts } from 'echarts/core';
import { BarChart, LineChart, PieChart } from 'echarts/charts';
import { DataZoomComponent, GridComponent, LegendComponent, TooltipComponent } from 'echarts/components';
import { CanvasRenderer } from 'echarts/renderers';
import { formatMoney, formatAmount, type CurrencyCode } from './financialDisplay';

echarts.use([BarChart, LineChart, PieChart, DataZoomComponent, GridComponent, LegendComponent, TooltipComponent, CanvasRenderer]);

export type ChartSeries = { name: string; values: (number | null)[]; timeValues?: (string | null)[] };
export function FinancialChart({ kind, categories, series, currency, unit = 'money', height = 320, dark = false, timeValues, centerLabel }: {
  kind: 'line' | 'bar' | 'pie'; categories: string[]; series: ChartSeries[]; currency: CurrencyCode; unit?: 'money' | 'percent' | 'amount'; height?: number; dark?: boolean; timeValues?: string[]; centerLabel?: string;
}) {
  const host = useRef<HTMLDivElement>(null);
  const chart = useRef<ECharts | null>(null);
  useEffect(() => {
    if (!host.current) return;
    chart.current = echarts.init(host.current);
    const observer = new ResizeObserver(() => chart.current?.resize());
    observer.observe(host.current);
    return () => { observer.disconnect(); chart.current?.dispose(); chart.current = null; };
  }, []);
  const option = useMemo(() => {
    const axis = dark ? '#adbbce' : '#65738a';
    const palette = ['#4078e5', '#16a085', '#8a6bd2', '#d28d37', '#c65b70', '#40a0b7', '#7b9b4e', '#b866a8'];
    const formatter = (v: number) => unit === 'money' ? formatMoney(v, currency) : unit === 'percent' ? `${formatAmount(v, 2)}%` : formatAmount(v, 8);
    const isPie = kind === 'pie';
    return {
      animation: false,
      color: palette,
      grid: isPie ? undefined : { left: 25, right: 18, top: 22, bottom: kind === 'line' ? 65 : 48, containLabel: true },
      legend: { show: series.length > 1 || isPie, type: 'scroll', bottom: 0, textStyle: { color: axis, fontSize: 12 } },
      tooltip: { trigger: isPie ? 'item' : kind === 'line' ? 'axis' : 'item', axisPointer: { type: 'cross' }, textStyle: { fontSize: 13 }, formatter: (params: unknown) => {
        if (Array.isArray(params)) return params.map((item: { seriesName: string; axisValueLabel: string; value: number | null; marker: string }) => `${item.marker}${item.seriesName}: ${item.value == null ? 'No observation' : formatter(item.value)}<br/>${item.axisValueLabel}`).join('<br/>');
        const item = params as { name?: string; value?: number; marker?: string; percent?: number };
        return `${item.marker ?? ''}${item.name ?? ''}: ${item.value == null ? 'Not available' : formatter(Number(item.value))}${item.percent == null ? '' : ` (${item.percent}%)`}`;
      } },
      ...(isPie ? {} : { xAxis: timeValues && kind === 'line' ? { type: 'time', axisLabel: { color: axis, hideOverlap: true, fontSize: 12 }, axisLine: { lineStyle: { color: axis } } } : { type: 'category', data: categories, axisLabel: { color: axis, hideOverlap: true, fontSize: 12, rotate: categories.length > 8 ? 24 : 0 }, axisLine: { lineStyle: { color: axis } } }, yAxis: { type: 'value', scale: kind === 'line', axisLabel: { color: axis, fontSize: 12, formatter: (v: number) => unit === 'money' ? (Math.abs(v) >= 1000 ? `${(v / 1000).toFixed(0)}k` : String(v)) : unit === 'percent' ? `${v}%` : String(v) }, splitLine: { lineStyle: { color: dark ? '#273448' : '#edf0f4' } } } }),
      ...(kind === 'line' ? { dataZoom: [{ type: 'inside', zoomOnMouseWheel: true, moveOnMouseMove: true }, { type: 'slider', height: 10, bottom: 25, show: categories.length > 30 }] } : {}),
      series: isPie ? [{ type: 'pie', radius: ['42%', '70%'], center: ['50%', '48%'], avoidLabelOverlap: true, label: { color: axis, formatter: '{b}\n{d}%' }, data: series.flatMap(line => line.values.map((value, i) => ({ name: categories[i] ?? line.name, value: value ?? 0, itemStyle: { color: palette[i % palette.length] } }))).filter(item => item.value > 0) }]
        : series.map((line, i) => ({ name: line.name, type: kind, data: kind === 'line' && line.timeValues ? line.values.map((value, point) => [line.timeValues?.[point] ?? null, value]) : kind === 'line' && timeValues ? line.values.map((value, point) => [timeValues[point], value]) : kind === 'bar' && series.length === 1 ? line.values.map((value, point) => ({ value, itemStyle: { color: palette[point % palette.length] } })) : line.values, showSymbol: kind === 'line' && categories.length < 80, symbolSize: 5, connectNulls: false, sampling: 'lttb', barMaxWidth: 44, lineStyle: { width: 2 }, ...(kind === 'line' && i === 0 ? { markLine: { silent: true, symbol: 'none', lineStyle: { color: dark ? '#c7d2e2' : '#526176', width: 1.3 }, label: { formatter: 'Zero', color: axis }, data: [{ yAxis: 0 }] } } : {}) })),
      ...(isPie && centerLabel ? { graphic: [{ type: 'text', left: 'center', top: '43%', style: { text: centerLabel, fill: dark ? '#e8eef6' : '#202b3b', font: '700 14px Manrope, sans-serif', textAlign: 'center' } }] } : {}),
    };
  }, [kind, categories, series, currency, unit, dark, timeValues, centerLabel]);
  useEffect(() => { chart.current?.setOption(option, true); }, [option]);
  return <div ref={host} className="financial-chart" style={{ height }} role="img" aria-label={`${kind} financial chart`} />;
}
