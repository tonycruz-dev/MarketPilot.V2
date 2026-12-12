# Security

## Implemented controls

- Identity cookie authentication, role/permission authorization, strong password rules, lockout, email-confirmation requirements, and last-administrator safeguards.
- Anti-forgery validation for cookie-authenticated state changes.
- Rate limits on authentication and AI requests; bounded input, model request concurrency, timeout, and cancellation.
- Read-only legacy EF model and distinct Identity/snapshot database contexts.
- Provider endpoint validation for OANDA Practice and Alpaca Paper; read-only provider calls.
- AI built-in tools restricted; only explicit server-side allow-listed functions are exposed. No shell, filesystem mutation, SQL administration, broker credentials, or trading operations are provided to the model.
- Provider request errors and operational logs are sanitized.
- Repository ignores for local secrets, appsettings overrides, databases/backups, Data Protection keys, test output, financial exports, and unreviewed investigation reports.

## Outstanding before production

1. Confirm permanent Administrator authenticator enrollment, repeated MFA sign-in, and live AI testing with owner participation; then obtain explicit approval to retire Development token authentication.
2. Replace any privileged database principal with separate least-privilege read/write identities; legacy history must be SELECT-only.
3. Configure production email, persistent protected Data Protection keys and certificate lifecycle, secure secret store, HTTPS, CSP and security headers, monitoring, audit retention, rate limits, backup/recovery, and access review.
4. Coordinate prompt credential rotation after any previous exposure; this project does not rotate credentials automatically.
5. Review third-party data terms, GitHub Copilot licensing, privacy disclosure, threat model, dependency monitoring, and operational incident response.

The application is a development portfolio project and has no security certification or production-readiness claim. Never commit actual User Secrets or private account data.
