@echo off
setlocal EnableExtensions DisableDelayedExpansion
set "APP=%~dp0bin\Release\net8.0\OifTrader.dll"
if not exist "%APP%" (
    echo Run build.bat first. 1>&2
    exit /b 1
)
dotnet "%APP%" %*
exit /b %ERRORLEVEL%
