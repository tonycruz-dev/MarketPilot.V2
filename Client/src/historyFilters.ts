export type HistoricalInstrumentFilter = { symbol: string };

export function filterHistoricalInstruments<T extends HistoricalInstrumentFilter>(
  instruments: readonly T[],
  selectedSymbols: readonly string[],
  excludeBitcoin: boolean,
): T[] {
  const selected = new Set(selectedSymbols);
  return instruments.filter(item => selected.has(item.symbol) && !(excludeBitcoin && item.symbol === 'BTCUSD'));
}
