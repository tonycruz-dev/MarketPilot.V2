export type MovementInstrument = {
  instrumentType: string; isTradeable: boolean | null; isStale: boolean; price: number | null;
  previousSessionClose: number | null; changePercent: number | null; sevenDayChangePercent: number | null; thirtyDayChangePercent: number | null;
};
export type MovementPeriod = '1d' | '7d' | '30d';
export type PriceHistoryPeriod = '1d' | '7d' | '30d' | '90d' | '1y';

export function priceHistoryRequest(period: PriceHistoryPeriod): { days: number; resolution: 'hourly' | 'daily' } {
  const days = period === '1d' ? 1 : period === '7d' ? 7 : period === '30d' ? 30 : period === '90d' ? 90 : 365;
  return { days, resolution: days <= 7 ? 'hourly' : 'daily' };
}

export function publicInstrumentContext(name: string, symbol: string, provider: string, range: PriceHistoryPeriod): string {
  return `Research the public market context for ${name} (${symbol}), provider ${provider}, selected chart range ${range}. Do not include my account, positions, private financial observations, or provider quotes. Use only enabled official public research sources; state clearly if requested live market data or news is unavailable.`;
}

export function movementReferenceLabel(item: MovementInstrument): string {
  if (item.price === null || item.isStale) return 'Data unavailable';
  if (item.instrumentType === 'Cryptocurrency') return 'Today · UTC daily reference';
  if (item.isTradeable === true) return 'Current trading session';
  if (item.isTradeable === false && item.previousSessionClose !== null) return 'Last trading session';
  return 'Data unavailable';
}

export function movementPercent(item: MovementInstrument, period: MovementPeriod): number | null {
  return period === '7d' ? item.sevenDayChangePercent : period === '30d' ? item.thirtyDayChangePercent : item.changePercent;
}

export function rankedMovers<T extends MovementInstrument>(items: T[], period: MovementPeriod): T[] {
  return items.filter(item => !item.isStale && movementPercent(item, period) !== null)
    .sort((left, right) => movementPercent(right, period)! - movementPercent(left, period)!);
}
