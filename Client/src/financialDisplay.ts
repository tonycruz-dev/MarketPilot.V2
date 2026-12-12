export type CurrencyCode = 'GBP' | 'USD';

export function formatMoney(value: number | null | undefined, currency: CurrencyCode): string {
  if (value == null || !Number.isFinite(value)) return 'Not available';
  return new Intl.NumberFormat('en-GB', {
    style: 'currency', currency, minimumFractionDigits: 2, maximumFractionDigits: 2,
  }).format(value);
}

export function formatAmount(value: number | null | undefined, digits = 2): string {
  if (value == null || !Number.isFinite(value)) return 'Not available';
  return new Intl.NumberFormat('en-GB', { maximumFractionDigits: digits }).format(value);
}

export function signedClass(value: number | null | undefined): 'positive' | 'negative' | 'neutral' {
  if (value == null || !Number.isFinite(value) || value === 0) return 'neutral';
  return value > 0 ? 'positive' : 'negative';
}

export function clampAllocation(value: number | null | undefined): number {
  return value == null || !Number.isFinite(value) ? 0 : Math.min(100, Math.max(0, value));
}

export function historyQuery(provider: 'oanda' | 'alpaca', metric: string, start: string, end: string,
  accountId?: number | null, symbol?: string | null): string {
  const params = new URLSearchParams({ provider, metric });
  if (start) params.set('start', start);
  if (end) params.set('end', end);
  if (accountId != null) params.set('accountId', String(accountId));
  if (symbol) params.set('symbol', symbol);
  return `/api/v2/analytics/history/series?${params}`;
}

export function defaultPortfolioMetric(provider: 'oanda' | 'alpaca'): string {
  return provider === 'oanda' ? 'nav' : 'equity';
}

export function positionsMetric(metric: string): boolean {
  return ['marketValue', 'unrealizedPl', 'quantity', 'currentPrice', 'realizedPlLifetime'].includes(metric);
}
