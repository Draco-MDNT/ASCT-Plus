@echo off
setlocal
title Install a source build into an existing ASCT+
cd /d "%~dp0"

set "NEW=%~dp0ASCT-build"
if not exist "%NEW%\ARK Server Creation Tool.exe" (
    echo There's no build yet. Run BUILD.bat first.
    pause
    exit /b 1
)

rem ---- Which ASCT+ folder to update (remembered for next time in install-target.txt) ----
set "TARGET="
if exist "%~dp0install-target.txt" set /p TARGET=<"%~dp0install-target.txt"
if defined TARGET (
    echo Last time you installed to:
    echo     %TARGET%
    set /p "ANSWER=Press Enter to use it again, or type another folder: "
) else (
    set /p "ANSWER=Folder of your existing ASCT+ (the one with ARK Server Creation Tool.exe): "
)
if defined ANSWER set "TARGET=%ANSWER:"=%"
if not defined TARGET (
    echo No folder given.
    pause
    exit /b 1
)
if not exist "%TARGET%\ARK Server Creation Tool.exe" (
    echo Couldn't find "ARK Server Creation Tool.exe" in:
    echo     %TARGET%
    pause
    exit /b 1
)
> "%~dp0install-target.txt" echo %TARGET%

:checkrunning
tasklist /fi "imagename eq ARK Server Creation Tool.exe" 2>nul | find /i "ARK Server Creation Tool.exe" >nul
if not errorlevel 1 (
    echo.
    echo ASCT+ is still open.
    echo Right-click the ASCT+ icon next to the clock and choose "Exit ASCT".
    echo Your ARK servers KEEP RUNNING while ASCT+ is closed.
    echo Then come back here and press a key.
    pause >nul
    goto checkrunning
)

set "BACKUP=%TARGET%-backup"
if not exist "%BACKUP%\ARK Server Creation Tool.exe" (
    echo Backing up your current ASCT+ to "%BACKUP%" ...
    robocopy "%TARGET%" "%BACKUP%" /E /NFL /NDL /NJH /NJS /NP /XD ASCT-Backups >nul
)

echo Installing (your settings, servers and logs are kept)...
robocopy "%NEW%" "%TARGET%" /E /NFL /NDL /NJH /NJS /NP /XF ASCTGlobalConfig.json ASCT_RestartLog.txt >nul
if errorlevel 8 (
    echo.
    echo Copying failed. Your previous version is in "%BACKUP%".
    pause
    exit /b 1
)

echo.
echo ============================================================
echo  Done! Open ASCT+ again. It finds your running servers by itself.
echo  To undo: exit ASCT+ and copy "%BACKUP%" back over the folder.
echo ============================================================
echo.
pause
