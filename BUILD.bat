@echo off
setlocal
title Build ASCT+
cd /d "%~dp0"

echo ============================================================
echo  Building ASCT+ from source
echo  (running ARK servers and any open ASCT+ are not touched)
echo ============================================================
echo.

rem ---- Find the .NET 9 SDK ----
set "DOTNET=dotnet"
where dotnet >nul 2>nul
if errorlevel 1 (
    if exist "%ProgramFiles%\dotnet\dotnet.exe" set "DOTNET=%ProgramFiles%\dotnet\dotnet.exe"
)

"%DOTNET%" --list-sdks 2>nul | findstr /b "9." >nul
if errorlevel 1 (
    echo The .NET 9 SDK is not installed.
    echo Install it from https://dotnet.microsoft.com/download/dotnet/9.0
    echo or run:  winget install --id Microsoft.DotNet.SDK.9 -e
    echo.
    pause
    exit /b 1
)

echo Building... this takes a minute or two.
"%DOTNET%" publish "ASA-Manager\ARK Server Creation Tool.csproj" -c Release -r win-x64 --self-contained false -o "%~dp0ASCT-build" > "%~dp0build-log.txt" 2>&1
if errorlevel 1 (
    echo.
    echo BUILD FAILED. The full output is in build-log.txt. Errors:
    echo.
    findstr /i /c:" error " "%~dp0build-log.txt"
    echo.
    pause
    exit /b 1
)

rem ---- The phone page is also served from a "web" folder next to the exe ----
robocopy "%~dp0ASA-Manager\Web" "%~dp0ASCT-build\web" index.html manifest.webmanifest icon-180.png icon-512.png /NFL /NDL /NJH /NJS /NP >nul

echo.
echo ============================================================
echo  Done. The built app is in the ASCT-build folder.
echo  - New install: copy ASCT-build anywhere and run "ARK Server Creation Tool.exe"
echo  - Update an existing ASCT+: run INSTALL.bat
echo ============================================================
echo.
pause
