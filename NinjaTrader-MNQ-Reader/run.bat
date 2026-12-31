@echo off
setlocal EnableExtensions DisableDelayedExpansion
if /i "%~1"=="--help" goto help
if /i "%~1"=="-h" goto help
if /i "%~1"=="/?" goto help
if not "%~5"=="" goto usageError

set "PORT=%~1"
if not defined PORT set "PORT=7777"
set "INSTRUMENT=%~2"
if not defined INSTRUMENT set "INSTRUMENT=MNQ 03-27"
set "INTERVAL=%~3"
set "OUTPUT=%~4"
set "EXE=%~dp0bin\Release\net48\MnqReader.exe"

if defined OUTPUT if /i not "%OUTPUT%"=="json" goto usageError
if not exist "%EXE%" (
    echo ERROR: Application is not built. Run build.bat first. 1>&2
    exit /b 1
)

rem When no interval is supplied, get one quote and exit.
if defined INTERVAL goto watch
if /i "%OUTPUT%"=="json" goto onceJson
"%EXE%" --host localhost --port "%PORT%" --instrument "%INSTRUMENT%"
exit /b %ERRORLEVEL%

:onceJson
"%EXE%" --host localhost --port "%PORT%" --instrument "%INSTRUMENT%" --json
exit /b %ERRORLEVEL%

:watch
if /i "%OUTPUT%"=="json" goto watchJson
"%EXE%" --host localhost --port "%PORT%" --instrument "%INSTRUMENT%" --watch --interval "%INTERVAL%"
exit /b %ERRORLEVEL%

:watchJson
"%EXE%" --host localhost --port "%PORT%" --instrument "%INSTRUMENT%" --watch --interval "%INTERVAL%" --json
exit /b %ERRORLEVEL%

:help
echo Usage: run.bat [port] ["MNQ MM-YY"] [interval_seconds] [json]
echo Default: localhost:7777, MNQ 03-27, one quote.
echo Examples:
echo   run.bat 7777
echo   run.bat 7777 "MNQ 03-27" 30
echo   run.bat 7777 "MNQ 03-27" 30 json
echo   run.bat 7777 "MNQ 03-27" "" json
echo Press Ctrl+C to stop continuous polling.
exit /b 0

:usageError
echo ERROR: Invalid arguments. Run run.bat --help for usage. 1>&2
exit /b 2
