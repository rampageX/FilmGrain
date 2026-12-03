@echo off
setlocal DisableDelayedExpansion
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "%~dp0Start_RL_R28_Q6F8.ps1" -HdrPreserveMixed
set "rc=%errorlevel%"
pause
exit /b %rc%
