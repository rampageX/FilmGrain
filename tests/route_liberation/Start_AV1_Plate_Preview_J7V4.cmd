@echo off
setlocal DisableDelayedExpansion
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0tests\route_liberation\Start_AV1_Plate_Preview_J7V4.ps1"
set "FGS_TEST_EXIT=%ERRORLEVEL%"
pause
exit /b %FGS_TEST_EXIT%
