@echo off
REM Builds a standalone RelicEngine.exe into the "build" folder.
REM Needs the .NET 8 SDK (or newer): https://dotnet.microsoft.com/download
cd /d "%~dp0"

dotnet publish RelicEngine.csproj -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true ^
  -p:IncludeNativeLibrariesForSelfExtract=true ^
  -o build

if errorlevel 1 (
  echo.
  echo Build failed. Copy the errors above and send them to Claude.
  pause
  exit /b 1
)

echo.
echo Done! Your game is at: %~dp0build\RelicEngine.exe
echo Keep the "Content" folder next to the exe - it holds the levels.
start "" "%~dp0build"
pause
