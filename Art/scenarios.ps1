# Run every scenario in Art\scenarios and compare what it saw with the last accepted pictures.
#   pwsh Art\scenarios.ps1                 run them all, then diff each against Art\baselines\<name>
#   pwsh Art\scenarios.ps1 jump            only the ones whose name contains "jump"
#   pwsh Art\scenarios.ps1 -Accept         make the pictures from this run the new baselines
# Background runs are replays, so an unchanged game gives identical pictures: every difference means something
# changed. Differences go in Art\shots\<name>\diff (before | after | changed pixels in red).
# Exit code: 0 nothing changed, 1 something changed or a scenario failed.
param([string]$Only = "", [switch]$Accept, [switch]$NoBuild)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

if (-not $NoBuild) {
    dotnet build RelicEngine.csproj -nologo -v q | Select-String " error |Build succeeded" | Select-Object -First 5
    if ($LASTEXITCODE -ne 0) { throw "build failed" }
}

$failed = 0
foreach ($script in Get-ChildItem Art\scenarios\*.txt | Where-Object { $_.BaseName -like "*$Only*" }) {
    $name = $script.BaseName
    $shots = "Art\shots\$name"
    if (Test-Path $shots) { Remove-Item $shots -Recurse -Force }
    dotnet run --project RelicEngine.csproj --no-build -- --scenario $script.FullName --out $shots 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) {
        Write-Host "FAILED   $name" -ForegroundColor Red
        Get-Content "$shots\scenario_report.txt" -ErrorAction SilentlyContinue | Select-String "ERROR" | ForEach-Object { "         $($_.Line)" }
        $failed++
        continue
    }
    $base = "Art\baselines\$name"
    if ($Accept) {
        if (Test-Path $base) { Remove-Item $base -Recurse -Force }
        New-Item -ItemType Directory -Force $base | Out-Null
        Copy-Item "$shots\*" $base
        Write-Host "accepted $name"
        continue
    }
    if (-not (Test-Path $base)) { Write-Host "no baseline for $name yet (run with -Accept)" -ForegroundColor Yellow; continue }
    $out = dotnet run --project RelicEngine.csproj --no-build -- --diff $base $shots --out "$shots\diff"
    if ($LASTEXITCODE -eq 0) { Write-Host "same     $name" -ForegroundColor Green }
    else {
        Write-Host "CHANGED  $name" -ForegroundColor Yellow
        $out | Where-Object { $_ -match "^(CHANGED|NEW|MISSING)" } | ForEach-Object { "         $_" }
        $failed++
    }
}
exit ([int]($failed -gt 0))
