export type PublicTradingViewSymbol = {
  symbol: string;
  name: string;
  category: string;
  sourceType: string;
  currency: string;
  url: string;
};

// These are public TradingView symbols, not the similarly named private OANDA CFDs.
export const publicIndexSymbols: PublicTradingViewSymbol[] = [
  { symbol: 'DJ:DJI', name: 'Dow Jones Industrial Average', category: 'Global index', sourceType: 'DJ index', currency: 'USD', url: 'https://www.tradingview.com/symbols/DJ-DJI/' },
  { symbol: 'SP:SPX', name: 'S&P 500', category: 'Global index', sourceType: 'SP index', currency: 'USD', url: 'https://www.tradingview.com/symbols/SPX/' },
  { symbol: 'NASDAQ:NDX', name: 'Nasdaq 100', category: 'Global index', sourceType: 'Nasdaq index', currency: 'USD', url: 'https://www.tradingview.com/symbols/NASDAQ-NDX/' },
  { symbol: 'FTSE:UKX', name: 'FTSE 100', category: 'Global index', sourceType: 'FTSE index', currency: 'GBP', url: 'https://www.tradingview.com/symbols/FTSE-UKX/' },
  { symbol: 'TVC:SX5E', name: 'Euro Stoxx 50', category: 'Global index', sourceType: 'TradingView derived data', currency: 'EUR', url: 'https://www.tradingview.com/symbols/TVC-SX5E/' },
  { symbol: 'TVC:NI225', name: 'Nikkei 225', category: 'Global index', sourceType: 'TradingView derived data', currency: 'JPY', url: 'https://www.tradingview.com/symbols/TVC-NI225/' },
  { symbol: 'ASX:XJO', name: 'S&P/ASX 200', category: 'Global index', sourceType: 'ASX index', currency: 'AUD', url: 'https://www.tradingview.com/symbols/ASX-XJO/' },
  { symbol: 'FTSE:XIN9', name: 'FTSE China A50', category: 'Global index', sourceType: 'FTSE index', currency: 'USD', url: 'https://www.tradingview.com/symbols/FTSE-XIN9/' },
];

// These index CFDs are shown in TradingView's official widget examples, so they
// have a supported embedded-data path. Keep them separate from the cash-index
// reference links above and label them as CFDs wherever displayed.
export const publicIndexWidgetSymbols: PublicTradingViewSymbol[] = [
  { symbol: 'FOREXCOM:DJI', name: 'Dow Jones · Forex.com CFD', category: 'Index CFD', sourceType: 'Forex.com index CFD', currency: 'USD', url: 'https://www.tradingview.com/symbols/FOREXCOM-DJI/' },
  { symbol: 'FOREXCOM:SPXUSD', name: 'S&P 500 · Forex.com CFD', category: 'Index CFD', sourceType: 'Forex.com index CFD', currency: 'USD', url: 'https://www.tradingview.com/symbols/FOREXCOM-SPXUSD/' },
  { symbol: 'FOREXCOM:NSXUSD', name: 'US 100 · Forex.com CFD', category: 'Index CFD', sourceType: 'Forex.com index CFD', currency: 'USD', url: 'https://www.tradingview.com/symbols/FOREXCOM-NSXUSD/' },
];

export const publicCryptoSymbols: PublicTradingViewSymbol[] = [
  { symbol: 'COINBASE:BTCUSD', name: 'Bitcoin', category: 'Cryptocurrency', sourceType: 'Coinbase spot', currency: 'USD', url: 'https://www.tradingview.com/symbols/BTCUSD/?exchange=COINBASE' },
  { symbol: 'COINBASE:ETHUSD', name: 'Ethereum', category: 'Cryptocurrency', sourceType: 'Coinbase spot', currency: 'USD', url: 'https://www.tradingview.com/symbols/ETHUSD/?exchange=COINBASE' },
  { symbol: 'COINBASE:SOLUSD', name: 'Solana', category: 'Cryptocurrency', sourceType: 'Coinbase spot', currency: 'USD', url: 'https://www.tradingview.com/symbols/SOLUSD/?exchange=COINBASE' },
  { symbol: 'COINBASE:AAVEUSD', name: 'Aave', category: 'Cryptocurrency', sourceType: 'Coinbase spot', currency: 'USD', url: 'https://www.tradingview.com/symbols/AAVEUSD/?exchange=COINBASE' },
  { symbol: 'COINBASE:BCHUSD', name: 'Bitcoin Cash', category: 'Cryptocurrency', sourceType: 'Coinbase spot', currency: 'USD', url: 'https://www.tradingview.com/symbols/BCHUSD/?exchange=COINBASE' },
  { symbol: 'COINBASE:DOTUSD', name: 'Polkadot', category: 'Cryptocurrency', sourceType: 'Coinbase spot', currency: 'USD', url: 'https://www.tradingview.com/symbols/DOTUSD/?exchange=COINBASE' },
  { symbol: 'COINBASE:LINKUSD', name: 'Chainlink', category: 'Cryptocurrency', sourceType: 'Coinbase spot', currency: 'USD', url: 'https://www.tradingview.com/symbols/LINKUSD/?exchange=COINBASE' },
  { symbol: 'COINBASE:LTCUSD', name: 'Litecoin', category: 'Cryptocurrency', sourceType: 'Coinbase spot', currency: 'USD', url: 'https://www.tradingview.com/symbols/LTCUSD/?exchange=COINBASE' },
];
