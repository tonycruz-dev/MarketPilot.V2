# Phase 8A — Authentication, Authorisation and Application Security

Date: 12 December 2026

## Summary

Phase 8A implementation and isolated verification are complete. Permanent ASP.NET Core Identity cookie authentication, server-side permission checks, user administration, account recovery and application security controls have been implemented. The Identity schema was rehearsed against a disposable LocalDB only. **No Identity migration was applied to the primary local financial database or hosted production.** The currently running API remains the pre-Phase-8A build; replacing it before the primary migration has separate owner approval would make the new login flow unusable. Existing data collection and browser access were left intact.

## Existing authentication findings

Before this phase, the V2 workspace used a temporary Development bearer access token, stored by the browser in sessionStorage. It was registered for Development only but did not supply permanent user identity, role-based permissions, account recovery, lockout or MFA. Existing route checks largely treated the temporary Viewer as sufficient, including endpoints that need distinct private portfolio, Analyst, Copilot or Administrator gates. The application already had a separate Identity context foundation and Data Protection configuration points, but no permanent sign-in flow, Identity migration, user/role model, or user-management interface. Public and private React route behavior depended on the temporary token.

The existing API process on port 5196 was not restarted. It predates the new endpoints; `/api/v2/auth/csrf` and `/health` returned 404. The existing frontend on port 5175 returned HTTP 200. This confirms service reachability, not the new authentication flow.

## Implemented architecture

- ASP.NET Core Identity SQL Server store on a dedicated `MarketPilotIdentityDbContext`, with `MarketPilotUser`, `IdentityRole`, `dbo` schema and a separate `dbo.__MarketPilotIdentityMigrationsHistory` table. The context requires `ConnectionStrings:MarketPilotIdentity`; the legacy financial connection remains separate and read-only.
- Secure password hashing through Identity; email/password login; remember-me cookie; generic login and password-reset responses; failed-login lockout; password change and reset; email confirmation/invitation token flow; authenticator TOTP setup/verification, recovery-code generation and recovery-code redemption.
- HTTP-only `MarketPilot.Auth` cookie, 8-hour session, SameSite Strict, secure outside Development, security-stamp validation, disabled-user rejection and revocation through stamp changes. Unsafe cookie-authenticated requests require antiforgery validation via `X-CSRF-TOKEN`.
- Server-side role and permission policies. Authentication alone grants no private financial, Copilot or administration access.
- Administrator-only user management, role/grant assignment, disable/enable, invitation, session revocation, and sanitized audit events. There is no public self-registration.
- Public sign-in supports email, password reveal, remember me, forgot/reset password, confirmation and optional two-factor/recovery code. A safe local return path is enforced. The legacy token remains in a Development-only expandable path during transition; it does not gain Admin or Copilot access and only receives private portfolio permission when explicitly enabled for Development.
- The React API client uses credentialed cookies and antiforgery tokens. It does not put permanent auth tokens in localStorage. The old temporary token remains in sessionStorage solely for the Development transition.

## Role and permission matrix

| Capability | Administrator | Analyst | Viewer |
| --- | --- | --- | --- |
| Public homepage and public market/research content | Yes | Yes | Yes |
| Read private broker portfolio and financial analytics | Only with explicit private-portfolio grant | Only with explicit private-portfolio grant | Only with explicit private-portfolio grant |
| Market Intelligence / market-data protected endpoints | Yes | Yes | No |
| MarketPilot AI | Only with explicit Copilot grant | Only with explicit Copilot grant | No |
| Data Health and manual snapshot controls | Yes | No | No |
| User administration and AI usage administration | Yes | No | No |

Frontend navigation reflects the signed-in identity, but every protected API endpoint also checks its server-side policy. Viewer does not imply private account or Copilot permission. Public financial research endpoints expose public-source content only.

## Protected API and AI controls

