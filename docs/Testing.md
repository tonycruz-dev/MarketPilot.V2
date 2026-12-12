# Testing

## Local commands

```powershell
dotnet restore .\MarketPilot.V2.sln
dotnet build .\MarketPilot.V2.sln --configuration Release
dotnet test --solution .\MarketPilot.V2.sln --configuration Release
Push-Location .\Client
npm ci
npm test -- --run
npm run build
Pop-Location
```

The current local result before relocation was 91 .NET tests (24 unit, 67 integration) and 25 React tests, with successful Release builds. Rerun after the `Client/` consolidation. The frontend build has a Vite advisory for a 553.03 kB ECharts renderer chunk; production build still succeeds.

## Integration environment

Integration tests use SQL Server LocalDB. The history suite points to a named verification database and asserts its data contract; authentication integration tests create and drop disposable databases. GitHub's Windows Server 2022 hosted image lists the SQL LocalDB runtime and SQL command-line utilities among its installed Visual Studio components ([runner image inventory](https://github.com/actions/runner-images/blob/main/images/windows/Windows2022-Readme.md)). CI therefore creates a test-only LocalDB instance and synthetic, deterministic legacy rows at `tools/ci/create-synthetic-history.sql`. That fixture refuses to overwrite an existing database and contains no copied real financial data.

CI runs the complete solution test suite. It does not require OANDA, Alpaca, Copilot, email, production DB, or real account credentials. Workflow execution itself remains unverified until the private GitHub repository is approved and created.

## Test categories

- Unit tests cover calculations, authorization, market alerts, and core logic.
- API integration tests cover routing, auth/anti-forgery, research contracts, provider handling, and history query behavior against the synthetic LocalDB fixture.
- React tests cover auth clients, charts, metrics, route policies, and AI presentation.

Never run fixture SQL against an existing Development database. No financial data is part of CI artifacts.
