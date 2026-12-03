# Checks every script copied out of Roblox Studio against MANIFEST.tsv (byte length + Adler-32 of the source).
# Run: pwsh Port\roblox\verify_src.ps1   (exit 1 if any file is missing or differs)
$root = $PSScriptRoot
$bad = 0
foreach ($line in Get-Content "$root\MANIFEST.tsv") {
    if ($line -notmatch "`t") { continue }
    $class, $name, $len, $sum = $line -split "`t"
    $path = Join-Path "$root\src" (($name -replace '\.', '\') + '.lua')
    if (-not (Test-Path $path)) { "MISSING  $name"; $bad++; continue }
    $bytes = [IO.File]::ReadAllBytes($path)
    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) { $bytes = $bytes[3..($bytes.Length - 1)] }
    $a = 1; $b = 0
    foreach ($x in $bytes) { $a = ($a + $x) % 65521; $b = ($b + $a) % 65521 }
    $got = [int64]$b * 65536 + $a
    if ($bytes.Length -ne [int]$len -or $got -ne [int64]$sum) { "DIFFERS  $name  bytes $($bytes.Length)/$len"; $bad++ }
}
"$bad problem(s)"
exit ([int]($bad -gt 0))
