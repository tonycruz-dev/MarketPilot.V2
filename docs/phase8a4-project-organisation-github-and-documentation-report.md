# Phase 8A.4 — Project Organisation, GitHub and Professional Documentation

**Date:** 12 December 2026  
**Target:** `C:\path\to\MarketPilot.V2`  
**Scope:** Local Development project organization. No production access, deployment, broker action, or existing-database migration.

## Executive summary

The running React application was found under `src/MarketPilot.Web`, not solely in the earlier investigation prototype. It was copied to the requested `Client/` directory without deleting the original. The backend, libraries, solution, tests, and Identity Provisioner were already within the target root and remain in their existing architectural locations. The complete app now builds and runs from the consolidated target root at the requested ports.

Professional project documentation, safe configuration examples, local start scripts, repository ignore rules, a synthetic-data CI workflow, and a source-relocation plan are prepared. All 91 .NET tests and 25 React tests pass; Release builds succeed. A fresh LocalDB CI fixture was authored but not run against the developer database.

The target directory had no Git history or remote. A separate V1 repository has pre-existing modifications and was not changed. GitHub CLI is unavailable, so an existing private owner repository could not be checked. No remote was created and no source was pushed. Owner approval is required before those actions.

## Original structure and relocation plan

| Component | Verified original location | Result |
| --- | --- | --- |
| Current React/TypeScript app | `src/MarketPilot.Web` | Copied to `Client/`; original retained unchanged and ignored by the new root Git repo. |
| Earlier V2 design prototype | `C:\Developer\Markets\GlobalMarketRaceAPI\v2-investigation\prototype` | Left in the separate V1 checkout; not used as current production source and not copied. |
| Existing V1 API | `C:\Developer\Markets\GlobalMarketRaceAPI\GlobalMarketRaceAPI` | Left untouched. |
| V1 Angular client | `C:\Developer\Markets\GlobalMarketRaceAPI\client` | Left untouched. |
| V2 API | `src/MarketPilot.Api` | Already under target root; retained. |
| Backend libraries | `src/MarketPilot.Core`, `src/MarketPilot.Infrastructure` | Already under target root; retained. |
| Solution | `MarketPilot.V2.sln` | Retained; contains API, libraries, tests, and Identity Provisioner. React is intentionally a separate Vite app and was not added as a .NET solution project. |
| Tests | `tests/MarketPilot.UnitTests`, `tests/MarketPilot.IntegrationTests` | Retained. |
| Identity utility | `tools/MarketPilot.IdentityProvisioner` | Retained. |
| EF migrations | `src/MarketPilot.Infrastructure/Data/{IdentityMigrations,Snapshots/Migrations}` | Retained without modification. |
| Development settings | API Development appsettings and API User Secrets | Local overrides are ignored; UserSecretsId values are preserved. |
| Startup | API launch profile, Vite settings | API launch profile now targets 5196; root scripts start the API and Vite client on 5196/5175. |

The additive plan is preserved in [the relocation plan](phase8a4-source-relocation-plan.md). `Client/` was created only after confirming the destination did not exist. Generated `node_modules`, `dist`, and test output were not copied. No source was deleted or overwritten. The current app and older prototype are distinct versions; the older prototype's package set and feature surface are not used by the running V2 application.

The API and Identity Provisioner both retain UserSecretsId `marketpilot-v2-localhistory-20261209`; the provisioner project is configured to use the same store. No secret values were read, copied, or printed. Local connection configuration is absent from tracked appsettings; server-side local configuration remains outside Git. The API startup helper changes its working directory to the API project so Development configuration is loaded correctly. The provisioner was not run because it can create an administrator account; no account was created by this task.

## Final structure

```text
MarketPilot.V2/
  Client/                         Current React, TypeScript, Vite app and lockfile
  src/MarketPilot.Api/            ASP.NET Core API and endpoints
  src/MarketPilot.Core/           Financial core logic/contracts
  src/MarketPilot.Infrastructure/ EF Core contexts, providers and migrations
  tests/                          Unit and API integration tests
  tools/MarketPilot.IdentityProvisioner/
  tools/ci/                       Synthetic LocalDB test fixture
  docs/                           Current architecture, setup, security and portfolio docs
  docs/development-history/       Local copies of original phase reports; gitignored
  .github/workflows/ci.yml
  MarketPilot.V2.sln
  README.md, CHANGELOG.md, SECURITY.md, .gitignore, .editorconfig
```

