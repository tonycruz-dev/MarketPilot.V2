# Changelog

This changelog records notable project milestones. Detailed historical phase notes are retained under `docs/development-history/` for local reference and are excluded from source publication until sanitized.

## Unreleased — Phase 8A.5 public-source preparation

- Added a full-history Gitleaks scan and NuGet/npm vulnerability checks to CI.
- Generalized database and schema configuration, preserving owner-specific values only in ignored local Development settings.
- Added the approved MIT licence, third-party notices, and contribution/security guidance.
- Removed the unreferenced hero image and unused starter assets, and replaced the favicon with an original MarketPilot SVG; source-tree and history scans are required before publication.

## Phase 8A.4

- Copied the current React application to `Client/`, preserving the original source directory.
- Added technical and portfolio documentation, a synthetic-data CI fixture, and repository hygiene.
- No production, broker, database schema, or financial record changes.

## Phase 8A.3

- Activated the latest local Release API and verified health, readiness, public route, and anonymous API rejection.
- Automated suites passed; owner MFA enrollment and live Copilot checks remain pending.
