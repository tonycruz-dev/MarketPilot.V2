# Database

## Contexts and boundaries

| Context | Purpose | Write behavior |
| --- | --- | --- |
| `LegacyHistoryDbContext` | Maps historical `AccountDisplays`, `AccountDisplayCryptos`, and reference tables | No-tracking, migration-excluded mappings; every `SaveChanges` overload throws. Use a SELECT-only principal. |
| `MarketPilotIdentityDbContext` | ASP.NET Core Identity and security audit records in `dbo` | Application identity writes; use a restricted local/application Identity principal. |
| `FinancialSnapshotDbContext` | V2 providers, accounts, instruments, collection runs, errors, account/position snapshots | Collection service writes through its own configured snapshot connection; the worker validates the approved Development LocalDB destination. |

Development database connections, schema names, and the approved local database target are supplied through ignored Development settings, User Secrets, or environment variables and are not committed. Snapshot writes require Windows authentication and a configured LocalDB instance/database allowlist. CI uses an isolated synthetic LocalDB fixture. The application does not connect to production as part of its build or test workflow.

```mermaid
erDiagram
  DailyFinancials ||--o{ AccountDisplays : categorizes
  BrokerProvider ||--o{ BrokerAccount : provides
  BrokerProvider ||--o{ CollectionRun : collects
  BrokerAccount ||--o{ AccountSnapshot : has
  CollectionRun ||--o{ AccountSnapshot : contains
  AccountSnapshot ||--o{ PositionSnapshot : contains
  TradingInstrument ||--o{ PositionSnapshot : represents
  CollectionRun ||--o{ CollectionError : records
```

Legacy crypto observations do not provide a verified foreign-key/account relation. Historical currency and timezone are also not stored in those records.

## Migrations

Identity foundation and snapshot migrations are maintained as separate EF Core context lineages under `MarketPilot.Infrastructure`. Application startup does not run migrations. Any future migration must be scripted, reviewed, backed up, rehearsed on a disposable copy, and separately approved. Do not apply the CI fixture SQL to a real database.

## Backup and retention

Backups and local exports are excluded by `.gitignore`. Configure database retention, encryption, restore drills, access review, and least-privilege grants before production deployment. Do not include a backup in a source archive or CI artifact.
