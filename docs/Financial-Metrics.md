# Financial Metrics

Every value must carry its source, currency, observation time, status/freshness, and metric definition. GBP OANDA and USD Alpaca values remain separate.

## Legacy history

`AccountDisplays.TotalAmount` and `AccountDisplayCryptos.TotalAmount` store legacy unrealised profit/loss snapshots. They are not NAV, account balance, position market value, realized performance, or total return. Historical row currency, account attribution for every crypto record, and timestamp timezone are not guaranteed by the legacy schema. Historical `USDTUSD` remains a historical symbol, not a current open position.

## Current provider snapshot fields

The V2 snapshot model retains provider fields separately: OANDA balance, NAV, realized/unrealised P/L, margin, financing and position values; Alpaca equity, cash, buying power, crypto buying power and position values/cost basis/P&L when returned. Missing fields remain null and are marked for data quality. Metrics should only be reconciled when account set, currency, and observation timestamp align.

Current aggregate change and account comparison calculations are served by analytics APIs and preserve differences; a rounding difference is not silently discarded. Incomplete account runs must not be shown as complete portfolio totals. Never combine observations from different collection times to manufacture a complete portfolio.

## Demonstration and synthetic data

Synthetic chart preview is separate and visibly labeled. CI fixture observations are generated solely for tests and are never returned by the live app. Do not publish real account screenshots; use synthetic or deliberately sanitized data for a portfolio presentation.
