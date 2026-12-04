@echo off
setlocal DisableDelayedExpansion
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Start_Small_Fixes_Q7J2.ps1"
exit /b %errorlevel%
