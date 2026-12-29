@echo off
setlocal
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-Sea-Fantasy.ps1"
set "RC=%errorlevel%"
echo.
pause
exit /b %RC%
