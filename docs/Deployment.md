# Deployment Preparation

No production deployment is implemented or authorized. The architecture diagram in [Architecture](Architecture.md) is a proposal only.

Before a deployment design is approved, select a supported host for .NET 11 and React, configure HTTPS/reverse proxy and secure headers, private network access, a managed secret store, separate least-privilege database identities, durable encrypted SQL storage and backups, protected/persistent ASP.NET Data Protection keys, email delivery, centralized sanitized logs, health monitoring, restore drills, and operational ownership.

Do not deploy the Development bearer-token path, local appsettings files, local DB, synthetic CI fixture, User Secrets, or screenshots/exports. Validate GitHub Copilot subscription licensing and supported hosting/authentication terms before offering external users access. No automated production deployment is configured in CI.

Deployment gates include: approved security/threat review, MFA and access tests, CSP and cookie review, secrets rotation, data-disclosure policy, provider terms, financial reconciliation under simultaneous complete runs, recovery practice, and explicit release approval.
