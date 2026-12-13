# Security policy

MarketPilot V2 is a development portfolio project and is not yet production-ready.

## Reporting a vulnerability

Do not publish exploitable details or secrets in a public issue. Contact the project owner privately and include the affected component, impact, and safe reproduction steps. Do not include broker credentials, personal financial data, authentication tokens, authenticator material, or recovery codes in the report.

## Security boundaries

- Use only OANDA Practice and Alpaca Paper credentials for local development.
- Never commit User Secrets, `.env` files, local overrides, certificates, Data Protection keys, database files, financial exports, or screenshots containing account data.
- Never use production data or credentials in CI.
- AI connections must use approved, explicit read-only tools; no command execution, filesystem mutation, database administration, or trade execution.
- Rotate credentials through the account owner and coordinate any rotation with dependent services. This repository does not rotate credentials.

## Known outstanding work

Administrator MFA and repeat sign-in/live AI verification require owner confirmation. Development-only authentication has not been retired. Production still requires least-privilege database principals, managed secret storage, persistent protected Data Protection keys, configured email, CSP hardening, dependency monitoring, and deployment review. See `docs/Security.md`; detailed local phase reports remain excluded from source publication until sanitized.

The public-release review is still pending final approval. The Git history rewrite is authorized and will use the owner's supplied GitHub noreply address; it has not yet been performed. The original project source is licensed under MIT. Broker integrations do not grant market-data redistribution rights; keep real account and market-data responses private unless the relevant provider grants permission.

The CI workflow runs Gitleaks over repository history and checks NuGet/npm dependencies for known vulnerabilities. Report a suspected leak privately and do not include the secret value in an issue or report.