Protected route groups were classified by data sensitivity: historical/analytics/providers/intelligence use the private portfolio policy; Market Data requires Analyst-or-higher; AI requires the explicit Copilot grant; manual collection/Data Health and usage administration require Administrator. AI rate limiting is keyed by authenticated user. Existing GPT-6 Luna/GitHub Copilot behavior and restricted read-only tools remain; provider market-data and private portfolio disclosure remain disabled. The Development bearer cannot operate in Production, is explicitly disableable, cannot be Administrator and cannot bypass Copilot disclosure restrictions.

No shell, filesystem, SQL administration, trading or unrestricted agent tools were granted. Conversations remain isolated according to the existing per-user/session design. The application does not accept anonymous AI requests.

## Identity migration and rehearsal

The Identity migration and reviewed SQL are in:

- `src/MarketPilot.Infrastructure/Data/IdentityMigrations/20261212195025_MarketPilotIdentityFoundation.*`
- `docs/phase8a-identity-migration.sql`

The SQL script creates only Identity roles/users/claims/logins/tokens, the sanitized security-audit table, indexes and the dedicated Identity migration history table. It does not alter financial tables, data or V2 snapshot tables.

The migration was applied, rolled back and reapplied against the uniquely named disposable LocalDB `MarketPilotIdentityVerify_Phase8A_20261212`; the first apply created nine Identity-owned objects, rollback left no Identity objects, and reapply succeeded. That disposable database was then removed. An automated integration-test database also exercises migrations and is dropped after tests. No SQL migration or write was run against the existing primary financial database or production.

The prepared migration must be reviewed and separately approved before applying to the primary local database. Startup does not automatically migrate.

## Initial administrator provisioning

A console provisioner is provided at `tools/MarketPilot.IdentityProvisioner`. It reads the configured User Secrets store, accepts the email and password interactively (password is hidden and entered twice), validates the exact approved LocalDB target, refuses to migrate, and creates roles plus the initial administrator only when the Identity tables already exist. It asks separately for private-portfolio and Copilot grants; both default to no. It does not print secrets or passwords.

After the owner separately approves and applies the reviewed migration, run from the project root:

```powershell
dotnet run --project tools/MarketPilot.IdentityProvisioner/MarketPilot.IdentityProvisioner.csproj --configuration Release
```

Do not run it before the Identity tables exist. Enroll an authenticator for the administrator as part of the pre-deployment process. Admin MFA is implemented but is not currently enforced as a global production-startup gate; production deployment must remain blocked until all administrators have MFA enabled or an enforcement gate is added and verified.

## Email and Data Protection requirements

`IMarketPilotEmailSender` abstracts confirmation, invitations, password reset and security messages. Development uses an in-memory test outbox that is accessible only through a Development-only Administrator endpoint; action tokens are not written to logs. The production sender is deliberately unconfigured, so actual production email delivery is not yet available. Configure an already approved mail service through protected configuration before deployment; no new provider or subscription was created.

Development Data Protection keys use a persistent local path with Windows protection. Production startup requires an explicitly configured persistent key path and certificate protection. Production key-ring storage, certificate provisioning/rotation and backup/restore remain deployment tasks; no secrets or certificate values are documented here.

## Application security controls

- HTTPS redirection and production HSTS.
- HTTP-only, SameSite Strict cookies; Secure flag outside Development; 8-hour session, security-stamp validation and account disable/revocation.
- Antiforgery on cookie-authenticated state-changing requests.
- Exact configured CORS origins; no wildcard. Development allows local Vite origins only.
- CSP allowlists required TradingView hosts; frame denial, `nosniff`, referrer policy and restrictive permissions policy. The current script policy still permits `unsafe-inline` for widget compatibility; this reduces XSS protection and should be replaced with a nonce/hash strategy after validating TradingView widgets.
- Authentication attempt rate limit and lockout; per-user Copilot limit.
- Generic authentication and reset results to reduce account enumeration.
- Request body cap and sanitized security audit events.
- SQL data access uses EF parameterization; no direct SQL execution surface was added to the application or AI.
- Production does not register the Development token authentication handler. Production startup requires Data Protection configuration.
- No packages reported known vulnerabilities by `dotnet list MarketPilot.V2.sln package --vulnerable --include-transitive` using the configured NuGet sources.

