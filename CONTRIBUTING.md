# Contributing

MarketPilot V2 is a development portfolio project. Contributions should preserve the documented financial-data meanings, currency separation, authorization rules, anti-forgery protection, and provider disclosure safeguards.

## Local verification

Use the .NET SDK version in `global.json` and Node.js version shown in `.github/workflows/ci.yml`.

```powershell
dotnet restore .\MarketPilot.V2.sln
dotnet build .\MarketPilot.V2.sln --configuration Release --no-restore
dotnet test .\MarketPilot.V2.sln --configuration Release --no-build
Set-Location .\Client
npm ci
npm test -- --run
npm run build
```

CI uses a synthetic LocalDB fixture. Tests must not access production databases, owner User Secrets, live broker accounts, or paid Copilot requests. Use synthetic values for new tests and examples.

## Security and data boundaries

- Never commit credentials, local configuration overrides, Data Protection keys, account data, database files, backups, exports, or screenshots containing private information.
- Keep API credentials on the server. Never place them in `VITE_*` variables or browser bundles.
- Do not add trading operations or broaden AI tool access without a separate security review.
- Preserve provider attribution and do not redistribute licensed data without permission.
- Report vulnerabilities using the private process in [SECURITY.md](SECURITY.md), not a public issue.

## Licence

Original MarketPilot V2 source is distributed under the MIT License in [`LICENSE`](LICENSE). Dependencies, external services, market data, and assets may have separate terms; see [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).
