# One command to check the game after a change, in three sizes:
#   pwsh Art\check.ps1 -Fast    build + the unit tests (dotnet test Tests)                       ~15 s: after every edit
#   pwsh Art\check.ps1          + every scenario against its baseline (expectations must pass),
#                                 a short fuzz and a flow-bot run of every level, and the map check  ~2-3 min: before "done"
#   pwsh Art\check.ps1 -Full    + the self-test, and the real exes: build-exe's release build,
#                                 then every level loads and plays in build\RelicEngine.exe      ~5 min: before a commit
# Prints PASS/FAIL per step with where to look, and exits 1 if anything failed.
param([switch]$Fast, [switch]$Full)
$ErrorActionPreference = "Continue"
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
$results = New-Object System.Collections.Generic.List[object]
$scratch = Join-Path ([IO.Path]::GetTempPath()) "relic_check"
New-Item -ItemType Directory -Force $scratch | Out-Null

function Step([string]$name, [scriptblock]$body) {
    $t = [Diagnostics.Stopwatch]::StartNew()
    $note = ""
    try { $note = & $body; $ok = $LASTEXITCODE -eq 0 -or $null -eq $LASTEXITCODE } catch { $ok = $false; $note = $_.Exception.Message }
    if ($note -is [array]) { $note = ($note | Where-Object { $_ }) -join "; " }
    $results.Add([pscustomobject]@{ Step = $name; Result = $(if ($ok) { "PASS" } else { "FAIL" }); Seconds = [int]$t.Elapsed.TotalSeconds; Note = "$note" })
    Write-Host ("{0}  {1,-34} {2,4}s  {3}" -f $(if ($ok) { "PASS" } else { "FAIL" }), $name, [int]$t.Elapsed.TotalSeconds, $note) -ForegroundColor $(if ($ok) { "Green" } else { "Red" })
    return $ok
}

$built = Step "build" {
    $out = dotnet build RelicEngine.csproj -nologo -v q 2>&1
    $out | Select-String " error " | Select-Object -First 3 | ForEach-Object { ($_ -replace '\[C:.*$', '').Trim() }
}
if (-not $built) { exit 1 }

Step "code map (CODEMAP.md)" {
    dotnet run --project RelicEngine.csproj --no-build -- --codemap 2>&1 | Select-Object -Last 1
} | Out-Null

Step "unit tests" {
    $out = dotnet test Tests -nologo 2>&1
    $sum = $out | Select-String "Passed!|Failed!" | Select-Object -First 1
    $fails = $out | Select-String "^\s+Failed | error CS" | ForEach-Object { ($_.Line -replace '\[C:.*$', '').Trim() } | Select-Object -First 5
    @("$sum".Trim()) + $fails
} | Out-Null

if (-not $Fast) {
    Step "scenarios vs baselines" {
        $out = pwsh -NoProfile -File Art\scenarios.ps1 -NoBuild 2>&1
        $out | Where-Object { $_ -match "CHANGED|FAILED|no baseline" } | ForEach-Object { "$_".Trim() } | Select-Object -First 5
    } | Out-Null
    Step "fuzz every level (20 s each)" {
        $out = pwsh -NoProfile -File Art\fuzz.ps1 -NoBuild -Seeds 1 -Seconds 20 2>&1
        $out | Where-Object { $_ -match "FAIL|Replay it" } | ForEach-Object { "$_".Trim() } | Select-Object -First 6
    } | Out-Null
    Step "flow bot on every level (40 s)" {
        $out = pwsh -NoProfile -File Art\fuzz.ps1 -NoBuild -FlowBot -Seeds 1 -Seconds 40 2>&1
        $out | Where-Object { $_ -match "FAIL|Replay it" } | ForEach-Object { "$_".Trim() } | Select-Object -First 6
    } | Out-Null
    Step "map check every level" {
        $bad = @()
        foreach ($l in Get-ChildItem Content\Levels\*.json) {
            dotnet run --project RelicEngine.csproj --no-build -- --map $l.Name --out "$scratch\map_$($l.BaseName)" 2>&1 | Out-Null
            if ($LASTEXITCODE -ne 0) { $bad += "$($l.Name): map failed" ; continue }
            $bad += Get-Content "$scratch\map_$($l.BaseName)\map_report.txt" | Select-String -CaseSensitive "  PROBLEM  |^REACH:|NO   exit|NO   checkpoint" | ForEach-Object { "$($l.Name): $($_.Line.Trim())" }
        }
        if ($bad.Count -gt 0) { $global:LASTEXITCODE = 1 } else { $global:LASTEXITCODE = 0 }
        $bad | Select-Object -First 6
    } | Out-Null
}

if ($Full) {
    Step "self-test" {
        dotnet run --project RelicEngine.csproj --no-build -- --selftest "$scratch\selftest" 2>&1 | Out-Null
        $r = Get-Content "$scratch\selftest\selftest_report.txt"
        $sum = ($r | Select-String "passed, \d+ failed").Line
        $global:LASTEXITCODE = $(if ($sum -match ", 0 failed") { 0 } else { 1 })
        @($sum) + ($r | Select-String "^FAIL" | ForEach-Object { $_.Line } | Select-Object -First 4)
    } | Out-Null
    Step "release exes (build-exe)" {
        $out = dotnet publish RelicEngine.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o build -nologo -v q 2>&1
        if ($LASTEXITCODE -eq 0) { Copy-Item build\RelicEngine.exe build\RelicEditor.exe -Force }
        $out | Select-String " error " | Select-Object -First 3 | ForEach-Object { "$_".Trim() }
    } | Out-Null
    Step "every level plays in the exe" {
        $bad = @()
        Push-Location build
        foreach ($l in Get-ChildItem ..\Content\Levels\*.json) {
            .\RelicEngine.exe --fuzz $l.Name --seconds 3 --out "$scratch\exe_$($l.BaseName)" 2>&1 | Out-Null
            if ($LASTEXITCODE -ne 0) { $bad += "$($l.Name): " + ((Get-Content "$scratch\exe_$($l.BaseName)\fuzz_report.txt" -ErrorAction SilentlyContinue | Select-Object -Index 2) -replace "^FAILED after [\d.]+ s: ", "") }
        }
        Pop-Location
        $global:LASTEXITCODE = [int]($bad.Count -gt 0)
        $bad
    } | Out-Null
}

$failed = @($results | Where-Object Result -eq "FAIL").Count
Write-Host ""
Write-Host $(if ($failed -eq 0) { "All $($results.Count) steps passed." } else { "$failed of $($results.Count) steps FAILED." }) -ForegroundColor $(if ($failed -eq 0) { "Green" } else { "Red" })
exit ([int]($failed -gt 0))
