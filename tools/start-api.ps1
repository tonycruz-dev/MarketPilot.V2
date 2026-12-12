$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$projectRootForApi = Join-Path $projectRoot 'src\MarketPilot.Api'
$project = Join-Path $projectRootForApi 'MarketPilot.Api.csproj'
if (-not (Test-Path $project)) { throw "API project not found: $project" }

$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'http://127.0.0.1:5196'
Push-Location $projectRootForApi
try {
    dotnet run --project .\MarketPilot.Api.csproj --no-launch-profile
    if ($LASTEXITCODE -ne 0) { throw "MarketPilot.Api exited with code $LASTEXITCODE." }
}
finally {
    Pop-Location
}
