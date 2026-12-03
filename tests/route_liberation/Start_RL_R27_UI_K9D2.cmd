@echo off
setlocal DisableDelayedExpansion
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -STA -ExecutionPolicy Bypass -File "%~dp0Start_RL_R27_UI_K9D2.ps1" -SdrAiGpuExpand
exit /b %errorlevel%
