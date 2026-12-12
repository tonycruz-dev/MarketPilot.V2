$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$clientRoot = Join-Path $projectRoot 'Client'
if (-not (Test-Path (Join-Path $clientRoot 'package.json'))) {
    throw "Frontend package.json not found under $clientRoot. Run npm ci in Client first."
}

$env:MARKETPILOT_API_PROXY = 'http://127.0.0.1:5196'
$env:MARKETPILOT_WEB_PORT = '5175'
Push-Location $clientRoot
try {
    npm run dev -- --port 5175 --strictPort
    if ($LASTEXITCODE -ne 0) { throw "Vite exited with code $LASTEXITCODE." }
}
finally {
    Pop-Location
}
