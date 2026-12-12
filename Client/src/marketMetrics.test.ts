import { describe, expect, it } from 'vitest';
import { movementPercent, movementReferenceLabel, priceHistoryRequest, publicInstrumentContext, rankedMovers } from './marketMetrics';

const instrument = (overrides: Partial<{ instrumentType: string; isTradeable: boolean | null; isStale: boolean; price: number | null; previousSessionClose: number | null; changePercent: number | null; sevenDayChangePercent: number | null; thirtyDayChangePercent: number | null }> = {}) => ({
  instrumentType: 'Index CFD', isTradeable: true, isStale: false, price: 100, previousSessionClose: 99,
  changePercent: 1, sevenDayChangePercent: 2, thirtyDayChangePercent: 3, ...overrides,
});

describe('market movement references', () => {
  it('does not label an OANDA quote against a previous close as today', () => {
    expect(movementReferenceLabel(instrument())).toBe('Current trading session');
    expect(movementReferenceLabel(instrument({ isTradeable: false }))).toBe('Last trading session');
  });

  it('uses the documented UTC daily reference for crypto and hides stale movement labels', () => {
    expect(movementReferenceLabel(instrument({ instrumentType: 'Cryptocurrency', isTradeable: true }))).toBe('Today · UTC daily reference');
    expect(movementReferenceLabel(instrument({ isStale: true }))).toBe('Data unavailable');
    expect(movementReferenceLabel(instrument({ isTradeable: null, previousSessionClose: null }))).toBe('Data unavailable');
  });

  it('selects the requested horizon and ranks only fresh available observations', () => {
    const rows = [instrument({ changePercent: 2 }), instrument({ changePercent: -1 }), instrument({ changePercent: 50, isStale: true }), instrument({ changePercent: null })];
    expect(movementPercent(rows[0], '7d')).toBe(2);
    expect(rankedMovers(rows, '1d').map(row => row.changePercent)).toEqual([2, -1]);
  });

  it('maps supported chart ranges to provider-backed hourly and daily intervals', () => {
    expect(priceHistoryRequest('1d')).toEqual({ days: 1, resolution: 'hourly' });
    expect(priceHistoryRequest('7d')).toEqual({ days: 7, resolution: 'hourly' });
    expect(priceHistoryRequest('30d')).toEqual({ days: 30, resolution: 'daily' });
    expect(priceHistoryRequest('90d')).toEqual({ days: 90, resolution: 'daily' });
    expect(priceHistoryRequest('1y')).toEqual({ days: 365, resolution: 'daily' });
  });

  it('builds contextual instrument prompts from public identifiers only', () => {
    const prompt = publicInstrumentContext('Bitcoin', 'BTCUSD', 'Alpaca Market Data', '7d');
    expect(prompt).toContain('BTCUSD');
    expect(prompt).toContain('7d');
    expect(prompt).toContain('private financial observations');
    expect(prompt).not.toContain('DEMO-ACCOUNT-42');
  });
});
