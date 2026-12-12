# Authentication

Authentication is implemented with ASP.NET Core Identity cookies. Registration is not publicly open. Account administration is role-restricted, with safeguards against removing the last administrator. Mutating cookie-authenticated requests require anti-forgery validation. Identity data is separate from historical and snapshot financial tables.

Sign-in may return an intermediate MFA challenge when an account has authenticator MFA enabled. Only completion of the second factor establishes the full session. Account security provides authenticator enrollment, recovery codes, password change/reset flows, remember-me support, sign-out, and session state. Never log or report the MFA setup key, QR payload, passwords, authentication codes, or recovery codes.

As of the Phase 8A.3 verification report, owner MFA enrollment and repeated MFA sign-in still require owner confirmation. A temporary Development bearer-token compatibility path remains enabled pending verified permanent Administrator MFA and explicit owner approval to retire it. This mechanism is prohibited in Production.

The API and Identity Provisioner preserve UserSecretsId `marketpilot-v2-localhistory-20261209`; do not rename it or copy secret values. Password and MFA reset operations must be performed by an authorized user and verified from the browser.
