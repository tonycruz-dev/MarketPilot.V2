param(
    [string]$OutputDirectory = (Join-Path $env:LOCALAPPDATA ("MarketPilot\publish\MarketPilot.V2-" + (Get-Date -Format "yyyyMMdd-HHmmss")))
)

$ErrorActionPreference = "Stop"
$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
$output = [System.IO.Path]::GetFullPath($OutputDirectory)
if ($output.StartsWith($repoRoot + [System.IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or $output.Equals($repoRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Publish output must be outside the repository."
}
if (Test-Path -LiteralPath $output) { throw "Publish output already exists; choose a new empty folder." }

$client = Join-Path $repoRoot "Client"
$apiProject = Join-Path $repoRoot "src\MarketPilot.Api\MarketPilot.Api.csproj"
$template = Join-Path $repoRoot "deployment\production\appsettings.Production.template.json"
$buildRoot = Join-Path $env:TEMP ("MarketPilotV2-Phase8C-Build-" + [Guid]::NewGuid().ToString("N"))
$buildClient = Join-Path $buildRoot "Client"
New-Item -ItemType Directory -Path $output | Out-Null
New-Item -ItemType Directory -Path $buildClient -Force | Out-Null

# Keep npm ci away from the Developer's live Vite node_modules tree. Running npm
# ci in Client directly can unlink native Rolldown files currently loaded by Vite.
& robocopy $client $buildClient /E /XD (Join-Path $client "node_modules") (Join-Path $client "dist") (Join-Path $client "coverage") (Join-Path $client ".vite") /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Could not stage the React source for the isolated production build." }

Push-Location $buildClient
try {
    npm ci
    if ($LASTEXITCODE -ne 0) { throw "npm ci failed." }
    npm run build
    if ($LASTEXITCODE -ne 0) { throw "React production build failed." }
} finally { Pop-Location }

dotnet publish $apiProject -c Release -r win-x64 --self-contained false -o $output
if ($LASTEXITCODE -ne 0) { throw ".NET production publish failed." }

$wwwroot = Join-Path $output "wwwroot"
New-Item -ItemType Directory -Path $wwwroot -Force | Out-Null
Copy-Item -Path (Join-Path $buildClient "dist\*") -Destination $wwwroot -Recurse -Force
$templateDirectory = Join-Path $output "configuration-template"
New-Item -ItemType Directory -Path $templateDirectory | Out-Null
Copy-Item -LiteralPath $template -Destination $templateDirectory

$webConfig = Join-Path $output "web.config"
if (-not (Test-Path -LiteralPath $webConfig)) { throw "The .NET publish did not generate IIS web.config." }
if (-not (Test-Path -LiteralPath (Join-Path $wwwroot "index.html"))) { throw "React index.html is missing from the package." }
$forbidden = Get-ChildItem -LiteralPath $output -Recurse -File | Where-Object {
    $_.Name -match '^(appsettings\.(Development|Local)\.json|secrets\.json|\.env|.*\.(pfx|p12|pem|key|bak|trn|mdf|ldf))$' -or
    $_.FullName -match '[\\/](\.git|node_modules|DataProtectionKeys|TestResults)[\\/]'
}
if ($forbidden) { throw "A private configuration or development artifact was found in the publish package." }

@"
MarketPilot V2 production package

Framework-dependent Windows x64 package. Install the .NET 11 ASP.NET Core Hosting Bundle on the IIS host.
React is served by the ASP.NET Core application from wwwroot; Node.js is not needed on the host.
The configuration-template directory is documentation only and is not loaded by the application.

Before deployment, supply protected Production configuration outside the site root and set ASPNETCORE_ENVIRONMENT=Production.
Keep SnapshotCollection:Enabled=false until the reviewed production DB users, source/target allowlist, backup, final reconciliation and separate collector cutover approval are complete.
Keep Copilot:Enabled=false until WebWiz runtime compatibility and hosted usage entitlement have been explicitly verified.
Do not put credentials, Data Protection keys, backups or financial exports under this site directory.
Use HTTPS at IIS, protect the Data Protection certificate and key directory with the application-pool ACL, and configure working email delivery before account invitations/password-reset flows.
"@ | Set-Content -LiteralPath (Join-Path $output "DEPLOYMENT-README.txt") -Encoding UTF8

Write-Output "Publish package created and basic content checks passed."
Write-Output "Package path is outside the repository and contains no configured secrets."

$tempRoot = [System.IO.Path]::GetFullPath($env:TEMP).TrimEnd([System.IO.Path]::DirectorySeparatorChar) + [System.IO.Path]::DirectorySeparatorChar
if ([System.IO.Path]::GetFullPath($buildRoot).StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
    Remove-Item -LiteralPath $buildRoot -Recurse -Force
}
