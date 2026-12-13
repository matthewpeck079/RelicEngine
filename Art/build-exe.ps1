# The build-exe.bat window: builds the game (build\RelicEngine.exe) and the level editor (build\RelicEditor.exe),
# showing the progress and the log, then whether it worked. Windows PowerShell 5.1 + WinForms, nothing to install.
#   -Window       this is the window itself (without it the script starts itself hidden, so no console shows)
#   -Shot <png>   when finished, save a picture of the window and close it (exit code 0 = built), for checks
param([switch]$Window, [string]$Shot)

if (-not $Window) {
    # Started with no console at all, so Windows opens no console (or Windows Terminal tab) for it. Not
    # "-WindowStyle Hidden": Windows would apply that to the build window too, the first window it shows.
    $psi = New-Object Diagnostics.ProcessStartInfo "powershell.exe"
    $psi.Arguments = "-NoProfile -ExecutionPolicy Bypass -STA -File `"$PSCommandPath`" -Window"
    if ($Shot) { $psi.Arguments += " -Shot `"$Shot`"" }
    $psi.UseShellExecute = $false; $psi.CreateNoWindow = $true
    [void][Diagnostics.Process]::Start($psi)
    exit 0
}

Add-Type -AssemblyName System.Windows.Forms, System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$root = Split-Path $PSScriptRoot -Parent
$build = Join-Path $root "build"
$log = Join-Path ([IO.Path]::GetTempPath()) "relic_build_$PID.log"
$script:pos = 0
$script:exitCode = 1
$script:proc = $null
$clock = [Diagnostics.Stopwatch]::StartNew()

$form = New-Object Windows.Forms.Form -Property @{
    Text = "Relic Engine - build"; Width = 780; Height = 500; StartPosition = "CenterScreen"
    MinimumSize = New-Object Drawing.Size(480, 300); Font = New-Object Drawing.Font("Segoe UI", 9)
}
$status = New-Object Windows.Forms.Label -Property @{
    Dock = "Top"; Height = 38; Padding = New-Object Windows.Forms.Padding(10, 10, 10, 0)
    Font = New-Object Drawing.Font("Segoe UI", 11); Text = "Building the game and the level editor..."
}
$bar = New-Object Windows.Forms.ProgressBar -Property @{ Dock = "Top"; Height = 16; Style = "Marquee"; MarqueeAnimationSpeed = 30 }
$text = New-Object Windows.Forms.TextBox -Property @{
    Dock = "Fill"; Multiline = $true; ReadOnly = $true; ScrollBars = "Vertical"; WordWrap = $true
    Font = New-Object Drawing.Font("Consolas", 9); BackColor = [Drawing.Color]::White
}
$buttons = New-Object Windows.Forms.FlowLayoutPanel -Property @{ Dock = "Bottom"; Height = 42; FlowDirection = "RightToLeft"; Padding = New-Object Windows.Forms.Padding(6) }
function New-Button([string]$label) {
    $b = New-Object Windows.Forms.Button -Property @{ Text = $label; AutoSize = $true; Padding = New-Object Windows.Forms.Padding(8, 0, 8, 0) }
    $buttons.Controls.Add($b); $b
}
$close = New-Button "Close"
$copy = New-Button "Copy log"
$open = New-Button "Open build folder"
$open.Enabled = $false
# Docking goes from the last added inwards: status on top, then the bar, buttons at the bottom, the log fills the rest.
$form.Controls.AddRange(@($text, $buttons, $bar, $status))

function Add-Log([string]$s) { $text.AppendText(($s -replace "`r?`n", "`r`n")) }

function Read-Log {
    if (-not (Test-Path $log)) { return }
    $fs = [IO.File]::Open($log, 'Open', 'Read', 'ReadWrite')
    try { $fs.Position = $script:pos; $new = (New-Object IO.StreamReader($fs)).ReadToEnd(); $script:pos = $fs.Position } finally { $fs.Dispose() }
    if ($new) { Add-Log $new }
}

