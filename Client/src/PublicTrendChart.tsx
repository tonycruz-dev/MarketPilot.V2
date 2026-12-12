import { useMemo, useState } from 'react';

const indexChoices = [['US30_USD', 'Wall Street 30'], ['SPX500_USD', 'S&P 500'], ['NAS100_USD', 'Nasdaq 100'], ['AU200_AUD', 'Australia 200'], ['EU50_EUR', 'Europe 50'], ['CN50_USD', 'China 50'], ['JP225_USD', 'Japan 225'], ['UK100_GBP', 'UK 100']];
const cryptoChoices = [['AAVEUSD', 'Aave'], ['BCHUSD', 'Bitcoin Cash'], ['BTCUSD', 'Bitcoin'], ['DOTUSD', 'Polkadot'], ['ETHUSD', 'Ethereum'], ['LINKUSD', 'Chainlink'], ['LTCUSD', 'Litecoin'], ['SOLUSD', 'Solana']];
const periods = ['1W', '1M', '3M', '1Y'];

export default function PublicTrendChart({ group }: { group: 'indices' | 'crypto' }) {
  const choices = group === 'indices' ? indexChoices : cryptoChoices;
  const [symbol, setSymbol] = useState(choices[0][0]);
  const [period, setPeriod] = useState('1M');
  const [hover, setHover] = useState<number | null>(null);
  const seed = choices.findIndex(item => item[0] === symbol) + (group === 'crypto' ? 11 : 1);
  const values = useMemo(() => {
    const amplitude = period === '1W' ? 0.55 : period === '1M' ? 1 : period === '3M' ? 1.55 : 2.15;
    return Array.from({ length: 48 }, (_, i) => 100 + Math.sin(i * 0.33 + seed) * 2.2 * amplitude + Math.sin(i * 0.12 + seed * 0.7) * 2.7 * amplitude + i * Math.sin(seed * 0.31) * 0.075 * amplitude);
  }, [seed, period]);
  const points = values.map((value, index) => `${(index / (values.length - 1)) * 720},${184 - (value - 94) * 8.2}`).join(' ');
  const visibleHover = hover === null ? null : values[Math.min(values.length - 1, hover)];
  const title = group === 'indices' ? 'Global indices · OANDA' : 'Cryptocurrency · Alpaca';
  return <article className="public-trend-card">
    <div className="public-trend-heading"><div><span>{group === 'indices' ? 'GLOBAL INDICES' : 'CRYPTOCURRENCY'}</span><h3>{title}</h3></div><label className="sr-only" htmlFor={`public-instrument-${group}`}>Choose {group === 'indices' ? 'an index' : 'a cryptocurrency'} for the illustrative chart</label><select id={`public-instrument-${group}`} value={symbol} onChange={event => { setSymbol(event.target.value); setHover(null); }}>{choices.map(([value, name]) => <option key={value} value={value}>{name} · {value}</option>)}</select></div>
    <div className="public-period-controls" role="group" aria-label={`${title} illustrative chart range`}>{periods.map(item => <button key={item} className={period === item ? 'selected' : ''} aria-pressed={period === item} onClick={() => { setPeriod(item); setHover(null); }}>{item}</button>)}</div>
    <div className="public-demo-chart-wrap"><svg className="public-demo-chart" viewBox="0 0 720 220" preserveAspectRatio="none" role="img" aria-label={`${title}, illustrative indexed demonstration series for ${symbol}, not market data`} onPointerMove={event => { const rect = event.currentTarget.getBoundingClientRect(); const position = Math.max(0, Math.min(1, (event.clientX - rect.left) / rect.width)); setHover(Math.round(position * (values.length - 1))); }} onPointerLeave={() => setHover(null)}>
      {[35, 82, 129, 176].map(y => <g key={y}><line x1="0" x2="720" y1={y} y2={y} className="public-chart-gridline"/><text x="-8" y={y - 5} textAnchor="end" className="public-chart-axis">{(100 + (184 - y) / 8.2).toFixed(0)}</text></g>)}
      <line x1="0" y1="184" x2="720" y2="184" className="public-chart-zero"/><polyline points={points} className={`public-chart-series ${group}`}/>
      {hover !== null && <><line x1={(hover / (values.length - 1)) * 720} x2={(hover / (values.length - 1)) * 720} y1="24" y2="190" className="public-chart-crosshair"/><circle cx={(hover / (values.length - 1)) * 720} cy={184 - (values[hover] - 94) * 8.2} r="4.5" className={`public-chart-marker ${group}`}/></>}
    </svg>{visibleHover !== null && <div className="public-demo-tooltip" aria-live="polite">Illustrative index level: {visibleHover.toFixed(1)} · {symbol} · {period}</div>}</div>
    <div className="public-chart-foot"><span><i className={group}/> Demonstration series · indexed at 100</span><span>Start <b>100</b></span></div>
  </article>;
}
