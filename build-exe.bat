@echo off
REM Builds the game (RelicEngine.exe) and the level editor (RelicEditor.exe) into the "build" folder.
REM Needs the .NET 8 SDK (or newer): https://dotnet.microsoft.com/download
REM The build runs in its own window with the progress and the log (Art\build-exe.ps1). Windows shows this
REM .bat's console for a moment; it closes as soon as the build window opens.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Art\build-exe.ps1"
