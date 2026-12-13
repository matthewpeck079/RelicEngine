# Let the fuzz bot loose on every level (Editor/FuzzRunner.cs).
#   pwsh Art\fuzz.ps1                        every level, seeds 1-3, 90 s each
#   pwsh Art\fuzz.ps1 -Seeds 10 -Seconds 300 harder
#   pwsh Art\fuzz.ps1 -Only jungle           only levels whose file name contains "jungle"
# A broken rule leaves Art\shots\fuzz_<level>_<seed>\fail.relicrec; the summary prints the command that replays it.
# Exit code: 0 all passed, 1 something broke.
#   pwsh Art\fuzz.ps1 -FlowBot               the flow-field bot instead (goes for every goal; lists moves it couldn't make)
param([int]$Seeds = 3, [int]$Seconds = 90, [string]$Only = "", [switch]$NoBuild, [switch]$FlowBot)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

# The game is built into bin\Scenarios (like Art\scenarios.ps1), so a running game or the live window never blocks it.
$exe = Join-Path (Get-Location) "bin\Scenarios\RelicEngine.exe"
if (-not $NoBuild -or -not (Test-Path $exe)) {
    dotnet build RelicEngine.csproj -nologo -v q "-p:OutDir=$(Split-Path $exe)\" | Select-String " error |Build succeeded" | Select-Object -First 5
    if ($LASTEXITCODE -ne 0) { throw "build failed" }
}

$failed = 0
foreach ($level in Get-ChildItem Content\Levels\*.json | Where-Object { $_.Name -like "*$Only*" }) {
    foreach ($seed in 1..$Seeds) {
        $out = "Art\shots\$(if ($FlowBot) { 'flowbot' } else { 'fuzz' })_$($level.BaseName)_$seed"
        $extra = @(); if ($FlowBot) { $extra += "--flowbot" }
        & $exe --fuzz $level.Name --seed $seed --seconds $Seconds --out $out @extra 2>&1 | Out-Null
        $code = $LASTEXITCODE
        $result = (Get-Content "$out\fuzz_report.txt" -ErrorAction SilentlyContinue | Select-Object -Index 2)
        if ($code -eq 0) {
            Write-Host "pass  $($level.Name) seed $seed" -ForegroundColor Green
            if ($FlowBot) { Get-Content "$out\fuzz_report.txt" | Select-String "^  (yes|NO)|couldn't make" | ForEach-Object { "      $($_.Line.Trim())" } }
        }
        else {
            Write-Host "FAIL  $($level.Name) seed $seed" -ForegroundColor Red
            Write-Host "      $result"
            Get-Content "$out\fuzz_report.txt" -ErrorAction SilentlyContinue | Select-String "Replay it" | ForEach-Object { "      $($_.Line.Trim())" }
            $failed++
        }
    }
}
exit ([int]($failed -gt 0))
