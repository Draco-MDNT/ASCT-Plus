@echo off
setlocal
title Make an ASCT+ release for GitHub
cd /d "%~dp0"

rem ---- Read the version from the project file ----
for /f "usebackq delims=" %%v in (`powershell -NoProfile -Command "([xml](Get-Content 'ASA-Manager\ARK Server Creation Tool.csproj')).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1"`) do set "VER=%%v"
if "%VER%"=="" (
    echo Couldn't read ^<Version^> from "ASA-Manager\ARK Server Creation Tool.csproj".
    pause
    exit /b 1
)

echo ============================================================
echo  Making ASCT+ release v%VER%
echo  (your ARK servers and the ASCT+ you have open are not touched)
echo ============================================================
echo.

set "DOTNET=dotnet"
where dotnet >nul 2>nul
if errorlevel 1 (
    if exist "%ProgramFiles%\dotnet\dotnet.exe" set "DOTNET=%ProgramFiles%\dotnet\dotnet.exe"
)

set "OUT=%~dp0ASCT-release"
set "ZIP=%~dp0ASCTPlus.zip"
if exist "%OUT%" rmdir /s /q "%OUT%"
if exist "%ZIP%" del /q "%ZIP%"

echo Building... this takes a minute or two.
"%DOTNET%" publish "ASA-Manager\ARK Server Creation Tool.csproj" -c Release -r win-x64 --self-contained false -o "%OUT%" > "%~dp0build-release-log.txt" 2>&1
if errorlevel 1 (
    echo.
    echo BUILD FAILED. The errors are saved in build-release-log.txt.
    echo.
    findstr /i /c:" error " "%~dp0build-release-log.txt"
    pause
    exit /b 1
)

rem ---- The phone page lives in a "web" folder next to ASCT+, so ship it too ----
robocopy "%~dp0ASA-Manager\Web" "%OUT%\web" index.html manifest.webmanifest icon-180.png icon-512.png /NFL /NDL /NJH /NJS /NP >nul

rem ---- Never ship personal settings ----
del /q "%OUT%\ASCTGlobalConfig.json" 2>nul
del /q "%OUT%\*.pdb" 2>nul

echo Zipping...
powershell -NoProfile -Command "Compress-Archive -Path '%OUT%\*' -DestinationPath '%ZIP%' -Force"
if not exist "%ZIP%" (
    echo Couldn't make ASCTPlus.zip.
    pause
    exit /b 1
)

echo.
echo ============================================================
echo  Done! ASCTPlus.zip is ready (version v%VER%).
echo.
echo  On the GitHub page that opens now:
echo    1. Tag:    v%VER%      (click "Create new tag")
echo    2. Title:  ASCT+ v%VER%
echo    3. Write what changed (this shows in the update popup)
echo    4. Drag ASCTPlus.zip into the attachments box
echo    5. Click "Publish release"
echo.
echo  Everyone's Update button will then offer v%VER%.
echo ============================================================
echo.
start "" explorer /select,"%ZIP%"
start "" "https://github.com/Draco-MDNT/ASCT-Plus/releases/new?tag=v%VER%&title=ASCT%%2B+v%VER%"
pause
