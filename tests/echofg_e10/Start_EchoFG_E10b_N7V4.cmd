@echo off
setlocal DisableDelayedExpansion
set "PY=D:\msys64\ucrt64\bin\python.exe"
if not exist "%PY%" set "PY=python.exe"
"%PY%" "%~dp0e10_sdr_tags_N7V4.py"
set "RC=%ERRORLEVEL%"
echo Exit code: %RC%
pause
exit /b %RC%
