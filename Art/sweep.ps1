# Try one GameSettings number at several values in a scenario, and compare what happened, side by side.
#   pwsh Art\sweep.ps1 -Scenario jump -Name JumpVelocity -Values 7,7.5,8,8.5
# For each value it runs Art\scenarios\<Scenario>.txt with "--set Name=Value" and lists, per value: every trace
# summary (peak height, airtime, distance, top speed) and the expectations passed/failed. Pictures for each value
# stay in Art\shots\sweep_<Scenario>_<Name>_<Value> to compare by eye.
param([Parameter(Mandatory)][string]$Scenario, [Parameter(Mandatory)][string]$Name, [Parameter(Mandatory)][string[]]$Values, [switch]$NoBuild)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
$script = "Art\scenarios\$Scenario.txt"
if (-not (Test-Path $script)) { throw "no scenario $script" }
if (-not $NoBuild) {
    dotnet build RelicEngine.csproj -nologo -v q | Select-String " error |Build succeeded" | Select-Object -First 5
    if ($LASTEXITCODE -ne 0) { throw "build failed" }
}

$rows = foreach ($v in ($Values -split ',' | Where-Object { $_ })) {
    $out = "Art\shots\sweep_${Scenario}_${Name}_$v"
    if (Test-Path $out) { Remove-Item $out -Recurse -Force }
    $err = dotnet run --project RelicEngine.csproj --no-build -- --scenario $script --out $out --set "$Name=$v" 2>&1 | Select-String "^--set|ERROR"
    if ($err) { Write-Host "$Name=$v : $err" -ForegroundColor Red; continue }
    $report = Get-Content "$out\scenario_report.txt"
    $expect = ($report | Select-String "^Expectations:").Line
    $traces = $report | Select-String "^\s+peak " | ForEach-Object { $_.Line.Trim() }
    [pscustomobject]@{ Value = $v; Expectations = $(if ($expect) { $expect -replace "Expectations: ","" } else { "none" }); Trace = ($traces -join " | ") }
}
$rows | Format-Table -Wrap -AutoSize | Out-String -Width 220
