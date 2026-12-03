# Scale-out spike runner (AC-P0-12, NF-SCL-01): two web instances with shared Data Protection keys behind a local
# reverse proxy with cookie affinity. Phase 1 checks affinity and isolation; the instance that served the recorded
# session is then stopped; phase 2 checks a reload lands on the survivor, still signed in.
# Usage: pwsh tests/run-scaleout.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$webDir = Join-Path $root 'src/DataDictionary.Web'
$proxyDir = Join-Path $root 'spikes/DataDictionary.Spikes.ScaleOut'
$keys = Join-Path ([IO.Path]::GetTempPath()) ("dd-keys-" + [guid]::NewGuid())
New-Item -ItemType Directory -Path $keys | Out-Null
$started = @{}

function Start-Host($name, $dir, $dll, $url, $extraEnvironment) {
    $environment = @{ ASPNETCORE_ENVIRONMENT = 'Development' } + $extraEnvironment
    Start-Process dotnet -ArgumentList "`"$dll`"", '--urls', $url -WorkingDirectory $dir -PassThru -WindowStyle Hidden -Environment $environment
}

function Wait-Healthy($url) {
    foreach ($i in 1..60) {
        try { if ((Invoke-WebRequest "$url/health" -UseBasicParsing -TimeoutSec 2).StatusCode -eq 200) { return } } catch { Start-Sleep -Seconds 1 }
    }
    throw "$url did not become healthy."
}

try {
    dotnet build (Join-Path $root 'src/DataDictionary.Web') | Out-Null
    dotnet build $proxyDir | Out-Null
    dotnet build (Join-Path $root 'tests/DataDictionary.E2E.Tests') | Out-Null

    $webDll = Join-Path $webDir 'bin/Debug/net10.0/DataDictionary.Web.dll'
    $proxyDll = Join-Path $proxyDir 'bin/Debug/net10.0/DataDictionary.Spikes.ScaleOut.dll'
    $shared = @{ DataProtection__KeyDirectory = $keys }
    $started['A'] = Start-Host 'A' $webDir $webDll 'http://localhost:5101' ($shared + @{ Instance__Id = 'A' })
    $started['B'] = Start-Host 'B' $webDir $webDll 'http://localhost:5102' ($shared + @{ Instance__Id = 'B' })
    $started['proxy'] = Start-Host 'proxy' $proxyDir $proxyDll 'http://localhost:5100' @{}
    Wait-Healthy 'http://localhost:5101'
    Wait-Healthy 'http://localhost:5102'
    Wait-Healthy 'http://localhost:5100'

    $env:E2E_BASE_URL = 'http://localhost:5100'
    Write-Host '--- Phase 1: affinity, isolation, circuit stability'
    dotnet test (Join-Path $root 'tests/DataDictionary.E2E.Tests') --no-build --filter 'Category=ScaleOut'
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    $dead = (Get-Content (Join-Path $root 'artifacts/scaleout-instance.txt') -Raw).Trim()
    Write-Host "--- Stopping instance $dead"
    Stop-Process -Id $started[$dead].Id -Force
    Start-Sleep -Seconds 5   # let the proxy health check mark it unhealthy

    $env:DEAD_INSTANCE = $dead
    Write-Host '--- Phase 2: reload after failover'
    dotnet test (Join-Path $root 'tests/DataDictionary.E2E.Tests') --no-build --filter 'Category=ScaleOutFailover'
    exit $LASTEXITCODE
}
finally {
    foreach ($process in $started.Values) { if ($process -and -not $process.HasExited) { Stop-Process -Id $process.Id -Force } }
    Remove-Item $keys -Recurse -Force -ErrorAction SilentlyContinue
}
