@echo off
setlocal EnableExtensions DisableDelayedExpansion
if /i "%~1"=="--examples" goto examples
if /i "%~1"=="--usage" goto usage
set "EXE=%~dp0bin\Release\net48\ProximityTrader.exe"
if not exist "%EXE%" (
    echo ERROR: Run build.bat first. 1>&2
    exit /b 1
)
"%EXE%" %*
exit /b %ERRORLEVEL%

:examples
type "%~dp0EXAMPLES.txt"
exit /b %ERRORLEVEL%

:usage
type "%~dp0USAGE.md"
exit /b %ERRORLEVEL%
