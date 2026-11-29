# Which lines of the game's code anything actually runs: the unit tests, every scenario, the fuzz bot and the
# flow-field bot on every level, and the self-test, all together.
#   pwsh Art\coverage.ps1            (about 4 min)  -> Art\shots\coverage\coverage.txt, worst-covered files first
#   pwsh Art\coverage.ps1 -Quick     unit tests and scenarios only (about 1 min)
# A file at 0% is code that no check ever touches: a feature with no test at all. Uses dotnet-coverage, a local
# dev tool listed in dotnet-tools.json ("dotnet tool restore" fetches it).
param([switch]$Quick, [switch]$Runs)
$ErrorActionPreference = "Continue"
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
$out = "Art\shots\coverage"

if ($Runs) {
    # Everything that exercises the game, each a separate .NET process (dotnet-coverage follows them all).
    $dll = "bin\Debug\net8.0\RelicEngine.dll"
    $tmp = Join-Path ([IO.Path]::GetTempPath()) "relic_coverage"
    dotnet test Tests --no-build -nologo 2>&1 | Out-Null
    foreach ($s in Get-ChildItem Art\scenarios\*.txt) { dotnet $dll --scenario $s.FullName --out "$tmp\sc_$($s.BaseName)" 2>&1 | Out-Null }
    if (-not $Quick) {
        foreach ($l in Get-ChildItem Content\Levels\*.json) {
            dotnet $dll --fuzz $l.Name --seconds 20 --out "$tmp\fz_$($l.BaseName)" 2>&1 | Out-Null
            dotnet $dll --fuzz $l.Name --flowbot --seconds 30 --out "$tmp\fb_$($l.BaseName)" 2>&1 | Out-Null
            dotnet $dll --map $l.Name --out "$tmp\map_$($l.BaseName)" 2>&1 | Out-Null
        }
        dotnet $dll --selftest "$tmp\selftest" 2>&1 | Out-Null
    }
    exit 0
}

dotnet tool restore | Out-Null
dotnet build RelicEngine.csproj -nologo -v q | Select-String " error |Build succeeded" | Select-Object -First 3
dotnet build Tests -nologo -v q | Select-String " error " | Select-Object -First 3
New-Item -ItemType Directory -Force $out | Out-Null
$xml = Join-Path $root "$out\coverage.cobertura.xml"
$self = "pwsh -NoProfile -File `"$PSCommandPath`" -Runs" + $(if ($Quick) { " -Quick" } else { "" })
dotnet dotnet-coverage collect $self -f cobertura -o $xml 2>&1 | Select-String "error|Code coverage results" | Select-Object -First 3

# Per source file: lines that ran / lines that could run (a line counts once, whichever class or test reached it).
[xml]$doc = Get-Content $xml
$files = @{}
foreach ($class in $doc.SelectNodes("//class")) {
    $f = $class.filename
    if (-not $f -or $f -notmatch "\\(Core|Game|Editor)\\[^\\]+\.cs$") { continue }
    if (-not $files[$f]) { $files[$f] = @{} }
    foreach ($line in $class.SelectNodes("lines/line")) {
        $n = [int]$line.number; $hit = [int]$line.hits -gt 0
        $files[$f][$n] = $files[$f][$n] -or $hit
    }
}
$rows = foreach ($f in $files.Keys) {
    $total = $files[$f].Count; $ran = @($files[$f].Values | Where-Object { $_ }).Count
    [pscustomobject]@{ File = ($f -replace '^.*\\(Core|Game|Editor)\\', '$1\'); Lines = $total; Ran = $ran; Percent = [math]::Round(100 * $ran / [math]::Max(1, $total)) }
}
$all = ($rows | Measure-Object Lines -Sum).Sum; $ranAll = ($rows | Measure-Object Ran -Sum).Sum
$by = if ($Quick) { "unit tests and scenarios" } else { "unit tests, scenarios, fuzz and flow bots on every level, the map tool and the self-test" }
$report = New-Object System.Collections.Generic.List[string]
$report.Add("Coverage: $ranAll of $all lines run ($([math]::Round(100 * $ranAll / [math]::Max(1, $all)))%) by $by")
$report.Add("")
$report.Add("Never run at all (no check touches these):")
$rows | Where-Object Percent -eq 0 | Sort-Object Lines -Descending | ForEach-Object { $report.Add(("  {0,-38} {1,5} lines" -f $_.File, $_.Lines)) }
$report.Add("")
$report.Add("Everything, least covered first:")
$rows | Sort-Object Percent, @{ e = { -$_.Lines } } | ForEach-Object { $report.Add(("  {0,-38} {1,4}%  {2,5} of {3,5} lines" -f $_.File, $_.Percent, $_.Ran, $_.Lines)) }
$report | Set-Content "$out\coverage.txt"
$report | Select-Object -First 30
