@echo off
cd /d "%~dp0"
echo Video Kontrolcu - GitHub Release
echo.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0publish.ps1" -Build
echo.
pause
