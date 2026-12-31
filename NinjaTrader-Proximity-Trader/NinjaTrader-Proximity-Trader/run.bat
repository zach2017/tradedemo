@echo off
setlocal EnableExtensions DisableDelayedExpansion
set "EXE=%~dp0bin\Release\net48\ProximityTrader.exe"
if not exist "%EXE%" (
    echo ERROR: Run build.bat first. 1>&2
    exit /b 1
)
"%EXE%" %*
exit /b %ERRORLEVEL%