The old `src/MarketPilot.Web` folder remains locally for review and rollback. It is excluded from the new repository to avoid committing two copies. All 36 existing phase report files remain at their original paths; byte-preserving local copies are also organized under `docs/development-history/`. The phase reports, old SQL scripts, screenshot archive, local settings, database artifacts, and development history are excluded from the initial publication set until individually sanitized. Current documentation replaces old startup/path instructions.

## Git and GitHub

- No `.git` existed at the target root; there was therefore no V2 history to preserve, rewrite, or scan. A new local `main` repository and clean initial commit were prepared after staging review.
- `C:\Developer\Markets\GlobalMarketRaceAPI` is a separate V1 Git checkout on `master`, with 14 pre-existing modified/untracked entries. It was not edited, reset, cleaned, merged, or used as the V2 repository.
- The target does not inherit the V1 repository's history or remote. No nested repository was found inside the target application.
- GitHub CLI is not installed and no GitHub repository connector was available. The existence of a private repository in the owner's account could not be verified.
- Proposed destination: owner’s existing GitHub account / `MarketPilot.V2` / **Private**. Remote creation and push remain pending explicit owner approval. No public repository, remote, deployment, or LinkedIn content was created or published.
- The repository ignore policy covers .NET and IDE outputs, npm dependencies/builds, environment files, appsettings overrides, secrets, certificates/keys, Data Protection keys, databases/backups, logs, private exports, screenshots, and unreviewed reports. Lockfiles for the actual frontend are retained at `Client/package-lock.json`. The empty root `package-lock.json` is left on disk but ignored.
- Initial commit content should include current source, tests, solution/build metadata, current technical docs, portfolio drafts, CI workflow, and safe examples. It must exclude local financial records, unreviewed reports, database scripts, local settings, and generated artifacts.

**Commit/remote state:** A fresh local `main` repository contains one initial commit; it has no configured remote. The commit used the already configured local Git identity, whose email is not a GitHub noreply address; its value was not printed. Review the author identity and choose an address suitable for private repository collaborators before pushing. The owner's GitHub account/repository ownership remains unverified.

## Security review

The new V2 target had no Git history. A pattern-based source-and-document scan found no private-key blocks, credential assignments, bearer-token literals, or personal email-address literals in the current source candidate. The few generic password-pattern matches were UI labels and test-only placeholders, not usable credentials. API appsettings contains no broker, Copilot, database, or email secret values. The User Secrets store was not read during this work. Gitleaks is not installed in this environment, so run a dedicated secret scanner over the exact commit tree before remote publication.

Original Phase 2–8A reports and local screenshots were preserved locally but not individually sanitized for publication; they are explicitly ignored. Private histories and financial data are not copied into the CI fixture. The earlier prototype and V1 Git history are outside the V2 publish set. No automated credential rotation was performed.

Before remote creation, run a secret scanner on the exact staged tree and review the full commit diff. If any secret is later found in a committed history, pause publication and coordinate a remediation plan; do not rewrite or rotate automatically.

## Documentation and diagrams

Created or consolidated:

- `docs/Architecture.md` — current component/request architecture, auth flow, data relationships, and proposed deployment view.
- `docs/Getting-Started.md`, `docs/Database.md`, `docs/API.md`, `docs/Authentication.md`, `docs/Security.md`.
- `docs/AI-Integration.md`, `docs/Data-Collection.md`, `docs/Financial-Metrics.md`, `docs/Testing.md`.
- `docs/Deployment.md`, `docs/Roadmap.md`, `docs/Portfolio-Case-Study.md`.
- `docs/portfolio/LinkedIn-Project-Description.md`, `LinkedIn-Announcement.md`, and `Portfolio-Screenshot-Checklist.md`.
- Root `README.md`, `CHANGELOG.md`, `SECURITY.md`, `.gitignore`, `.editorconfig`, and `src/MarketPilot.Api/appsettings.Example.json`.

Mermaid diagrams distinguish the current API, React client, Identity/legacy/snapshot stores, read-only provider collection and Copilot tool flow from an unimplemented future hosting concept. Portfolio drafts are unpublished and avoid claiming production readiness, live trading, security certification, or unsupported AI/financial capability.

## CI workflow

