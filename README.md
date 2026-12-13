# MarketPilot V2

MarketPilot is a financial market research and portfolio analytics application. Version 2 brings the public market homepage and authenticated owner workspace into a modular ASP.NET Core and React solution, while keeping historical source data, current paper-account snapshots, and market-reference data clearly separated.

> **Development project:** This is not a live-trading platform and is not represented as production-ready. Provider integrations use OANDA Practice and Alpaca Paper accounts. The application does not place or manage trades.

## What it does

- Public market homepage with global benchmark summaries, financial research links, and attributed third-party TradingView widgets.
- Private workspace for GBP OANDA CFD index accounts and USD Alpaca Crypto Demo Paper positions.
- Historical performance exploration with hourly, daily, weekly, monthly, yearly, and all-time aggregation where source observations support it.
- Financial analytics that preserve metric meaning, currency boundaries, observation time, freshness, completeness, and reconciliation differences.
- Hourly provider snapshot collection with bounded retries, per-provider status, idempotent hourly buckets, and local Data Health reporting.
- Authenticated account management, roles, anti-forgery protection, two-stage sign-in, and optional authenticator MFA.
- GitHub Copilot SDK conversation experience using a configurable model and the preferred `gpt-6-luna` model when available; approved server-side financial research tools are allow-listed.

The historical legacy field `TotalAmount` represents a stored unrealised P/L observation. It is not account NAV, cash balance, market value, realised P/L, or total return. Historical account currency and timezone are not embedded in the legacy observations. See [Financial Metrics](docs/Financial-Metrics.md).

## Technology

- .NET 11 / ASP.NET Core minimal APIs, EF Core, ASP.NET Core Identity, SQL Server.
- React, TypeScript, Vite, React Router, ECharts, Vitest.
- OANDA Practice and Alpaca Paper read-only provider APIs.
- `Microsoft.Copilot.SDK` for server-side GitHub Copilot integration.
- GitHub Actions CI, Windows runner for LocalDB-backed integration tests.

## Architecture

MarketPilot is currently a modular monolith. The API hosts authentication, read-only historical queries, analytics, public market metadata, provider connectivity, hourly collection, and AI research endpoints. Core holds financial calculation contracts; Infrastructure owns EF Core contexts and provider persistence. React is a separate Vite application under `Client/`.

```mermaid
flowchart LR
  Browser[Public site / authenticated workspace] -->|same-origin API calls| Api[ASP.NET Core MarketPilot.Api]
  Api --> Identity[(SQL Server: dbo Identity)]
  Api --> Legacy[(SQL Server: dbo legacy history, read-only)]
  Api --> Snapshots[(SQL Server: dbo financial snapshots)]
  Collector[Hourly collection worker] -->|read-only account and position requests| OANDA[OANDA Practice]
  Collector -->|read-only account and positions requests| Alpaca[Alpaca Paper]
  Collector --> Snapshots
  Api --> Copilot[GitHub Copilot SDK]
  Api --> Research[Allow-listed official research sources]
```

Current architecture and planned hosting are separated in [Architecture](docs/Architecture.md) and [Deployment](docs/Deployment.md).

## Local development

Prerequisites: .NET SDK pinned by `global.json`, Node.js 22+, npm, Visual Studio or another .NET-capable editor, and SQL Server LocalDB for full integration tests.

1. Configure server-side secrets using the project User Secrets ID documented in [Getting Started](docs/Getting-Started.md). Never put credentials in React variables or tracked JSON.
2. Restore and run the API from the API project directory so Development settings and User Secrets resolve correctly:

   ```powershell
   dotnet restore .\MarketPilot.V2.sln
   .\tools\start-api.ps1
   ```

3. In another terminal, start the frontend:

   ```powershell
   .\tools\start-frontend.ps1
   ```

The standard development ports are API `http://127.0.0.1:5196` and frontend `http://127.0.0.1:5175`. The API launch profile remains configurable; set `ASPNETCORE_URLS` to use the documented port. The startup script proxies the frontend to 5196 and does not inject an authentication token.

## Build and test

```powershell
dotnet restore .\MarketPilot.V2.sln
dotnet build .\MarketPilot.V2.sln --configuration Release
dotnet test --solution .\MarketPilot.V2.sln --configuration Release
Push-Location .\Client
npm ci
npm test -- --run
npm run build
Pop-Location
```

Full integration tests need a disposable LocalDB instance with synthetic test history. `tools/ci/create-synthetic-history.sql` is only for an isolated CI fixture; it is not application data and must never be run against a development or production database. CI does not use broker credentials, production databases, or paid Copilot requests.

## Security and data handling

- Broker calls are read-only; paper accounts are used for provider connectivity.
- Private financial APIs require authentication and authorization. CSRF protection applies to cookie-authenticated mutations.
- Broker, Copilot, email, database, and Data Protection secrets remain server-side.
- AI tools are allow-listed; shell, filesystem mutation, database administration, and trading tools are not exposed.
- Private portfolio and restricted provider data disclosure to Copilot remain disabled unless separately approved.
- Historical legacy EF mapping is read-only. No migration is applied automatically.
- CI uses synthetic history. Historical phase reports and local financial artifacts are retained locally and excluded from the initial repository commit pending sanitization.

See [Security](docs/Security.md), [Authentication](docs/Authentication.md), and [AI Integration](docs/AI-Integration.md).

## Current status and limitations

The local Development application, hourly collection, account authentication infrastructure, historical analytics, public homepage, and AI integration are implemented. Automated verification has passed locally; CI workflow execution and owner MFA/live-Copilot confirmation remain outstanding. Phase 8A is not complete until permanent administrator MFA, repeated sign-in, live GPT-6 Luna checks, and Development-auth retirement approval are resolved. Production email, persistent production Data Protection keys/certificate, least-privilege database principals, CSP review, credential rotation, and deployment hardening remain future requirements.

Market data may be stale when providers or markets are unavailable. An empty series is not replaced with fabricated prices. Financial calculations and their limitations are documented in [Financial Metrics](docs/Financial-Metrics.md).

## Documentation

- [Architecture](docs/Architecture.md) · [Getting Started](docs/Getting-Started.md) · [Database](docs/Database.md) · [API](docs/API.md)
- [Authentication](docs/Authentication.md) · [Security](docs/Security.md) · [AI Integration](docs/AI-Integration.md)
- [Data Collection](docs/Data-Collection.md) · [Financial Metrics](docs/Financial-Metrics.md) · [Testing](docs/Testing.md)
- [Deployment](docs/Deployment.md) · [Roadmap](docs/Roadmap.md) · [Portfolio Case Study](docs/Portfolio-Case-Study.md)
- [Changelog](CHANGELOG.md) · [Security policy](SECURITY.md) · [Portfolio material](docs/portfolio/)

## Licence and third-party services

Original MarketPilot V2 source is licensed under MIT; see [`LICENSE`](LICENSE). The MIT licence does not grant rights to broker services, licensed financial data, TradingView content, or GitHub Copilot usage. See [Third-Party Notices](THIRD-PARTY-NOTICES.md).

The application uses demo and paper-trading integrations. Alpaca market data and OANDA licensed material must not be redistributed through a public deployment without applicable written permission. TradingView widget attribution must remain visible. The application is not production-ready. See [Security](SECURITY.md) and [Contributing](CONTRIBUTING.md).
