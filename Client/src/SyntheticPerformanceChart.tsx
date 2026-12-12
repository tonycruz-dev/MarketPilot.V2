import { useEffect, useMemo, useRef } from 'react';
import * as echarts from 'echarts/core';
import type { ECharts } from 'echarts/core';
import { LineChart } from 'echarts/charts';
import { DataZoomComponent, GridComponent, LegendComponent, TooltipComponent } from 'echarts/components';
import { CanvasRenderer } from 'echarts/renderers';

echarts.use([LineChart, DataZoomComponent, GridComponent, LegendComponent, TooltipComponent, CanvasRenderer]);

type Account = { id: string; name: string; symbol: string; color: string; allocated: number; base: number; drift: number; status: string };
const money = (n: number) => new Intl.NumberFormat('en-GB', { style: 'currency', currency: 'GBP', maximumFractionDigits: 0 }).format(n);
function makeSeries(account: Account, range: string) {
  const scales: Record<string, number> = { '1D': .12, '1W': .25, '1M': .45, '3M': .68, '1Y': .86, ALL: 1 };
  const scale = scales[range] || 1;
  return Array.from({ length: 96 }, (_, i) => {
    const x = i / 95;
    const wiggle = Math.sin(i * .38 + account.base / 1000) * 480 + Math.sin(i * .13) * 310;
    return Math.round(account.base + account.drift * scale * x + wiggle * scale);
  });
}
function SyntheticPerformanceChart({ chosen, range, dark }: { chosen: Account[]; range: string; dark: boolean }) {
  const element = useRef<HTMLDivElement>(null);
  const chart = useRef<ECharts | null>(null);
  const data = useMemo(() => chosen.map(a => ({ account: a, values: makeSeries(a, range) })), [chosen, range]);
  useEffect(() => {
    if (!element.current) return;
    chart.current = echarts.init(element.current);
    const observer = new ResizeObserver(() => chart.current?.resize());
    observer.observe(element.current);
    return () => { observer.disconnect(); chart.current?.dispose(); chart.current = null; };
  }, []);
  useEffect(() => {
    if (!chart.current) return;
    const labels = Array.from({ length: 96 }, (_, i) => {
      const d = new Date(Date.UTC(2026, 10, 10 + Math.floor(i / 4), (i % 4) * 6));
      return d.toLocaleDateString('en-GB', { day: '2-digit', month: 'short', timeZone: 'UTC' });
    });
    const axis = dark ? '#8492a6' : '#8793a5';
    chart.current.setOption({
      animationDuration: 420,
      grid: { left: 16, right: 16, top: 20, bottom: 48, containLabel: true },
      tooltip: { trigger: 'axis', backgroundColor: dark ? '#1b2635' : '#fff', borderColor: dark ? '#344257' : '#e1e6ee', textStyle: { color: dark ? '#e8eef5' : '#253246' }, valueFormatter: (v: unknown) => money(Number(v)) },
      legend: { bottom: 0, icon: 'circle', itemWidth: 8, textStyle: { color: axis, fontSize: 11 }, data: data.map(d => d.account.name) },
      xAxis: { type: 'category', boundaryGap: false, data: labels, axisLine: { lineStyle: { color: dark ? '#344155' : '#e6eaf0' } }, axisLabel: { color: axis, hideOverlap: true, fontSize: 10 }, axisTick: { show: false } },
      yAxis: { type: 'value', scale: true, axisLabel: { color: axis, fontSize: 10, formatter: (v: number) => '£' + Math.round(v / 1000) + 'k' }, splitLine: { lineStyle: { color: dark ? '#263244' : '#edf0f4' } } },
      dataZoom: [
        { type: 'inside', zoomOnMouseWheel: true, moveOnMouseMove: true },
        { type: 'slider', height: 11, bottom: 27, borderColor: 'transparent', backgroundColor: dark ? '#253244' : '#f0f2f6', fillerColor: dark ? 'rgba(91,144,255,.23)' : 'rgba(59,111,234,.13)', handleStyle: { color: dark ? '#819fcf' : '#6384d9' }, textStyle: { color: axis } },
      ],
      series: data.map((d, i) => ({ name: d.account.name, type: 'line', smooth: .18, showSymbol: false, connectNulls: false, data: d.values, lineStyle: { width: i === 0 ? 2.8 : 2.1, color: d.account.color }, itemStyle: { color: d.account.color }, areaStyle: i === 0 ? { color: d.account.color, opacity: dark ? .08 : .07 } : undefined, emphasis: { focus: 'series' } })),
    }, true);
  }, [data, dark]);
  return <div ref={element} className="chart-host" role="img" aria-label="Synthetic portfolio value history. Use the legend and chart range slider to explore the demo series." />;
}

export default SyntheticPerformanceChart;

