@echo off
setlocal DisableDelayedExpansion
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0tests\route_liberation\Start_AV1_Plate_EOF_M4T8.ps1"
set "FGS_EXIT=%ERRORLEVEL%"
pause
exit /b %FGS_EXIT%
