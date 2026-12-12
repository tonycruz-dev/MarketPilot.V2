# Portfolio Case Study — MarketPilot V2

## Project

MarketPilot V2 is an owner-operated financial research and analytics application developed to make historical and current account observations easier to inspect without conflating currencies, data sources, or financial metrics.

## Background and evolution

The work began alongside the existing MarketPilot V1 application and a separate visual investigation prototype. V2 developed into a separately structured ASP.NET Core API and React client, retaining a read-only mapping for historical records while introducing distinct Identity and snapshot stores. The V1 repository and the early prototype remain separate; their code and Git history were not merged into this project root.

## Engineering decisions

- A modular monolith keeps API operations, auth, analytics, and scheduled collection in one deployable host while maintaining Core and Infrastructure boundaries.
- Historical tables are queried read-only, with legacy financial values retaining their documented unrealised P/L meaning.
- Snapshot collection uses provider-specific runs, typed fields, data-quality warnings, bounded retries, cancellation, UTC hour bucketing, SQL application locks, and unique-key idempotency.
- OANDA GBP accounts and Alpaca USD Paper positions remain separate in UI and calculations.
- ASP.NET Core Identity, roles, anti-forgery, MFA, account administration, and a distinct provisioning utility provide an owner-managed access model.
- React/TypeScript supports a public homepage and a responsive authenticated analytics workspace.
- Server-side GitHub Copilot uses an approved tool surface; unrestricted code, shell, DB, and trading tools are excluded.

## Challenges addressed

- Preserving meaning and timestamp/currency limits of older data.
- Preventing incomplete account runs from masquerading as complete totals.
- Distinguishing provider failures from same-hour duplicate skips.
- Ensuring authenticated mutations refresh anti-forgery tokens across session transitions.
- Keeping investigation data and financial exports out of the browser bundle and source control.

## Verified status and limits

Automated verification has passed locally: 91 .NET tests, 25 React tests, Release builds, and package audits. Current local API/frontend and hourly Development collection have been verified. Owner MFA enrollment and live Copilot conversation still require owner confirmation. This is not a live-trading product, not a production-readiness claim, and carries no security certification. No public deployment or published market-price API is claimed.

## AI-assisted development transparency

AI tools were used as development assistance for investigation, documentation, and implementation tasks. Architecture decisions, code review, test execution, data boundaries, and owner approvals remain part of the engineering process. Do not claim that generated output was independently authored without AI assistance.

## Portfolio screenshot candidates

Use [the screenshot checklist](portfolio/Portfolio-Screenshot-Checklist.md). Prefer public homepage sections, sanitized charts, synthetic CI/demo data, neutral User Management examples, and placeholder credentials. Never publish live balances, account identifiers, emails, MFA setup, broker responses with private values, or production configuration.