`.github/workflows/ci.yml` runs restore, Release build, the complete .NET test suite, frontend `npm ci`, all React tests, and the production frontend build. It uses a Windows Server 2022 hosted runner because integration tests use SQL Server LocalDB. The official runner image inventory lists the LocalDB runtime and SQL command-line utilities ([Windows runner image](https://github.com/actions/runner-images/blob/main/images/windows/Windows2022-Readme.md)). Local validation caught and removed a VSTest-only `--logger` flag that Microsoft.Testing.Platform does not support. The corrected workflow YAML parses locally, and its exact `dotnet test --solution` command passed all 91 tests locally. The GitHub-hosted workflow itself was not run because no owner-approved remote exists.

`tools/ci/create-synthetic-history.sql` creates a named disposable fixture with deterministic synthetic rows and refuses to replace an existing DB. It is intended only for a fresh CI LocalDB instance. It was **not run** against the local Development database. CI disables scheduled collection, Copilot, and provider access and needs no broker, production, email, or paid AI credentials. Workflow execution remains unverified until an approved GitHub remote exists.

## Post-relocation verification

- .NET restore and Release solution build: succeeded; six projects; **0 warnings, 0 errors**.
- Complete .NET test suite: **91 passed, 0 failed, 0 skipped** (24 unit, 67 integration).
- React tests from `Client/`: **25 passed** across 7 files.
- React production build from `Client/`: succeeded. Existing Vite advisory: `installCanvasRenderer` chunk is 553.03 kB (>500 kB threshold).
- NuGet transitive vulnerability audit: no vulnerable packages reported across six projects.
- `npm audit --omit=dev`: 0 vulnerabilities.
- Root PowerShell API and frontend startup scripts parse successfully. Frontend was restarted from `Client/` using the new root script.
- API PID **405044** remains on `127.0.0.1:5196`; frontend PID **392644** is running Vite from `Client/` on `127.0.0.1:5175`. Exactly one listener per port.
- Public client `/`, API `/health/live`, `/health/ready` and same-origin `/health/ready` through Vite returned HTTP 200. CSRF token endpoint returned HTTP 200. Anonymous protected AI and user-management endpoints returned HTTP 401.
- Direct, read-only local snapshot query confirmed the worker completed its 23:00 UTC collection: OANDA and Alpaca runs were both `Partial` with eight data-quality warnings each. OANDA had eight accounts/eight positions; Alpaca had one Crypto Demo account/eight positions. The latest warning categories were OANDA `DataQuality` and Alpaca `ZeroCostBasis`; no values were copied into this report. The worker is running, but those observations must not be presented as complete provider portfolios.
- Full tests included an existing authentication integration test that creates a uniquely named disposable LocalDB, applies its Identity migration there, and drops it in `finally`. A read-only post-test query found no leftover authentication test database; the existing target database Identity migration-history row count remains one. No migration was applied to the existing Development database by this organization task.
- Existing database connection and historical data remained accessible through the running local API/data path. No production database was contacted and no financial records were changed.

HTTP route checks verified the public shell and proxy/API health, not visual rendering of every page. The public TradingView widget JavaScript endpoints for advanced chart, ticker tape, events, and timeline returned HTTP 200; actual widget rendering was not visually inspected in a browser during this operation. Live Identity sign-in/MFA and Copilot conversation checks continue to require owner participation as recorded in the local-only Phase 8A.3 report archive.

## Outstanding approvals and work

1. Owner to review repository name, private visibility, selected Git author/email, intended initial commit file list, and approve GitHub remote creation and push.
2. A GitHub authenticated session/CLI must be available to check whether the private `MarketPilot.V2` repository already exists and who owns it.
3. Sanitize or continue excluding all historical phase reports and private screenshot artifacts before any broader sharing.
4. Complete permanent Administrator MFA enrollment, repeated MFA sign-in, and live GPT-6 Luna prompt/streaming checks with the owner (detailed Phase 8A.3 notes remain in the local-only report archive); only then request separate approval to retire Development token authentication.
5. Review latest partial provider warnings and data freshness before treating the 23:00 collection as complete. No account totals were synthesized from mixed/incomplete observations.
6. Retain Phase 8A production requirements: database least privilege, production email, protected persistent Data Protection configuration, CSP hardening, coordinated credential rotation, and security review.

Phase 8B has not started. The target remains a local Development/portfolio project, not production-ready.
