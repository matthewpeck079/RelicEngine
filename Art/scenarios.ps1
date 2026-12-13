# Run every scenario in Art\scenarios and compare what it saw with the last accepted pictures.
#   pwsh Art\scenarios.ps1                 run them all, then diff each against Art\baselines\<name>
#   pwsh Art\scenarios.ps1 jump            only the ones whose name contains "jump"
#   pwsh Art\scenarios.ps1 -Accept         make the pictures from this run the new baselines
#   pwsh Art\scenarios.ps1 -Jobs 1         one at a time (default: several at once, see below)
# Background runs are replays, so an unchanged game gives identical pictures: every difference means something
# changed. Differences go in Art\shots\<name>\diff (before | after | changed pixels in red).
# Fast and out of the way: the game is built into its own folder (bin\Scenarios), so a running game or the live
# window (RelicLive.exe, which holds bin\Debug) never blocks it, and it never tests a stale copy; each scenario runs
# the exe directly (no "dotnet run" start-up), several at once (each is its own deterministic process, so running
# them side by side gives the same pictures).
# Exit code: 0 nothing changed, 1 something changed or a scenario failed.
param([string]$Only = "", [switch]$Accept, [switch]$NoBuild, [int]$Jobs = 0)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
$out = Join-Path $root "bin\Scenarios"
$exe = Join-Path $out "RelicEngine.exe"

if (-not $NoBuild -or -not (Test-Path $exe)) {
    dotnet build RelicEngine.csproj -nologo -v q "-p:OutDir=$out\" | Select-String " error |Build succeeded" | Select-Object -First 5
    if ($LASTEXITCODE -ne 0) { throw "build failed" }
}
# Each run is a game with a hidden window: about one per two cores, at most 8.
if ($Jobs -le 0) { $Jobs = [Math]::Max(1, [Math]::Min(8, [int]([Environment]::ProcessorCount / 2))) }

$scripts = @(Get-ChildItem Art\scenarios\*.txt | Where-Object { $_.BaseName -like "*$Only*" })
$results = $scripts | ForEach-Object -ThrottleLimit $Jobs -Parallel {
    $name = $_.BaseName
    $shots = Join-Path $using:root "Art\shots\$name"
    if (Test-Path $shots) { Remove-Item $shots -Recurse -Force }
    & $using:exe --scenario $_.FullName --out $shots 2>&1 | Out-Null
    $lines = @()
    if ($LASTEXITCODE -ne 0) {
        $lines += Get-Content "$shots\scenario_report.txt" -ErrorAction SilentlyContinue | Select-String "ERROR|FAIL" | ForEach-Object { "         $($_.Line)" }
        return [pscustomobject]@{ Name = $name; State = "FAILED"; Lines = $lines }
    }
    $base = Join-Path $using:root "Art\baselines\$name"
    if ($using:Accept) {
        if (Test-Path $base) { Remove-Item $base -Recurse -Force }
        New-Item -ItemType Directory -Force $base | Out-Null
        Copy-Item "$shots\*" $base
        return [pscustomobject]@{ Name = $name; State = "accepted"; Lines = @() }
    }
    if (-not (Test-Path $base)) { return [pscustomobject]@{ Name = $name; State = "NOBASE"; Lines = @() } }
    # (piped: in a parallel runspace a plain capture of the exe returns at once, with no output and no exit code)
    $diff = & $using:exe --diff $base $shots --out "$shots\diff" 2>&1 | ForEach-Object { "$_" }
    if ($LASTEXITCODE -eq 0) { return [pscustomobject]@{ Name = $name; State = "same"; Lines = @() } }
    $lines += $diff | Where-Object { $_ -match "^(CHANGED|NEW|MISSING)" } | ForEach-Object { "         $_" }
    [pscustomobject]@{ Name = $name; State = "CHANGED"; Lines = $lines }
}

$failed = 0
foreach ($r in $results | Sort-Object Name) {
    switch ($r.State) {
        "same"     { Write-Host "same     $($r.Name)" -ForegroundColor Green }
        "accepted" { Write-Host "accepted $($r.Name)" }
        "NOBASE"   { Write-Host "no baseline for $($r.Name) yet (run with -Accept)" -ForegroundColor Yellow }
        "FAILED"   { Write-Host "FAILED   $($r.Name)" -ForegroundColor Red; $failed++ }
        "CHANGED"  { Write-Host "CHANGED  $($r.Name)" -ForegroundColor Yellow; $failed++ }
    }
    $r.Lines | ForEach-Object { $_ }
}
exit ([int]($failed -gt 0))
