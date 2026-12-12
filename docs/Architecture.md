# Architecture

## Current architecture

MarketPilot V2 is a modular monolith. The HTTP API is the host for requests and the single hourly worker. The separate React SPA uses the API's same-origin endpoints through Vite in local development. ASP.NET Core Identity owns application identity; legacy history is mapped read-only; snapshot persistence is a separate context and connection.

```mermaid
flowchart TB
  subgraph Client[Client: React / TypeScript / Vite]
    Public[Public homepage]
    Workspace[Authenticated workspace]
    Charts[Analytics and history charts]
    AiUi[MarketPilot AI]
  end
  subgraph Api[MarketPilot.Api: ASP.NET Core]
    Auth[Identity endpoints and authorization]
    History[Historical and analytics APIs]
    Providers[Read-only provider clients]
    Worker[Hourly snapshot worker]
    Research[Official public research]
    Copilot[Copilot SDK and approved tools]
  end
  IdDb[(dbo Identity tables)]
  Legacy[(dbo legacy history)]
  Snapshot[(dbo V2 financial snapshot tables)]
  Oanda[OANDA Practice]
  Alpaca[Alpaca Paper]
  GitHub[GitHub Copilot subscription]
  Public --> Auth
  Workspace --> Auth
  Charts --> History
  AiUi --> Copilot
  Auth --> IdDb
  History --> Legacy
  History --> Snapshot
  Worker --> Providers
  Providers --> Oanda
  Providers --> Alpaca
  Worker --> Snapshot
  Research --> Copilot
  Copilot --> GitHub
```

## Request and data paths

```mermaid
sequenceDiagram
  participant Browser
  participant API as ASP.NET Core API
  participant Identity as Identity database
  participant Legacy as Read-only history
  participant Snapshots as Snapshot store
  participant Provider as Paper / Practice provider
  Browser->>API: Fetch CSRF token; authenticate with cookie
  API->>Identity: Validate account, roles and second factor
  Browser->>API: Authorized analytics / history request
  API->>Legacy: Read legacy observations
  API->>Snapshots: Read collection snapshots
  Note over API,Provider: Background worker makes bounded read-only requests once per UTC hour
  API->>Provider: Account and position queries
  Provider-->>API: Provider response and observation time
  API->>Snapshots: Persist idempotent collection result
```

## Authentication and authorization flow

```mermaid
sequenceDiagram
  participant User
  participant React
  participant API
  participant Identity
  User->>React: Sign-in form
  React->>API: Obtain anti-forgery request token
  React->>API: Password sign-in with anti-forgery header
  API->>Identity: Validate password and account state
  alt MFA enabled
    API-->>React: MFA challenge; no completed session yet
    User->>React: Authenticator or recovery code
    React->>API: Complete second-stage sign-in with fresh token
    API->>Identity: Validate second factor
  end
  API-->>React: Secure session cookie and identity summary
  React->>API: Authorized request with cookie and anti-forgery token
```

Server-side role and permission policies remain authoritative. Temporary Development bearer compatibility is still present and awaiting retirement approval after owner MFA verification.

## Snapshot relationships

```mermaid
erDiagram
  BrokerProvider ||--o{ BrokerAccount : owns
  BrokerProvider ||--o{ CollectionRun : collects
  BrokerAccount ||--o{ AccountSnapshot : observed
  CollectionRun ||--o{ AccountSnapshot : produces
  AccountSnapshot ||--o{ PositionSnapshot : contains
  TradingInstrument ||--o{ PositionSnapshot : identifies
  CollectionRun ||--o{ CollectionError : records
  DailyFinancials ||--o{ AccountDisplays : defines
```

The first group is the V2 snapshot model. `DailyFinancials` and `AccountDisplays` are existing legacy history tables; the diagram does not imply that every legacy relationship is available for cryptocurrency rows.

## Future hosting concept (not deployed)

```mermaid
flowchart LR
  User[Browser] --> Edge[HTTPS reverse proxy / WAF, proposed]
  Edge --> Web[Static React hosting, proposed]
  Edge --> Api[ASP.NET Core API, proposed]
  Api --> Db[(Managed SQL Server with least-privilege identities, proposed)]
  Api --> Secrets[Managed secret store, proposed]
  Api --> Providers[OANDA Practice / Alpaca Paper]
  Api --> Copilot[GitHub Copilot SDK, licensing to be confirmed]
```

No cloud hosting, public deployment, WAF, managed database, or automated production release is implemented by this project setup.
