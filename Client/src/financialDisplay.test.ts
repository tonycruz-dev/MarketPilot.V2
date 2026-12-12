import { describe, expect, it } from 'vitest';
import { clampAllocation, defaultPortfolioMetric, formatAmount, formatMoney, historyQuery, positionsMetric, signedClass } from './financialDisplay';

describe('financial display safeguards', () => {
  it('keeps GBP and USD formatting separate and preserves negative values', () => {
    expect(formatMoney(-12.345, 'GBP')).toContain('£');
    expect(formatMoney(12.345, 'USD')).toContain('$');
    expect(formatMoney(-12.345, 'USD')).toMatch(/-.*12\.35/);
    expect(signedClass(-1)).toBe('negative');
    expect(signedClass(1)).toBe('positive');
  });

  it('does not turn missing metrics into zero', () => {
    expect(formatMoney(null, 'GBP')).toBe('Not available');
    expect(formatAmount(undefined)).toBe('Not available');
    expect(signedClass(null)).toBe('neutral');
  });

  it('bounds allocations and constructs isolated provider history queries', () => {
    expect(clampAllocation(-2)).toBe(0);
    expect(clampAllocation(120)).toBe(100);
    const query = new URLSearchParams(historyQuery('alpaca', 'marketValue', '2026-12-01', '2026-12-11', null, 'BTCUSD').split('?')[1]);
    expect(query.get('provider')).toBe('alpaca');
    expect(query.get('symbol')).toBe('BTCUSD');
    expect(query.get('metric')).toBe('marketValue');
  });

  it('changes the default metric with the selected provider and identifies position series', () => {
    expect(defaultPortfolioMetric('oanda')).toBe('nav');
    expect(defaultPortfolioMetric('alpaca')).toBe('equity');
    expect(positionsMetric('marketValue')).toBe(true);
    expect(positionsMetric('equity')).toBe(false);
  });
});
