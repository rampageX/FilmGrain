@echo off
setlocal DisableDelayedExpansion
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "%~dp0Start_HDR_Live_LUT_T9H4.ps1" %*
set "rc=%errorlevel%"
pause
exit /b %rc%
