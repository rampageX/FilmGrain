@echo off
setlocal DisableDelayedExpansion
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Start_Small_Fixes_K4M8.ps1"
exit /b %errorlevel%
