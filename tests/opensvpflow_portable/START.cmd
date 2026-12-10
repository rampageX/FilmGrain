@echo off
setlocal DisableDelayedExpansion
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "%~dp0_OpenSVPFlow\Prepare_Runtime.ps1"
set "RC=%ERRORLEVEL%"
echo.
if not "%RC%"=="0" echo Runtime preparation failed. See the error above.
pause
exit /b %RC%
