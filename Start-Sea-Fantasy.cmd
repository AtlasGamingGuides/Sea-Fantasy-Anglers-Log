@echo off
setlocal
cd /d "%~dp0"
title Sea Fantasy Angler's Log - Local Sync
where py.exe >nul 2>nul
if not errorlevel 1 (
    py -3 -c "import sys; assert sys.version_info >= (3,8)" >nul 2>nul
    if not errorlevel 1 (
        py -3 "%~dp0sea_sync.py"
        goto done
    )
)
for /f "delims=" %%P in ('where python.exe 2^>nul ^| findstr /v /i "WindowsApps"') do (
    "%%P" -c "import sys; assert sys.version_info >= (3,8)" >nul 2>nul
    if not errorlevel 1 (
        "%%P" "%~dp0sea_sync.py"
        goto done
    )
)
echo Python 3.8 or newer is required for local sync.
echo Install Python 3 from https://www.python.org/downloads/windows/ and enable Add Python to PATH.
echo You can still open Sea-Fantasy-Tracker.html directly for manual save import.
pause
exit /b 1
:done
set "RC=%errorlevel%"
if not "%RC%"=="0" pause
exit /b %RC%
