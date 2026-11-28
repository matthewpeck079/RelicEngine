@echo off
REM Builds the game (RelicEngine.exe) and the level editor (RelicEditor.exe) into the "build" folder.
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

REM The editor is the same program: named RelicEditor.exe it opens as the level editor.
copy /Y "build\RelicEngine.exe" "build\RelicEditor.exe" >nul

echo.
echo Done!
echo   Game:         %~dp0build\RelicEngine.exe
echo   Level editor: %~dp0build\RelicEditor.exe
echo Keep the "Content" folder next to them - it holds the levels, models and textures.
start "" "%~dp0build"
pause
