@echo off
setlocal DisableDelayedExpansion
set "PY=D:\msys64\ucrt64\bin\python.exe"
if not exist "%PY%" set "PY=python.exe"
"%PY%" "%~dp0StreamBenchmark_R7N4.py"
set "RC=%ERRORLEVEL%"
echo Exit code: %RC%
pause
exit /b %RC%
