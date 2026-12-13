# Getting Started

## Requirements

- Windows development machine for the full LocalDB-backed integration suite.
- .NET SDK version in `global.json` (11.0.101).
- Node.js 22 and npm.
- SQL Server LocalDB and a local Development database. The approved LocalDB instance and database name are selected through ignored Development settings or environment variables.
- Optional provider credentials and GitHub Copilot credentials in the API project's .NET User Secrets. Do not put credentials in React configuration.

## Restore and run

From the repository root:

```powershell
dotnet restore .\MarketPilot.V2.sln
.\tools\start-api.ps1
```

The API project uses its project-specific .NET User Secrets store; the Identity Provisioner is configured to use the same store. Development environment JSON and environment variables override User Secrets according to normal .NET configuration precedence; run from the project content root or specify its `--contentRoot` so Development settings load correctly.

In a second PowerShell window:

```powershell
cd C:\path\to\MarketPilot.V2
npm --prefix .\Client ci
.\tools\start-frontend.ps1
```

Open `http://127.0.0.1:5175`. Vite forwards API calls to `http://127.0.0.1:5196`. The startup script intentionally does not read or set a Development bearer token; use the approved sign-in flow.

## User Secrets

Use Visual Studio Manage User Secrets on `src/MarketPilot.Api/MarketPilot.Api.csproj` or the `dotnet user-secrets` command with that project. Add only keys needed for local use. Key families include connection strings, `Account` (OANDA), `AccountCrypto` (Alpaca), `Copilot`, `Email`, and `DataProtection`. Never put actual values in this document, an appsettings file, `VITE_*`, terminal transcripts, or Git.

For local snapshot collection and Identity provisioning, the ignored API `appsettings.Development.json` or environment variables must set `Database:ApprovedLocalDatabase` and `Database:ApprovedLocalDbInstance` to the intended local target. The API validates Windows-authenticated LocalDB connections against those values; the tracked defaults and examples are placeholders only.

The Identity provisioner is invoked with the project path, for example:

```powershell
dotnet run --project .\tools\MarketPilot.IdentityProvisioner\MarketPilot.IdentityProvisioner.csproj
```

It prompts/validates according to its own implementation; it must be run manually by an authorized owner. Do not use it to create an account automatically during app startup.

## Database modes

Live history and Identity require separately configured local connections. The Development legacy history connection is read-only; the V2 snapshot store is writable only through its separately configured connection and validated local destination. Read [Database](Database.md) before changing a database setting. Never run `tools/ci/create-synthetic-history.sql` outside a fresh CI LocalDB instance.
