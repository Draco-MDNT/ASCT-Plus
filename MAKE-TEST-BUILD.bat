@echo off
setlocal
title Make an ASCT+ test build
cd /d "%~dp0"

rem ============================================================
rem  Makes ASCTPlus-<version>-test.<N>.zip for the test PC.
rem
rem  On the test PC: put the zip in Downloads (or S:\ASCT+\ASCTPlus Test
rem  Builds), open ASCT+ and click Update. It offers the newest test build.
rem
rem  The zip contains test-channel.txt, so the installed copy keeps
rem  watching those folders for the next test build. Public releases
rem  (MAKE-RELEASE.bat) never include it.
rem ============================================================

rem ---- Read the version from the project file ----
for /f "usebackq delims=" %%v in (`powershell -NoProfile -Command "([xml](Get-Content 'ASA-Manager\ARK Server Creation Tool.csproj')).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1"`) do set "VER=%%v"
if "%VER%"=="" (
    echo Couldn't read ^<Version^> from "ASA-Manager\ARK Server Creation Tool.csproj".
    if not defined ASCT_NO_PAUSE pause
    exit /b 1
)

rem ---- Next test number: one higher than any test zip for this version here, in Downloads or in the test builds folder ----
for /f "usebackq delims=" %%n in (`powershell -NoProfile -Command "$max=0; foreach($d in @('%~dp0', (Join-Path $env:USERPROFILE 'Downloads'), 'S:\ASCT+\ASCTPlus Test Builds')){ if(Test-Path $d){ Get-ChildItem -Path $d -Filter 'ASCTPlus-%VER%-test.*.zip' | ForEach-Object { if($_.Name -match 'test\.(\d+)\.zip$'){ $n=[int]$Matches[1]; if($n -gt $max){$max=$n} } } } }; $max+1"`) do set "N=%%n"
if "%N%"=="" set "N=1"

echo ============================================================
echo  Making ASCT+ test build v%VER% test %N%
echo  (your ARK servers and the ASCT+ you have open are not touched)
echo ============================================================
echo.

set "DOTNET=dotnet"
where dotnet >nul 2>nul
if errorlevel 1 (
    if exist "%ProgramFiles%\dotnet\dotnet.exe" set "DOTNET=%ProgramFiles%\dotnet\dotnet.exe"
)

set "OUT=%~dp0ASCT-test-build"
set "ZIPNAME=ASCTPlus-%VER%-test.%N%.zip"
set "ZIP=%~dp0%ZIPNAME%"
if exist "%OUT%" rmdir /s /q "%OUT%"

echo Building... this takes a minute or two.
"%DOTNET%" publish "ASA-Manager\ARK Server Creation Tool.csproj" -c Release -r win-x64 --self-contained false -o "%OUT%" -p:InformationalVersion=%VER%-test.%N% > "%~dp0build-test-log.txt" 2>&1
if errorlevel 1 (
    echo.
    echo BUILD FAILED. The errors are saved in build-test-log.txt.
    echo.
    findstr /i /c:" error " "%~dp0build-test-log.txt"
    if not defined ASCT_NO_PAUSE pause
    exit /b 1
)

rem ---- dotnet can return "success" without building (e.g. no .NET SDK installed), so check the app is really there ----
if not exist "%OUT%\ARK Server Creation Tool.exe" (
    echo.
    echo BUILD FAILED: the app wasn't built. Is the .NET 9 SDK installed? Details are in build-test-log.txt.
    echo.
    type "%~dp0build-test-log.txt"
    if not defined ASCT_NO_PAUSE pause
    exit /b 1
)

rem ---- The phone page lives in a "web" folder next to ASCT+, so ship it too ----
robocopy "%~dp0ASA-Manager\Web" "%OUT%\web" index.html manifest.webmanifest icon-180.png icon-512.png /NFL /NDL /NJH /NJS /NP >nul

rem ---- Never ship personal settings ----
del /q "%OUT%\ASCTGlobalConfig.json" 2>nul
del /q "%OUT%\*.pdb" 2>nul

rem ---- Test channel: where the test PC looks for new test builds ----
rem      (%%USERPROFILE%% is worked out on the test PC, so it's that PC's Downloads)
(
    echo # ASCT+ test PC: test builds come from these folders instead of GitHub.
    echo # Delete this file to go back to normal GitHub updates.
    echo S:\ASCT+\ASCTPlus Test Builds
    echo %%USERPROFILE%%\Downloads
) > "%OUT%\test-channel.txt"

rem ---- What's new: shown in the update popup on the test PC (edit TEST-NOTES.txt before running) ----
if exist "%~dp0TEST-NOTES.txt" (
    copy /y "%~dp0TEST-NOTES.txt" "%OUT%\TEST-NOTES.txt" >nul
) else (
    echo Test build %N% of v%VER%.> "%OUT%\TEST-NOTES.txt"
)

echo Zipping...
if exist "%ZIP%" del /q "%ZIP%"
powershell -NoProfile -Command "Compress-Archive -Path '%OUT%\*' -DestinationPath '%ZIP%' -Force"
if not exist "%ZIP%" (
    echo Couldn't make %ZIPNAME%.
    if not defined ASCT_NO_PAUSE pause
    exit /b 1
)

echo.
echo ============================================================
echo  Done! %ZIPNAME% is ready.
echo.
echo  On the test PC:
echo    1. Put %ZIPNAME% in Downloads
echo    2. Open ASCT+ and click the Update button
echo.
echo  First time only: if the test PC has a normal (GitHub) copy of
echo  ASCT+, unzip this build over it once by hand. After that the
echo  Update button finds new test builds in Downloads by itself.
echo ============================================================
echo.
if not defined ASCT_NO_PAUSE start "" explorer /select,"%ZIP%"
if not defined ASCT_NO_PAUSE pause
