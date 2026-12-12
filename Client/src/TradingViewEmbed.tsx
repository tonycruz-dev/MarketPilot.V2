import { useEffect, useRef, useState } from 'react';
import type { PublicTradingViewSymbol } from './tradingViewSymbols';

export type TradingViewWidgetKind = 'ticker' | 'chart' | 'calendar' | 'news';

const widgetSources: Record<TradingViewWidgetKind, string> = {
  ticker: 'https://s3.tradingview.com/external-embedding/embed-widget-ticker-tape.js',
  chart: 'https://s3.tradingview.com/external-embedding/embed-widget-advanced-chart.js',
  calendar: 'https://s3.tradingview.com/external-embedding/embed-widget-events.js',
  news: 'https://s3.tradingview.com/external-embedding/embed-widget-timeline.js',
};

const widgetNames: Record<TradingViewWidgetKind, string> = {
  ticker: 'market ticker', chart: 'interactive chart', calendar: 'economic calendar', news: 'financial news feed',
};

type Props = {
  kind: TradingViewWidgetKind;
  dark: boolean;
  symbol?: PublicTradingViewSymbol;
  className?: string;
};

export function TradingViewEmbed({ kind, dark, symbol, className = '' }: Props) {
  const host = useRef<HTMLDivElement>(null);
  const [state, setState] = useState<'loading' | 'loaded' | 'unavailable'>('loading');

  useEffect(() => {
    const root = host.current;
    if (!root) return;
    let disposed = false;
    let frameSeen = false;
    setState('loading');
    root.replaceChildren();

    const container = document.createElement('div');
    container.className = 'tradingview-widget-container';
    const widget = document.createElement('div');
    widget.className = 'tradingview-widget-container__widget';
    widget.setAttribute('aria-label', `TradingView ${widgetNames[kind]}`);
    container.append(widget);

    const copyright = document.createElement('div');
    copyright.className = 'tradingview-widget-copyright';
    const attribution = document.createElement('a');
    attribution.href = kind === 'chart' && symbol ? symbol.url : 'https://www.tradingview.com/widget/';
    attribution.target = '_blank';
    attribution.rel = 'noopener noreferrer nofollow';
    attribution.textContent = kind === 'chart' && symbol ? `${symbol.name} chart · TradingView` : 'Powered by TradingView';
    copyright.append(attribution);
    container.append(copyright);

    const config: Record<string, unknown> = {
      colorTheme: dark ? 'dark' : 'light',
      isTransparent: true,
      locale: 'en',
      width: '100%',
      height: '100%',
    };
    if (kind === 'ticker') Object.assign(config, {
      symbols: [
        { proName: 'FOREXCOM:DJI', title: 'Dow Jones CFD · Forex.com' },
        { proName: 'FOREXCOM:SPXUSD', title: 'S&P 500 CFD · Forex.com' },
        { proName: 'FOREXCOM:NSXUSD', title: 'US 100 CFD · Forex.com' },
        { proName: 'COINBASE:BTCUSD', title: 'Bitcoin · Coinbase' },
        { proName: 'COINBASE:ETHUSD', title: 'Ethereum · Coinbase' },
      ],
      showSymbolLogo: false,
      displayMode: 'adaptive',
      height: 90,
    });
    if (kind === 'chart') Object.assign(config, {
      symbol: symbol?.symbol ?? 'SP:SPX',
      interval: 'D',
      timezone: 'Etc/UTC',
      // Advanced Chart uses `theme`; `colorTheme` is used by the other
      // legacy widgets and does not theme the chart toolbars/navigation.
      theme: dark ? 'dark' : 'light',
      style: '1',
      withdateranges: true,
      allow_symbol_change: false,
      hide_side_toolbar: false,
      hide_top_toolbar: false,
      hide_legend: false,
      calendar: false,
      details: false,
      save_image: false,
      autosize: true,
      isTransparent: false,
    });
    if (kind === 'calendar') Object.assign(config, {
      importanceFilter: '-1,0,1',
      countryFilter: 'us,gb,eu,jp,au,cn',
      width: '100%',
      height: 520,
      isTransparent: false,
    });
    if (kind === 'news') Object.assign(config, {
      feedMode: 'all_symbols',
      displayMode: 'regular',
      width: '100%',
      height: 480,
    });

    const loader = document.createElement('script');
    loader.type = 'text/javascript';
    loader.async = true;
    loader.src = widgetSources[kind];
    loader.textContent = JSON.stringify(config);
    loader.onerror = () => { if (!disposed) setState('unavailable'); };

    const observer = new MutationObserver(() => {
      const frame = container.querySelector('iframe');
      if (frame && !frameSeen) {
        frameSeen = true;
        frame.title = `TradingView ${widgetNames[kind]}`;
        frame.loading = 'lazy';
        frame.addEventListener('load', () => { if (!disposed) setState('loaded'); }, { once: true });
      }
    });
    observer.observe(container, { childList: true, subtree: true });
    container.append(loader);
    root.append(container);
    const timeout = window.setTimeout(() => { if (!disposed && !frameSeen) setState('unavailable'); }, 16000);
    return () => {
      disposed = true;
      window.clearTimeout(timeout);
      observer.disconnect();
      root.replaceChildren();
    };
  }, [kind, dark, symbol?.symbol, symbol?.name, symbol?.url]);

  return <div className={`tradingview-embed ${className}`} data-widget={kind}>
    <div className="tradingview-mount" ref={host} />
    {state !== 'loaded' && <div className="tradingview-embed-status" role="status">
      {state === 'loading' ? `Loading ${widgetNames[kind]} from TradingView…` : `${widgetNames[kind][0].toUpperCase()}${widgetNames[kind].slice(1)} did not load.`}
      {state === 'unavailable' && <a href={symbol?.url ?? 'https://www.tradingview.com/markets/'} target="_blank" rel="noopener noreferrer">Open TradingView ↗</a>}
    </div>}
  </div>;
}

export function PublicWidgetAttribution({ text = 'Market information and charts provided by TradingView. Exchange availability and data delays vary; check the source shown in each widget.' }: { text?: string }) {
  return <p className="tradingview-attribution">{text} <a href="https://www.tradingview.com/widget/" target="_blank" rel="noopener noreferrer">TradingView widgets ↗</a></p>;
}
