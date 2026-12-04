@echo off
setlocal DisableDelayedExpansion
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "%~dp0Start_AV1_GrainPlate_UI_F6V2.ps1"
set "rc=%errorlevel%"
pause
exit /b %rc%
