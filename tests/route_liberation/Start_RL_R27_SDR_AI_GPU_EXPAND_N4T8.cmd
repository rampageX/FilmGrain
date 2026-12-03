@echo off
setlocal DisableDelayedExpansion
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -STA -ExecutionPolicy Bypass -File "%~dp0Start_RL_R23_K6Q8.ps1" -SdrAiGpuExpand
exit /b %errorlevel%
