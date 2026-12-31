@echo off
setlocal EnableExtensions DisableDelayedExpansion
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Tools\Install_InterpolationCandidate.ps1"
if errorlevel 1 echo Candidate setup failed. See the error above.
pause
