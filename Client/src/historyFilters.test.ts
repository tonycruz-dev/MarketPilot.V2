import { describe, expect, it } from 'vitest';
import { filterHistoricalInstruments } from './historyFilters';

const instruments = ['AAVEUSD', 'BTCUSD', 'ETHUSD', 'USDTUSD'].map(symbol => ({ symbol }));

describe('historical chart instrument filtering', () => {
  it('shows all instruments when all symbols are selected', () => {
    expect(filterHistoricalInstruments(instruments, instruments.map(item => item.symbol), false)).toEqual(instruments);
  });

  it('returns no instruments after clear all', () => {
    expect(filterHistoricalInstruments(instruments, [], false)).toEqual([]);
  });

  it('excludes Bitcoin without removing other selected history', () => {
    expect(filterHistoricalInstruments(instruments, instruments.map(item => item.symbol), true).map(item => item.symbol))
      .toEqual(['AAVEUSD', 'ETHUSD', 'USDTUSD']);
  });

  it('retains an individually selected historical-only USDTUSD series', () => {
    expect(filterHistoricalInstruments(instruments, ['USDTUSD'], false)).toEqual([{ symbol: 'USDTUSD' }]);
  });
});
