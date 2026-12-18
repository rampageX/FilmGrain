@echo off
setlocal DisableDelayedExpansion
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\Run_Bundle.ps1"
set "RC=%ERRORLEVEL%"
if not "%RC%"=="0" echo Test runner stopped. Existing logs are retained.
pause
exit /b %RC%
