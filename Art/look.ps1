# One command to see the game as it looks right now (run from the project folder):
#   pwsh Art\look.ps1              build, then take pictures of every level
#   pwsh Art\look.ps1 -Art         rebuild the PS1 art in Blender first
# (For a before/after, the game takes "--nops1" to show the original look.)
# Pictures go to Art\shots\latest: the game's own screenshots of each level, plus player_<level>.png,
# the middle of the first one blown up 3x with square pixels so the player can be judged close up.
param([switch]$Art, [string]$Out = "Art\shots\latest")
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
$blender = "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe"

if ($Art) {
    & $blender --background --factory-startup --python Art\build_ps1.py | Select-String "^\[ps1\] \w+:|Traceback|Error"
    & $blender --background --factory-startup --python Art\build_explorer.py -- --ps1 | Select-String "PS1 explorer|Traceback|Error"
}

dotnet build RelicEngine.csproj -nologo -v q | Select-String " error |Build succeeded" | Select-Object -First 5
if ($LASTEXITCODE -ne 0) { throw "build failed" }

$dir = Join-Path $root $Out
New-Item -ItemType Directory -Force $dir | Out-Null
Add-Type -AssemblyName System.Drawing
foreach ($level in Get-ChildItem Content\Levels\*.json) {
    dotnet run --project RelicEngine.csproj --no-build -- --shots $dir --play $level.Name 2>&1 | Out-Null
    $first = Join-Path $dir "game_$($level.BaseName)_1.png"
    if (-not (Test-Path $first)) { Write-Warning "no picture for $($level.Name)"; continue }
    # The player stands a little below the middle of the picture.
    $src = [System.Drawing.Bitmap]::FromFile($first)
    $w = [int]($src.Width / 4); $h = [int]($src.Height / 2)
    $crop = New-Object System.Drawing.Rectangle ([int](($src.Width - $w) / 2)), ([int]($src.Height * 0.33)), $w, $h
    $big = New-Object System.Drawing.Bitmap ($w * 3), ($h * 3)
    $g = [System.Drawing.Graphics]::FromImage($big)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
    $g.DrawImage($src, (New-Object System.Drawing.Rectangle 0, 0, $big.Width, $big.Height), $crop, [System.Drawing.GraphicsUnit]::Pixel)
    $big.Save((Join-Path $dir "player_$($level.BaseName).png"))
    $g.Dispose(); $big.Dispose(); $src.Dispose()
}
# The player from the front and side in every pose (this scene is dimly lit; judge shapes here, colour in the levels).
dotnet run --project RelicEngine.csproj --no-build -- --poses $dir 2>&1 | Out-Null
Get-ChildItem $dir -Filter *.png | Select-Object -ExpandProperty Name
