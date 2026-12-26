@echo off
setlocal DisableDelayedExpansion
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Tools\Start_OccFGv2_UI.ps1"
set "RC=%ERRORLEVEL%"
echo.
pause
exit /b %RC%