function Finish([int]$code) {
    if ($code -eq 0) {
        # The editor is the same program: named RelicEditor.exe it opens as the level editor.
        try { Copy-Item (Join-Path $build "RelicEngine.exe") (Join-Path $build "RelicEditor.exe") -Force -ErrorAction Stop
              # ...and named RelicLive.exe it opens the live window (Game/LiveReload.cs).
              Copy-Item (Join-Path $build "RelicEngine.exe") (Join-Path $build "RelicLive.exe") -Force -ErrorAction Stop }
        catch { $code = 1; Add-Log "`nCouldn't make RelicEditor.exe / RelicLive.exe (is one open?): $($_.Exception.Message)`n" }
    }
    $bar.Style = "Blocks"; $bar.Value = 100
    $secs = [int]$clock.Elapsed.TotalSeconds
    if ($code -eq 0) {
        $status.Text = "Done in $secs s:  build\RelicEngine.exe (game),  build\RelicEditor.exe (level editor),  build\RelicLive.exe (live window)"
        $status.ForeColor = [Drawing.Color]::DarkGreen
        Add-Log "`nDone!`n  Game:         $build\RelicEngine.exe`n  Level editor: $build\RelicEditor.exe`n  Live window:  $build\RelicLive.exe`nKeep the `"Content`" folder next to them - it holds the levels, models and textures.`n"
        $open.Enabled = $true
        $form.AcceptButton = $open
    } else {
        $status.Text = "Build failed after $secs s. Press Copy log and send it to Claude."
        $status.ForeColor = [Drawing.Color]::Firebrick
        $bar.Visible = $false
        $form.AcceptButton = $copy
    }
    $script:exitCode = $code
    if ($Shot) {
        $form.Refresh()
        $bmp = New-Object Drawing.Bitmap($form.Width, $form.Height)
        $form.DrawToBitmap($bmp, (New-Object Drawing.Rectangle(0, 0, $form.Width, $form.Height)))
        $bmp.Save($Shot); $bmp.Dispose()
        $form.Close()
    }
}

$timer = New-Object Windows.Forms.Timer -Property @{ Interval = 250 }
$timer.Add_Tick({
    Read-Log
    if ($script:proc.HasExited) { $timer.Stop(); Read-Log; Finish $script:proc.ExitCode }
    else { $status.Text = "Building the game and the level editor...  $([int]$clock.Elapsed.TotalSeconds) s" }
})

$form.Add_Shown({
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        Add-Log "The .NET SDK isn't installed. Get the .NET 8 SDK (or newer): https://dotnet.microsoft.com/download`n"
        Finish 1; return
    }
    # Same build as before (and as check.ps1 -Full); cmd writes the log, the window reads it as it grows.
    $psi = New-Object Diagnostics.ProcessStartInfo "cmd.exe"
    $psi.Arguments = "/c dotnet publish RelicEngine.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o build -nologo > `"$log`" 2>&1"
    $psi.WorkingDirectory = $root; $psi.UseShellExecute = $false; $psi.CreateNoWindow = $true
    Add-Log "dotnet publish RelicEngine.csproj -c Release -r win-x64 (single file) -> build\`n`n"
    $script:proc = [Diagnostics.Process]::Start($psi)
    $timer.Start()
})
$form.Add_FormClosing({
    # Closing mid-build stops the build too (dotnet and everything it started).
    if ($script:proc -and -not $script:proc.HasExited) { & taskkill /PID $script:proc.Id /T /F 2>&1 | Out-Null }
})
$open.Add_Click({ Start-Process explorer.exe $build })
$copy.Add_Click({ [Windows.Forms.Clipboard]::SetText($status.Text + "`r`n`r`n" + $text.Text) })
$close.Add_Click({ $form.Close() })

[Windows.Forms.Application]::Run($form)
Remove-Item $log -ErrorAction SilentlyContinue
exit $script:exitCode
