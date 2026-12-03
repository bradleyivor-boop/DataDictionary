# Starts the web app, runs the Playwright tests against it, then stops the app.
# Usage: pwsh tests/run-e2e.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$env:E2E_BASE_URL = 'http://localhost:5100'

New-Item -ItemType Directory -Force (Join-Path $root 'artifacts') | Out-Null
$app = Start-Process dotnet -ArgumentList 'run', '--project', "`"$(Join-Path $root 'src/DataDictionary.Web')`"", '--no-launch-profile', '--urls', $env:E2E_BASE_URL `
    -PassThru -WindowStyle Hidden -RedirectStandardOutput (Join-Path $root 'artifacts/e2e-app.log') -RedirectStandardError (Join-Path $root 'artifacts/e2e-app-error.log') -Environment @{ ASPNETCORE_ENVIRONMENT = 'Development' }
try {
    $ready = $false
    foreach ($i in 1..60) {
        try {
            if ((Invoke-WebRequest "$($env:E2E_BASE_URL)/health" -UseBasicParsing -TimeoutSec 2).StatusCode -eq 200) { $ready = $true; break }
        } catch { Start-Sleep -Seconds 1 }
    }
    if (-not $ready) { throw 'Web app did not become healthy within 60 seconds.' }

    dotnet test (Join-Path $root 'tests/DataDictionary.E2E.Tests')
    exit $LASTEXITCODE
}
finally {
    if ($app -and -not $app.HasExited) { Stop-Process -Id $app.Id -Force }
    Get-Process -Name DataDictionary.Web -ErrorAction SilentlyContinue | Stop-Process -Force
}
