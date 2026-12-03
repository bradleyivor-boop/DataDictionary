# Runs the test projects with code coverage, merges the results and checks the gates in testing.md section 2.
# Usage: pwsh tests/coverage.ps1        (about 2 minutes; needs LocalDB)
# Gates: Domain 95% line / 90% branch; Application 90% / 85%; Infrastructure 75% line; Domain+Application+Infrastructure combined 85% line.
# Web (Blazor pages) is covered by the browser tests, which do not collect coverage, so it is reported but not gated.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'artifacts/coverage'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force $out | Out-Null

foreach ($project in 'Domain', 'Application', 'Architecture', 'Component', 'Integration') {
    dotnet test (Join-Path $root "tests/DataDictionary.$project.Tests") --filter 'Category!=Performance' `
        --settings (Join-Path $root 'tests/coverage.runsettings') --results-directory (Join-Path $out $project) | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "$project tests failed; coverage is meaningless until they pass." }
}

# line key -> hits (union across projects); branch key -> max covered of total
$lines = @{}
$branches = @{}
foreach ($file in Get-ChildItem $out -Recurse -Filter '*.cobertura.xml') {
    [xml]$xml = Get-Content $file.FullName
    foreach ($package in $xml.coverage.packages.package) {
        $assembly = $package.name
        foreach ($class in $package.classes.class) {
            foreach ($line in $class.lines.line) {
                $key = "$assembly|$($class.filename)|$($line.number)"
                $hits = [int]$line.hits
                if (-not $lines.ContainsKey($key) -or $lines[$key] -lt $hits) { $lines[$key] = $hits }
                if ($line.'condition-coverage' -match '\((\d+)/(\d+)\)') {
                    $covered = [int]$Matches[1]; $total = [int]$Matches[2]
                    if (-not $branches.ContainsKey($key) -or $branches[$key][0] -lt $covered) { $branches[$key] = @($covered, $total) }
                }
            }
        }
    }
}

function Summarise($assemblyPattern) {
    $lineKeys = $lines.Keys | Where-Object { ($_ -split '\|')[0] -match $assemblyPattern }
    $totalLines = @($lineKeys).Count
    $coveredLines = @($lineKeys | Where-Object { $lines[$_] -gt 0 }).Count
    $branchKeys = $branches.Keys | Where-Object { ($_ -split '\|')[0] -match $assemblyPattern }
    $totalBranches = ($branchKeys | ForEach-Object { $branches[$_][1] } | Measure-Object -Sum).Sum
    $coveredBranches = ($branchKeys | ForEach-Object { $branches[$_][0] } | Measure-Object -Sum).Sum
    [pscustomobject]@{
        Lines = $totalLines; CoveredLines = $coveredLines
        LinePct = if ($totalLines) { [math]::Round(100.0 * $coveredLines / $totalLines, 1) } else { 0 }
        Branches = [int]$totalBranches; CoveredBranches = [int]$coveredBranches
        BranchPct = if ($totalBranches) { [math]::Round(100.0 * $coveredBranches / $totalBranches, 1) } else { 100 }
    }
}

$gates = @(
    @{ Name = 'Domain'; Pattern = '^DataDictionary\.Domain$'; Line = 95; Branch = 90 },
    @{ Name = 'Application'; Pattern = '^DataDictionary\.Application$'; Line = 90; Branch = 85 },
    @{ Name = 'Infrastructure'; Pattern = '^DataDictionary\.Infrastructure$'; Line = 75; Branch = $null },
    @{ Name = 'Domain + Application + Infrastructure'; Pattern = '^DataDictionary\.(Domain|Application|Infrastructure)$'; Line = 85; Branch = $null },
    @{ Name = 'Web (reported only)'; Pattern = '^DataDictionary\.Web$'; Line = $null; Branch = $null }
)

$report = @('# P1 coverage (unit, component, architecture and integration tests merged)', '',
    '| Area | Lines | Line % | Gate | Branches | Branch % | Gate | Result |', '|---|---:|---:|---:|---:|---:|---:|---|')
$failed = $false
foreach ($gate in $gates) {
    $s = Summarise $gate.Pattern
    $lineOk = $null -eq $gate.Line -or $s.LinePct -ge $gate.Line
    $branchOk = $null -eq $gate.Branch -or $s.BranchPct -ge $gate.Branch
    $result = if ($null -eq $gate.Line) { 'n/a' } elseif ($lineOk -and $branchOk) { 'met' } else { 'NOT MET' }
    if ($result -eq 'NOT MET') { $failed = $true }
    $report += "| $($gate.Name) | $($s.CoveredLines)/$($s.Lines) | $($s.LinePct) | $($gate.Line) | $($s.CoveredBranches)/$($s.Branches) | $($s.BranchPct) | $($gate.Branch) | $result |"
}

$report += '', '## Least covered files (Domain, Application, Infrastructure)', '', '| File | Lines | Covered | % |', '|---|---:|---:|---:|'
$byFile = $lines.Keys | Where-Object { ($_ -split '\|')[0] -match '^DataDictionary\.(Domain|Application|Infrastructure)$' } |
    Group-Object { ($_ -split '\|')[1] }
$worst = $byFile | ForEach-Object {
    $covered = @($_.Group | Where-Object { $lines[$_] -gt 0 }).Count
    [pscustomobject]@{ File = $_.Name; Lines = $_.Count; Covered = $covered; Pct = [math]::Round(100.0 * $covered / $_.Count, 1) }
} | Where-Object { $_.Lines -ge 5 } | Sort-Object Pct | Select-Object -First 15
foreach ($w in $worst) { $report += "| $($w.File -replace '^.*src[\\/]', '') | $($w.Lines) | $($w.Covered) | $($w.Pct) |" }

$report | Set-Content (Join-Path $root 'artifacts/coverage-p1.md')
$report | Out-Host
if ($failed) { exit 1 }
