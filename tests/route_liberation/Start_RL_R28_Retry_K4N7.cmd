@echo off
setlocal DisableDelayedExpansion
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "%~dp0Start_RL_R28_Retry_K4N7.ps1" %*
set "rc=%errorlevel%"
pause
exit /b %rc%
