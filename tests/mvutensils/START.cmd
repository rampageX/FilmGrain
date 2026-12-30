@echo off
setlocal DisableDelayedExpansion
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Tools\Start_MvuAcceptance.ps1"
if errorlevel 1 pause
