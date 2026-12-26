@echo off
setlocal DisableDelayedExpansion
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Tools\Run_OccFGv2.ps1"
set "RC=%ERRORLEVEL%"
echo.
pause
exit /b %RC%
