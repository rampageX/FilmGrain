@echo off
setlocal DisableDelayedExpansion
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "%~dp0Start_HDR_LUT_Compare_V5N8.ps1" %*
set "rc=%errorlevel%"
pause
exit /b %rc%
