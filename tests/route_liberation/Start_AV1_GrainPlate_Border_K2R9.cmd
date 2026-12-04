@echo off
setlocal DisableDelayedExpansion
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "%~dp0Start_RL_R18_T8K4.ps1" -Av1PlateOverlayRetry
set "rc=%errorlevel%"
pause
exit /b %rc%
