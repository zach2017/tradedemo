@echo off
setlocal EnableExtensions
where dotnet.exe >nul 2>&1
if errorlevel 1 (
    echo Install the .NET 8 SDK first. 1>&2
    exit /b 1
)
dotnet build "%~dp0OifTrader.csproj" -c Release
if errorlevel 1 exit /b 1
dotnet "%~dp0bin\Release\net8.0\OifTrader.dll" --self-test
exit /b %ERRORLEVEL%
