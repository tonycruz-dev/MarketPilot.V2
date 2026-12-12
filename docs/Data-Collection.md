# Data Collection

The Development worker is configured for an exact 60-minute UTC schedule and is currently enabled locally. It performs read-only OANDA Practice account and Alpaca Paper account/position requests; it does not place trades. Collection status is recorded by provider and run. Individual provider errors are isolated and sanitized.

The collector validates the snapshot destination against the approved LocalDB server/database, uses SQL application locks to prevent overlap, and uses unique hour/account and hour/instrument keys for repeat-safe inserts. It writes only through the distinct snapshot context. A same-hour duplicate is skipped and is not interpreted as a provider failure or as a new persisted observation. Partial and stale statuses remain visible; warning counts and missing fields must be considered before treating a provider's portfolio as complete.

```mermaid
flowchart LR
  Timer[Hourly UTC worker] --> Bucket[Select exact current UTC hour]
  Bucket --> Lock[Acquire SQL application lock]
  Lock --> OANDA[Read OANDA Practice accounts]
  OANDA --> ValidateO[Validate account set and fields]
  ValidateO --> MapO[Map GBP metrics, retain nulls and warnings]
  Lock --> Alpaca[Read Alpaca Paper account and positions]
  Alpaca --> ValidateA[Validate expected account and positions]
  ValidateA --> MapA[Map USD metrics, retain nulls and warnings]
  MapO --> Record[Write run, snapshots and sanitized errors]
  MapA --> Record
  Record --> Unique[Unique UTC-hour keys prevent duplicates]
  Unique --> Health[Data Health and authenticated dashboards]
```

OANDA values are reported in GBP for the configured index-account set, excluding the Primary account. Alpaca Crypto Demo uses USD and the eight expected positions. Currency totals are not combined. Provider market data is not sent to Copilot unless separate explicit disclosure gates are enabled.

No automatic production collection or production database connection is configured by this documentation. Local fixture and migration scripts are not collection configuration.
