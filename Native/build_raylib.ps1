# Builds Native\raylib.dll: raylib 5.5 (the version Raylib-cs 7.0.1 wraps) with OpenGL 4.3 support in rlgl and a
# 4.6 context requested (falls back to 3.3 when the driver has no 4.6). The stock Raylib-cs dll only asks for 3.3.
# Needs git and the Visual Studio C++ build tools. Run: pwsh Native\build_raylib.ps1
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$work = Join-Path ([IO.Path]::GetTempPath()) 'relic_raylib_build'
if (Test-Path $work) { Remove-Item -Recurse -Force $work }
git clone --quiet --depth 1 --branch 5.5 https://github.com/raysan5/raylib "$work\raylib" 2>$null
if ($LASTEXITCODE) { throw 'git clone of raylib 5.5 failed' }

# The two changes to raylib: ask for 4.6 instead of 4.3, and retry with 3.3 if the window can't be made.
$f = "$work\raylib\src\platforms\rcore_desktop_glfw.c"
$t = (Get-Content $f -Raw).Replace("`r`n", "`n")
$hint = "        glfwWindowHint(GLFW_CONTEXT_VERSION_MAJOR, 4);          // Choose OpenGL major version (just hint)`n        glfwWindowHint(GLFW_CONTEXT_VERSION_MINOR, 3);"
if (-not $t.Contains($hint)) { throw 'raylib source changed: 4.3 hint not found' }
$t = $t.Replace($hint, $hint.Replace('MINOR, 3)', 'MINOR, 6)'))
foreach ($a in @('CORE.Window.display.width, CORE.Window.display.height, (CORE.Window.title != 0)? CORE.Window.title : " ", monitor, NULL',
                 'creationWidth, creationHeight, (CORE.Window.title != 0)? CORE.Window.title : " ", NULL, NULL'))
{
    $line = "        platform.handle = glfwCreateWindow($a);"
    if (-not $t.Contains($line)) { throw "raylib source changed: window creation not found" }
    $t = $t.Replace($line, $line + @"

        if ((platform.handle == NULL) && (rlGetVersion() == RL_OPENGL_43))   // Relic Engine: no 4.6 -> 3.3
        {
            TRACELOG(LOG_WARNING, "GLFW: OpenGL 4.6 context not available, falling back to 3.3");
            glfwWindowHint(GLFW_CONTEXT_VERSION_MAJOR, 3);
            glfwWindowHint(GLFW_CONTEXT_VERSION_MINOR, 3);
            platform.handle = glfwCreateWindow($a);
        }
"@.Replace("`r`n", "`n"))
}
Set-Content $f $t -NoNewline

# Compile with MSVC (the same source files and defaults raylib's own CMake build uses).
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw 'Visual Studio C++ build tools not found' }
$src = "$work\raylib\src"
$files = 'rcore.c rshapes.c rtextures.c rtext.c rmodels.c utils.c raudio.c rglfw.c'
$cmd = "call `"$vs\VC\Auxiliary\Build\vcvars64.bat`" >nul && cd /d `"$src`" && cl /nologo /O2 /MT /W0 /LD /DPLATFORM_DESKTOP /DPLATFORM_DESKTOP_GLFW /DGRAPHICS_API_OPENGL_43 /DBUILD_LIBTYPE_SHARED /D_CRT_SECURE_NO_WARNINGS /Iexternal/glfw/include $files /Fe:raylib.dll /link opengl32.lib gdi32.lib winmm.lib user32.lib shell32.lib"
cmd /c $cmd
if ($LASTEXITCODE -or -not (Test-Path "$src\raylib.dll")) { throw 'raylib build failed' }
Copy-Item "$src\raylib.dll" "$here\raylib.dll" -Force
Write-Host "Built $here\raylib.dll ($((Get-Item "$here\raylib.dll").Length) bytes)"
