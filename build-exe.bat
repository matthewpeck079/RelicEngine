@echo off
REM Builds the game (RelicEngine.exe) and the level editor (RelicEditor.exe) into the "build" folder.
REM Needs the .NET 8 SDK (or newer): https://dotnet.microsoft.com/download
REM The build runs in its own window with the progress and the log (Art\build-exe.ps1). This .bat only hands it
REM off and quits at once, so its console closes straight away: PowerShell starts in a console with no window
REM (conhost --headless) instead of in this one (waiting for PowerShell to start kept it up for about a second).
start "" conhost.exe --headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Art\build-exe.ps1"
