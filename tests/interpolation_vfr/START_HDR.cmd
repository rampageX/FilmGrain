@echo off
setlocal DisableDelayedExpansion
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Tools\Run_VfrAcceptance.ps1" -HdrOnly
set "RC=%ERRORLEVEL%"
echo.
pause
exit /b %RC%