## Verification results

| Check | Result |
| --- | --- |
| Full .NET solution Release build, isolated artifacts | Passed, 0 warnings, 0 errors |
| Full .NET suite | Passed: 90/90 (24 unit, 66 integration) |
| React tests | Passed: 18/18 across 6 files |
| React TypeScript/Vite production build | Passed; existing `installCanvasRenderer` chunk is 553.03 kB and triggers Vite's >500 kB advisory |
| NuGet vulnerability scan | No vulnerable packages reported |
| Identity migration apply / rollback / reapply | Passed on disposable LocalDB; disposable database removed |
| Auth integration coverage | Successful/failed login, lockout, password validation/reset, TOTP, recovery-code redemption, sign-out, disabled-user invalidation, CSRF, roles/grants, user management, last-admin protection, Production Development-token rejection passed |
| Frontend reachability | `http://127.0.0.1:5175/` returned HTTP 200 |
| API reachability / new route | API process responded, but `/health` and `/api/v2/auth/csrf` returned HTTP 404 from the existing older build |
| Browser-only checks | Blocked: isolated browser host unavailable; existing Chrome was not controlled or interrupted |
| Live permanent-cookie sign-in | Not run; requires the unapproved primary local Identity migration and latest API build |
| Public homepage, role navigation, theme, mobile, sign-out in browser | Not verified in browser for the same tooling limitation |

The first test invocation used a VSTest `--logger` option unsupported by the solution's Microsoft Testing Platform runner and ran zero tests. It was corrected to the runner-supported invocation; the complete suite then passed 90/90.

## Changed files

Implementation changes cover:

- API authentication, user permission policies, Identity DI and cookie/CSRF/security middleware.
- `MarketPilotUser`, Identity context, migration and design-time context factory.
- Identity email abstraction and Development outbox.
- React authentication client, route protection, sign-in/recovery page, user management and account-security controls.
- Identity provisioning tool and security tests.
- `docs/phase8a-identity-migration.sql` and this report.

The workspace directory did not contain Git metadata, so a Git status/diff could not be produced from this checkout.

## Outstanding limitations and required approvals

1. **Primary local database migration is not applied.** Review `docs/phase8a-identity-migration.sql` and separately authorize its application before enabling the latest API against the main local database.
2. **The API currently running on port 5196 is the older build.** It was preserved to avoid disrupting hourly Development collection. Do not replace it until the migration has been approved/applied and the exact V2 API/frontend process identity is verified.
3. **Production email service and Data Protection persistence/certificate settings are not configured or live-tested.** Production sign-in/recovery must not be deployed until those are configured and tested.
4. **Admin MFA is available but not enforced by a global production gate.** Verify all Admin accounts have MFA before production deployment and add enforcement if policy requires it.
5. **Browser verification was unavailable.** The computer-use browser host reported unavailable; the owner’s existing Chrome was left untouched. HTTP reachability is not represented as browser visual validation.
6. **Development bearer transition remains.** Keep it explicitly Development-only until permanent cookie sign-in is verified, then disable it with the configured switch and remove its frontend compatibility path in a subsequent approved step.
7. **CSP inline-script allowance.** `script-src` still includes `unsafe-inline` for widget compatibility. Tighten with nonces or hashes after confirming TradingView widget support.
8. **Frontend bundle advisory.** Canvas renderer bundle exceeds Vite’s 500 kB advisory threshold; the build still succeeds. This is a performance follow-up, not an authentication defect.

## Recommendation

Review the Identity migration report and SQL script, then separately approve the migration to the existing local development database. Apply it manually, run the interactive provisioner, enroll administrator MFA, configure the approved mail delivery and production Data Protection settings, and only then start the latest API build for controlled cookie-authentication verification. Keep the temporary Development token until that verification passes. No Phase 8B work is started in this report.
